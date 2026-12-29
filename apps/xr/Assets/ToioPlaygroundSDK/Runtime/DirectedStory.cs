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
        readonly StoryPlayback leg;
        readonly List<string> passages = new();
        UnityWebRequest request;
        StoryDirection ready, last;
        StoryRover[] starts, arrival;
        Vector2 origin, target;
        Vector2? suggestion;
        string message;
        int page;
        bool reading;

        public bool Open { get; private set; }
        public bool Capturing => gesture.Active;
        // A reply can be ready in the background. Only a visible cue owns mat input.
        public CubeGesture Selection => !reading && ready != null && starts != null ? gesture : null;
        public ToioActor Requested => Selection != null ? Performer : null;
        public Vector2? Destination => leg.Active ? target : null;
        int Number => (last?.number ?? 0) + 1;
        bool Finished => last != null && last.number == last.total;
        ToioActor Performer => manager.actors[ready.rover - 1];
        bool Selected => gesture.Selected.Count == 1 && gesture.Selected.ContainsKey(Performer);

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
            leg = new StoryPlayback(manager);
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
        // a new lasso, even if the cube coasted into the landmark while stopping.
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
            leg.Stop();
            gesture.Deselect();
            gesture.Goal = null;
            suggestion = null;
            starts = null;
            notify(null);
            message = reason;
        }

        void Discard(string reason = null)
        {
            ready = null;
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
                if (starts == null || (leg.Active && actor == Performer)) continue;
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
                rovers = starts, arrival = arrival, session = last?.session ?? StoryDirector.EmptySession,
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
            if (cue?.number != Number || cue.total != StoryDirector.Turns ||
                cue.rover is < 1 or > 4 || cue.goal is < 0 or > 3 ||
                string.IsNullOrWhiteSpace(cue.direction) || string.IsNullOrWhiteSpace(cue.narration) ||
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
            return cue.spot != null && cue.zones[cue.goal].Contains(cue.spot.Position);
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
                    Pause(JsonUtility.FromJson<StoryError>(json)?.message ?? "Check the story server and try again.");
                    return;
                }
                var cue = JsonUtility.FromJson<StoryDirection>(json);
                if (Valid(cue))
                {
                    ready = cue;
                    if (!reading) Suggest();
                }
                else Pause("Invalid direction. Retry this turn.");
            }
            catch (ArgumentException) { Pause("Could not read the story reply. Try again."); }
        }

        void Suggest()
        {
            var actor = Performer;
            var from = actor.MatPosition;
            gesture.Goal = ready.zones[ready.goal];
            var cast = new Dictionary<ToioActor, Vector2> { [actor] = from };
            var route = gesture.Route;
            suggestion = route.Plan(cast, ready.spot.Position - from, gesture.Goal, suggestion: true)
                ? from + route.Offset : null;
            route.Points.Clear();
        }

        public bool Point(ToioMRSetup setup, out Vector3 hit)
        {
            hit = default;
            if (Selection == null || leg.Active) return false;
            bool selected = Selected;
            bool used = gesture.Point(setup, out hit);
            if (gesture.Selected.Count > 0 && !Selected)
            {
                gesture.Deselect();
                notify($"Lasso only #{ready.rover} {ready.cast[ready.rover - 1]}.");
            }
            if (gesture.Lasso.Count > 0)
                gesture.Blocked = gesture.HasLoop() && Array.Exists(manager.actors,
                    actor => gesture.Inside(actor.MatPosition) != (actor == Performer));
            if (selected != Selected)
            {
                if (Selected) notify(null);
                rebuild();
            }
            return used;
        }

        void Drag(Vector2 offset)
        {
            if (Selection == null || leg.Active || !Selected) return;
            var actor = Performer;
            target = gesture.Selected[actor] + offset;
            origin = actor.MatPosition;
            if (leg.BeginDrag(gesture, out var error)) notify(null);
            else notify(error);
        }

        void Arrived()
        {
            leg.Stop();
            var actor = Performer;
            if (actor.MatPosition == origin || !ready.zones[ready.goal].Contains(actor.MatPosition))
            {
                gesture.Cancel();
                starts[ready.rover - 1] = StoryRover.From(actor, ready.rover);
                Suggest();
                notify($"Drag again to reach {ready.landmarks[ready.goal]}.");
                return;
            }
            // Keep the measured cast separate from live poses on retries and detours.
            arrival = Snapshot();
            last = ready;
            passages.Add(last.narration.Replace("” “", "”\n“"));
            page = passages.Count - 1;
            reading = true;
            Discard();
            if (!Finished) Prepare();
        }

        public void Tick()
        {
            if (Selection != null) ink.CastMarker(ready.rover, !gesture.Dragging && !leg.Active && suggestion.HasValue);
            if (starts == null) return;
            if (CastProblem() is { } problem) Discard(problem);
            else if (leg.Active)
            {
                if (leg.Tick(out var error)) Arrived();
                else if (error != null) Discard(error);
                else return;
            }
            else if (request is { isDone: true }) ReadReply();
            else return;
            rebuild();
        }

        string Landmark => ready.landmarks[ready.goal];
        string Role => ready.cast[ready.rover - 1];

        public string CueTitle
        {
            get
            {
                if (Selection == null) return null;
                if (leg.Active) return $"{Role} is moving";
                if (gesture.Lasso.Count > 0 || !Selected) return $"Lasso #{ready.rover} {Role}";
                if (gesture.Blocked) return "Route blocked";
                if (gesture.Dragging && gesture.HasDrag)
                    return ToioMRSetup.OnHeadset ? "Open your hand to move" : "Release to move";
                return ToioMRSetup.OnHeadset ? $"Drag a fist toward {Landmark}" : $"Right-drag toward {Landmark}";
            }
        }

        public string Hint()
        {
            if (Selection == null) return null;
            if (leg.Active) return $"Keep the path to {Landmark} clear.";
            if (gesture.Lasso.Count > 0) return gesture.Blocked ? $"Include only cube #{ready.rover}."
                : gesture.HasLoop() ? "Release to select." : $"Loop around cube #{ready.rover}.";
            if (gesture.Dragging)
            {
                if (gesture.Blocked) return "Aim for a clear spot. Releasing now cancels the move.";
                if (!gesture.HasDrag) return "Drag a little farther to move.";
                bool inside = ready.zones[ready.goal].Contains(gesture.Selected[Performer] + gesture.Route.Offset);
                string place = inside ? $"Inside {Landmark}." : $"Outside {Landmark}.";
                return gesture.Route.Offset != gesture.Offset ? $"Target adjusted. {place} Check the ring." : place;
            }
            if (!suggestion.HasValue) return $"No clear spot in {Landmark}. Make room and retry.";
            if (Selected) return suggestion != ready.spot.Position ? "The dot moved to a clear spot. Check the ring."
                : "Check the target ring before releasing.";
            return ToioMRSetup.OnHeadset ? "Pinch and trace a loop." : "Left-drag a loop.";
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
            gesture.Goal = null;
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
                map?.landmarks, cue?.goal ?? -1, cue == null ? null : suggestion);

            void Exit() { Close(); rebuild(); }
            void Halt() { Stop("Retry this direction with a fresh lasso."); rebuild(); }
            void Retry() { Prepare(); rebuild(); }
            void Earlier() { page--; rebuild(); }

            const string title = "The Three Little Pigs";
            string turn = $"Turn {Number} of {StoryDirector.Turns}";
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
                    panel.ReaderPage(message ?? title, $"Turn {last.number} of {last.total}", passage,
                        starts != null ? stop : exit, earlier, next, message != null);
                }
            }
            else if (message != null)
                panel.ReaderPage("Story paused", turn, message, exit, last != null ? restart : default, ("Retry", Retry));
            else if (request != null)
                panel.ReaderPage(title, turn, "Preparing a direction. Keep all four cubes on the mat.",
                    stop, default, default);
            else
                panel.ReaderPage(title, turn, "Place all four cubes on the mat. Move the highlighted cube into its landmark to reveal each passage.",
                    exit, default, ("Prepare", ShowCue));
        }
    }
}
