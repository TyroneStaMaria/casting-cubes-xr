using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using static toio.Playground.PlaygroundPanel;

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
        UnityWebRequest request;
        StoryDirection ready, last;
        StoryRover[] starts, arrival;
        Vector2 origin, target;
        Vector2? suggestion;
        string message;
        int textPage;

        public bool Open { get; private set; }
        public bool Capturing => gesture.Active;
        public CubeGesture Selection => ready != null && starts != null ? gesture : null;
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
            Stop(reason);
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
                Stop("Check the Story Server address and connection.");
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
                    Stop(JsonUtility.FromJson<StoryError>(json)?.message ?? "Check the story server and try again.");
                    return;
                }
                var cue = JsonUtility.FromJson<StoryDirection>(json);
                if (Valid(cue)) { ready = cue; Suggest(); }
                else Stop("Invalid direction. Retry this turn.");
            }
            catch (ArgumentException) { Stop("Could not read the story reply. Try again."); }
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
            bool used = gesture.Point(setup, out hit);
            if (gesture.Selected.Count > 0 && !Selected)
            {
                gesture.Deselect();
                notify($"Lasso only #{ready.rover} {ready.cast[ready.rover - 1]}.");
            }
            if (gesture.Lasso.Count > 0)
                gesture.Blocked = gesture.HasLoop() && Array.Exists(manager.actors,
                    actor => gesture.Inside(actor.MatPosition) != (actor == Performer));
            return used;
        }

        void Drag(Vector2 offset)
        {
            if (Selection == null || leg.Active || !Selected) return;
            var actor = Performer;
            target = gesture.Selected[actor] + offset;
            origin = actor.MatPosition;
            if (!leg.BeginDrag(gesture, out var error)) notify(error);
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
            Discard();
            textPage = 0;
            if (!Finished) Prepare();
        }

        public void Tick()
        {
            ink.CastMarkers(Selection == null ? 0 : ready.rover);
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

        public string Hint()
        {
            if (Finished) return "The end. Restart to tell the story again.";
            if (message != null) return ready != null ? "Retry keeps this direction. Lasso the cube again to continue."
                : "Retry continues from the last completed turn.";
            if (request != null) return "Preparing the next direction. Keep all four cubes on the mat.";
            if (ready == null) return "Prepare a direction. The cubes wait for your drag.";
            if (leg.Active) return "Moving to your target. Stop interrupts the move.";
            if (gesture.Lasso.Count > 0) return gesture.Blocked ? $"Include only cube #{ready.rover}."
                : gesture.HasLoop() ? "Release to select." : $"Loop around cube #{ready.rover}.";
            if (gesture.Dragging)
            {
                if (gesture.Blocked) return "Route blocked. Aim for a clear spot on the mat.";
                if (!gesture.HasDrag) return "Drag a little farther to move.";
                bool inside = ready.zones[ready.goal].Contains(gesture.Selected[Performer] + gesture.Route.Offset);
                string place = inside ? $"Inside {ready.landmarks[ready.goal]}." : "Outside the landmark.";
                if (gesture.Route.Offset != gesture.Offset) return place + " Target adjusted. Check the ring before releasing.";
                return place + (ToioMRSetup.OnHeadset ? " Open your hand to move." : " Release to move.");
            }
            if (Selected) return ToioMRSetup.OnHeadset
                ? "Drag a fist to preview the route. Open your hand to move."
                : "Right-drag to preview the route. Release to move.";
            return ToioMRSetup.OnHeadset ? $"Pinch and trace a loop around cube #{ready.rover} only."
                : $"Left-drag a loop around cube #{ready.rover} only.";
        }

        public void Build()
        {
            var map = ready ?? last;
            bool busy = starts != null;
            var cue = busy ? ready : null;
            ink.StoryZones(map == null ? null : Array.ConvertAll(map.zones, z => z.Bounds),
                map?.landmarks, cue?.goal ?? -1, suggestion);
            panel.Section($"THE THREE LITTLE PIGS    /    {(Finished ? last.number : Number)} OF {StoryDirector.Turns}");
            string direction = ready?.direction;
            if (cue != null && suggestion != cue.spot.Position)
                direction = suggestion.HasValue
                    ? $"Move #{cue.rover} {cue.cast[cue.rover - 1]} inside {cue.landmarks[cue.goal]}. The dot has moved to a clear spot."
                    : $"No clear spot found in {cue.landmarks[cue.goal]} for #{cue.rover}. Make room and retry.";
            panel.Note(Finished ? "The end" : message ?? direction ?? (request != null ? "Preparing a direction..." :
                last == null ? "Place all four cubes on the mat, then choose Prepare." : $"Prepare to continue with turn {Number}."));
            if (map != null) panel.Cast(map.cast, cue?.rover ?? 0);
            else panel.Note(ToioMRSetup.OnHeadset ? "Pinch a loop to select. Drag a fist and open your hand to move."
                : "Left-drag a loop to select. Right-drag to move.");
            panel.Passage(last != null ? $"Turn {last.number}\n{last.narration}" :
                "Move the chosen cube until its center is inside the highlighted landmark. The bullseye suggests a spot. Any clear spot inside counts.",
                textPage, page => { textPage = page; rebuild(); });
            void Restart()
            {
                Discard();
                last = null;
                arrival = null;
                textPage = 0;
                Prepare();
                rebuild();
            }
            void Back() { Close(); rebuild(); }
            if (Finished) panel.Row(("Restart", Restart, Mint), ("Back to cubes", Back, default));
            else if (busy) panel.Row(("Stop", () => { Stop("Stopped. Retry when ready."); rebuild(); }, Amber), ("Back", Back, default));
            else
            {
                void Resume() { Prepare(); rebuild(); }
                string action = message == null ? "Prepare" : "Retry";
                if (last == null) panel.Row((action, Resume, Mint), ("Back", Back, default));
                else panel.Row((action, Resume, Mint), ("Restart", Restart, default), ("Back", Back, default));
            }
        }
    }
}
