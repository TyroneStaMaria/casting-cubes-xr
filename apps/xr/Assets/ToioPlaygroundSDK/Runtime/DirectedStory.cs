using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

namespace toio.Playground
{
    // The server supplies a direction, never a route. Only releasing a drag
    // starts a checked route, and only a settled arrival commits the turn.
    internal sealed class DirectedStory : IStoryControls
    {
        readonly ToioManager manager;
        readonly PlaygroundPanel panel;
        readonly PlaygroundInk ink;
        readonly Action rebuild;
        readonly Action<string> notify;
        readonly string service;
        readonly CubeGesture gesture;
        readonly List<string> passages = new();
        UnityWebRequest request;
        StoryDirection ready, last;
        // The cue's original poses survive retries. Each drag gets a fresh
        // tracking baseline, and the next request carries the settled arrival.
        StoryRover[] cueStarts, starts, arrival;
        Vector2? suggestion;
        string message, numbers, roles;
        int page;
        bool reading;

        public bool Open { get; private set; }
        public bool Capturing => gesture.Active;
        // A reply can be ready in the background. Only a visible cue owns mat input.
        public CubeGesture Selection => !reading && ready != null && starts != null ? gesture : null;
        public readonly StoryPlayback Playback;
        int Number => (last?.number ?? 0) + 1;
        bool Finished => last != null && last.number == last.total;
        Dictionary<ToioActor, StoryZone> Goals => gesture.Route.Goals;
        bool Selected => gesture.Selected.Count == Goals.Count && Goals.Count > 0 &&
            Array.TrueForAll(ready.performers, p => gesture.Selected.ContainsKey(manager.actors[p.rover - 1]));

        public DirectedStory(ToioManager manager, string server, PlaygroundPanel panel,
            PlaygroundInk ink, Action rebuild, Action<string> notify)
        {
            this.manager = manager;
            this.panel = panel;
            this.ink = ink;
            this.rebuild = rebuild;
            this.notify = notify;
            service = server.TrimEnd('/') + "/story/direct";
            gesture = new CubeGesture(manager.board, manager.actors, notify, Drag) { Route = new DragRoute() };
            Playback = new StoryPlayback(manager);
        }

        public void Enter(CubeGesture manual)
        {
            Open = true;
            reading = last != null;
            page = passages.Count - 1;
            rebuild();
        }

        public void Close()
        {
            Open = false;
            Discard();
            ink.StoryZones(null);
        }

        // A user stop pauses the assignment. Retry takes fresh poses and requires
        // a new lasso, even if the group coasted into place while stopping.
        public void Stop(string reason)
        {
            reading = Finished;
            Pause(reason);
        }

        void Pause(string reason)
        {
            request?.Abort();
            request?.Dispose();
            request = null;
            Playback.Stop();
            gesture.Deselect();
            Goals.Clear();
            suggestion = null;
            starts = null;
            notify(null);
            message = reason;
        }

        void Discard(string reason = null)
        {
            ready = null;
            cueStarts = null;
            Pause(reason);
        }

        string CastProblem()
        {
            if (manager.board.PlayableRect != new RectInt(120, 164, 260, 172))
                return "Use the simple mat with a 22-dot margin.";
            if (manager.IsConnecting || manager.Manager == null || manager.actors.Length != 4)
                return "Connect all four cubes before starting.";
            for (int i = 0; i < 4; i++)
            {
                var actor = manager.actors[i];
                if (!actor || !actor.CanMove || !manager.board.TryGetMatTarget(actor.MatPosition, out _))
                    return $"Place cube #{i + 1} inside the playable mat.";
                if (actor.Movement.IsMoving || actor.Cube.isCollisionDetected)
                    return $"Check cube #{i + 1} and clear its path.";
                // Retry can resume a paused direction without another server check.
                for (int j = 0; j < i; j++)
                    if (Vector2.Distance(actor.MatPosition, manager.actors[j].MatPosition) < StoryPlayback.Clearance)
                        return $"Leave at least {StoryPlayback.Clearance} dots between cubes #{j + 1} and #{i + 1}.";
                if (starts == null || (Playback.Active && Goals.ContainsKey(actor))) continue;
                var start = starts[i];
                if (Vector2.Distance(actor.MatPosition, new Vector2(start.x, start.y)) > 4 ||
                    Mathf.Abs(Mathf.DeltaAngle(actor.Heading, start.heading)) > 8)
                    return $"Cube #{i + 1} moved. Retry this turn.";
            }
            return null;
        }

        StoryRover[] Snapshot()
        {
            var poses = new StoryRover[4];
            for (int i = 0; i < poses.Length; i++) poses[i] = StoryRover.From(manager.actors[i], i + 1);
            return poses;
        }

        void Prepare()
        {
            if (starts != null || Finished) return;
            message = CastProblem();
            if (message != null) return;
            starts = Snapshot();
            if (ready != null) { Suggest(); return; }
            var body = new DirectionRequest
            {
                ensemble = true, rovers = starts, arrival = arrival, session = last?.session ?? StoryDirector.EmptySession,
            };
            try
            {
                request = UnityWebRequest.Post(service, JsonUtility.ToJson(body), "application/json");
                request.timeout = 120;
                request.SendWebRequest();
            }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException or UriFormatException)
            {
                Pause("Check the Story Server address and connection.");
            }
        }

        bool Valid(StoryDirection cue)
        {
            if (cue?.number != Number || (cue.total != StoryDirector.Turns && cue.total != Number) ||
                cue.performers == null || cue.performers.Length is < 1 or > 4 || string.IsNullOrWhiteSpace(cue.narration) ||
                string.IsNullOrWhiteSpace(cue.session) || cue.cast?.Length != 4 || cue.landmarks?.Length != 4 ||
                cue.zones?.Length != 4 || Array.Exists(cue.zones, z => z == null)) return false;
            Array.Sort(cue.zones, (a, b) => a.id.CompareTo(b.id));
            for (int i = 0; i < 4; i++)
            {
                var zone = cue.zones[i];
                if (zone.id != i || string.IsNullOrWhiteSpace(cue.cast[i]) || string.IsNullOrWhiteSpace(cue.landmarks[i]) ||
                    !manager.board.TryGetMatTarget(zone.Bounds.min, out _) ||
                    !manager.board.TryGetMatTarget(zone.Bounds.max, out _)) return false;
            }
            var ids = new HashSet<int>();
            Vector2? offset = null;
            foreach (var part in cue.performers)
            {
                if (part == null || part.rover is < 1 or > 4 || !ids.Add(part.rover) ||
                    part.goal is < 0 or > 3 || !manager.board.TryGetMatTarget(part.spot, out _) ||
                    !cue.zones[part.goal].Near(part.spot)) return false;
                var start = starts[part.rover - 1];
                var delta = part.spot - new Vector2(start.x, start.y);
                if (delta.magnitude < 6 || (offset.HasValue && Vector2.Distance(offset.Value, delta) > .01f)) return false;
                offset = delta;
            }
            return true;
        }

        void ReadReply()
        {
            using var reply = request;
            request = null;
            try
            {
                string json = reply.downloadHandler.text;
                if (reply.result != UnityWebRequest.Result.Success)
                {
                    Pause(JsonUtility.FromJson<StoryError>(json)?.message ?? $"Check the story server at {reply.uri.Authority}.");
                    return;
                }
                var cue = JsonUtility.FromJson<StoryDirection>(json);
                if (Valid(cue))
                {
                    ready = cue;
                    cueStarts = starts;
                    if (!reading) Suggest();
                }
                else Pause("Invalid direction. Retry this turn.");
            }
            catch (ArgumentException) { Pause("Could not read the story reply. Try again."); }
        }

        void Suggest()
        {
            Goals.Clear();
            var cast = new Dictionary<ToioActor, Vector2>();
            foreach (var part in ready.performers)
            {
                var actor = manager.actors[part.rover - 1];
                Goals.Add(actor, ready.zones[part.goal]);
                cast.Add(actor, actor.MatPosition);
            }
            numbers = string.Join(" ", Array.ConvertAll(ready.performers, p => $"#{p.rover}"));
            roles = string.Join(" · ", Array.ConvertAll(ready.performers, p => $"#{p.rover} {ready.cast[p.rover - 1]}"));
            var lead = ready.performers[0];
            var offset = lead.spot - manager.actors[lead.rover - 1].MatPosition;
            var route = gesture.Route;
            suggestion = route.Plan(cast, offset, suggestion: true) ? route.Offset : null;
            route.Points.Clear();
        }

        public bool Point(ToioMRSetup setup, out Vector3 hit)
        {
            hit = default;
            if (Selection == null || Playback.Active) return false;
            bool selected = Selected;
            bool used = gesture.Point(setup, out hit);
            if (gesture.Selected.Count > 0 && !Selected)
            {
                gesture.Deselect();
                notify($"Lasso only {numbers}.");
            }
            if (gesture.Lasso.Count > 0)
                gesture.Blocked = gesture.HasLoop() && Array.Exists(manager.actors,
                    actor => gesture.Inside(actor.MatPosition) != Goals.ContainsKey(actor));
            if (selected != Selected)
            {
                if (Selected) notify(null);
                rebuild();
            }
            return used;
        }

        void Drag(Vector2 _)
        {
            if (Selection == null || Playback.Active || !Selected) return;
            if (Playback.BeginDrag(gesture, out var error)) notify(null);
            else notify(error);
        }

        bool AllNearGoals()
        {
            foreach (var part in ready.performers)
            {
                var actor = manager.actors[part.rover - 1];
                var start = cueStarts[part.rover - 1];
                if (actor.MatPosition == gesture.Selected[actor] || actor.MatPosition == new Vector2(start.x, start.y) ||
                    !Goals[actor].Near(actor.MatPosition)) return false;
            }
            return true;
        }

        void Arrived()
        {
            Playback.Stop();
            if (!AllNearGoals())
            {
                gesture.Cancel();
                starts = Snapshot();
                Suggest();
                notify("Drag again so each cube moves near its landmark.");
                return;
            }
            // Keep the measured cast separate from live poses on retries and detours.
            arrival = Snapshot();
            last = ready;
            passages.Add(last.narration);
            page = passages.Count - 1;
            reading = true;
            Discard();
            if (!Finished) Prepare();
        }

        public void Tick()
        {
            if (Selection != null)
                foreach (var part in ready.performers)
                    ink.CastMarker(part.rover, Playback.Active ? null : suggestion);
            if (starts == null) return;
            if (CastProblem() is { } problem) Discard(problem);
            else if (Playback.Active)
            {
                if (Playback.Tick(out var error)) Arrived();
                else if (error != null) Discard(error);
                else return;
            }
            else if (request is { isDone: true }) ReadReply();
            else return;
            rebuild();
        }

        string Landmark => ready.landmarks[ready.performers[0].goal];

        public string CueTitle
        {
            get
            {
                if (Selection == null) return null;
                if (Playback.Active) return $"Moving {numbers}";
                if (gesture.Lasso.Count > 0 || !Selected) return $"Lasso {numbers}";
                if (gesture.Blocked) return "Route blocked";
                if (gesture.Dragging && gesture.HasDrag)
                    return ToioMRSetup.OnHeadset ? "Open your hand to move" : "Release to move";
                if (Goals.Count > 1) return ToioMRSetup.OnHeadset ? "Drag the group with a fist" : "Right-drag the group";
                return ToioMRSetup.OnHeadset ? $"Drag a fist toward {Landmark}" : $"Right-drag toward {Landmark}";
            }
        }

        public string Hint()
        {
            if (Selection == null) return null;
            if (Playback.Active) return "Keep all paths clear.";
            if (gesture.Lasso.Count > 0) return gesture.Blocked ? $"Include only {numbers}."
                : gesture.HasLoop() ? "Release to select." : "Trace one loop around the numbers.";
            if (gesture.Dragging)
            {
                if (gesture.Blocked) return "Aim for a clear spot. Releasing now cancels the move.";
                if (!gesture.HasDrag) return "Drag a little farther to move.";
                string adjusted = gesture.Route.Offset != gesture.Offset ? "Target adjusted. " : "";
                foreach (var part in ready.performers)
                {
                    var actor = manager.actors[part.rover - 1];
                    if (!Goals[actor].Near(gesture.Selected[actor] + gesture.Route.Offset))
                        return $"{adjusted}Move #{part.rover} closer to {ready.landmarks[part.goal]}.";
                }
                return adjusted + (Goals.Count > 1 ? "All rings near their landmarks." : $"Near {Landmark}.");
            }
            if (!suggestion.HasValue) return "No clear target. Stop and make room.";
            if (Selected) return Goals.Count > 1 ? "Aim near the matching mint numbers."
                : "Check the target ring before releasing.";
            return roles;
        }

        void ShowCue()
        {
            reading = false;
            if (ready == null) Prepare();
            else Suggest();
            rebuild();
        }

        void Reread()
        {
            gesture.Deselect();
            Goals.Clear();
            suggestion = null;
            notify(null);
            reading = true;
            page = passages.Count - 1;
            rebuild();
        }

        void Restart()
        {
            Discard();
            last = null;
            arrival = null;
            passages.Clear();
            ShowCue();
        }

        public void Build()
        {
            var cue = Selection == null ? null : ready;
            var map = cue ?? last;
            panel.StoryCast = map?.cast;
            ink.StoryZones(map == null ? null : Array.ConvertAll(map.zones, z => z.Bounds),
                map?.landmarks, performers: cue?.performers);

            void Exit() { Close(); rebuild(); }
            void Halt() { Stop("Retry this direction with a fresh lasso."); rebuild(); }
            void Retry() { Prepare(); rebuild(); }
            void Earlier() { page--; rebuild(); }

            const string title = "The Three Little Pigs";
            string turn = $"Turn {Number}";
            (string, Action) exit = ("Exit story", Exit), stop = ("Stop", Halt), restart = ("Restart", Restart);
            if (cue != null)
            {
                panel.ReaderCue(Halt, last != null && !Selected ? Reread : null);
            }
            else if (reading)
            {
                var passage = passages[page];
                (string, Action) earlier = page > 0 ? ("Earlier", Earlier) : default;
                if (page < passages.Count - 1)
                    panel.ReaderPage("Earlier passage", $"{page + 1} of {passages.Count}", passage,
                        starts != null ? stop : default, earlier, ("Latest passage", Reread));
                else if (Finished)
                    panel.ReaderPage("The end", $"{last.number} of {last.total}", passage, earlier, exit, restart);
                else
                {
                    (string, Action) next = request != null ? ("Preparing...", null)
                        : message != null ? ("Retry", Retry) : ("Show cue", ShowCue);
                    panel.ReaderPage(message ?? title, $"Turn {last.number}", passage,
                        starts != null ? stop : exit, earlier, next, message != null);
                }
            }
            else if (message != null)
                panel.ReaderPage("Story paused", turn, message, exit, last != null ? restart : default, ("Retry", Retry));
            else if (request != null)
                panel.ReaderPage(title, turn, "Preparing a direction. Keep all four cubes on the mat.",
                    stop, default, default);
            else
            {
                string how = ToioMRSetup.OnHeadset
                    ? "Pinch to loop around all the amber cubes. Drag your fist toward the matching mint numbers. Open your hand to move."
                    : "Left-drag one loop around all the amber cubes. Right-drag toward the matching mint numbers. Release to move.";
                panel.ReaderPage(title, turn, $"Keep all four cubes on the mat. Props can cross the outlines or sit off the mat. Mark obstacles with Edit blocks. {how}",
                    exit, default, ("Prepare", ShowCue));
            }
        }
    }
}
