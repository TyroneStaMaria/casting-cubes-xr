using System.Collections.Generic;
using UnityEngine;

namespace toio.Playground
{
    // Driven by the performer's controls, after the manager updates the navigators.
    internal sealed class StoryPlayback
    {
        internal const int SamplesPerSecond = 80;
        internal const float Clearance = 33; // Same turning circles as the story planner.
        const float SteeringLookahead = 24; // Mat dots, for steering only.
        readonly ToioManager manager;
        readonly Dictionary<Cube, (ToioActor actor, StoryPose[] path)> parts = new();
        int last;
        float progress, previous, deadline, advanced, settled;

        public StoryPlayback(ToioManager manager) => this.manager = manager;
        public bool Active { get; private set; }

        static StoryPose At(StoryPose[] path, int i) => path[Mathf.Min(i, path.Length - 1)];
        static Vector2 Position(StoryPose p) => new(p.x, p.y);
        static Vector2 Stopping(CubeHandle h) => new((float)h.stopXPred, (float)h.stopYPred);

        public bool BeginDrag(CubeGesture gesture, out string error)
        {
            var offsets = gesture.Route.Points;
            if (gesture.Blocked || offsets.Count < 2)
                return Abort("No clear route. Drag again.", out error);
            var tracks = new List<StoryTrack>();
            foreach (var (actor, start) in gesture.Selected)
            {
                if (!actor || !actor.CanMove || Vector2.Distance(actor.MatPosition, start) > 4)
                    return Abort("A selected cube moved. Drag again.", out error);
                tracks.Add(new StoryTrack
                {
                    rover = System.Array.IndexOf(manager.actors, actor) + 1,
                    path = StoryPreviewRoute.Drag(start, actor.Heading, offsets, gesture.Selected.Count > 1),
                });
            }
            return Begin(tracks.ToArray(), out error);
        }

        public Vector2? Destination(ToioActor actor) =>
            Active && actor.Cube != null && parts.TryGetValue(actor.Cube, out var part) ? Position(part.path[^1]) : null;

        public void FinishDrag()
        {
            var moved = new List<ToioActor>();
            foreach (var (actor, _) in parts.Values) moved.Add(actor);
            Stop();
            foreach (var actor in moved) actor.onArrived.Invoke();
        }

        public bool BeginPreview(int actorIndex, StoryMovement movement, out string error)
        {
            var ids = movement?.Group == true ? movement.members : new[] { actorIndex + 1 };
            var tracks = new StoryTrack[ids.Length];
            for (int i = 0; i < ids.Length; i++)
            {
                int id = ids[i];
                if (!manager || id < 1 || id > manager.actors.Length)
                    return Abort("Select a valid cube first.", out error);
                var actor = manager.actors[id - 1];
                if (!actor || !actor.IsTracked)
                    return Abort($"Check cube {id} on the mat.", out error);
                var path = StoryPreviewRoute.Build(actor.MatPosition, actor.Heading, movement);
                if (path == null) return Abort("The movement is invalid or too long to preview.", out error);
                tracks[i] = new StoryTrack { rover = id, path = path };
            }
            return Begin(tracks, out error);
        }

        public bool Begin(StoryTrack[] tracks, out string error)
        {
            Stop();
            if (!manager || !manager.board || manager.Manager == null || manager.IsConnecting)
                return Abort("Connect the cubes first.", out error);
            if (tracks == null || tracks.Length == 0)
                return Abort("No performers in this turn.", out error);
            foreach (var actor in manager.actors)
                if (actor && actor.Movement.IsMoving)
                    return Abort("Stop moving cubes before playing.", out error);

            last = 0;
            foreach (var track in tracks)
            {
                if (track?.path == null || track.path.Length == 0 ||
                    track.rover < 1 || track.rover > manager.actors.Length)
                    return Abort("Invalid story track.", out error);
                var actor = manager.actors[track.rover - 1];
                if (!actor || !actor.CanMove || actor.Cube.isCollisionDetected)
                    return Abort($"Check cube {track.rover} on the mat.", out error);
                if (!parts.TryAdd(actor.Cube, (actor, track.path)))
                    return Abort("Duplicate performer.", out error);

                StoryPose prior = null;
                foreach (var p in track.path)
                {
                    if (p == null || !float.IsFinite(p.x) || !float.IsFinite(p.y) || !float.IsFinite(p.heading) ||
                        !manager.board.TryGetMatTarget(Position(p), out _))
                        return Abort("Invalid route or outside the mat.", out error);
                    // Travel can ease into a bend of up to 35 degrees in one sample.
                    if (prior != null)
                    {
                        float step = (Position(p) - Position(prior)).sqrMagnitude;
                        if (step > 1.01f || Mathf.Abs(p.heading - prior.heading) > (step == 0 ? 3.6f : 35.01f))
                            return Abort("Discontinuous story route.", out error);
                    }
                    prior = p;
                }
                var start = track.path[0];
                if (Vector2.Distance(actor.MatPosition, Position(start)) > 8 ||
                    Mathf.Abs(Mathf.DeltaAngle(actor.Heading, start.heading)) > 20)
                    return Abort($"Cube {track.rover} moved. Refresh the turn.", out error);
                last = Mathf.Max(last, track.path.Length - 1);
            }

            foreach (var (actor, path) in parts.Values)
            {
                if (!Clear(actor, actor.MatPosition, actor.MatPosition))
                    return Abort("Move the cubes clear of each other and blocks.", out error);
                for (int i = 0; i < path.Length; i++)
                    if (!Clear(actor, Position(path[Mathf.Max(0, i - 1)]), Position(path[i]), i))
                        return Abort("The story route is blocked.", out error);
            }

            progress = settled = 0;
            advanced = previous = Time.unscaledTime;
            deadline = previous + 4 + 2.5f * last / SamplesPerSecond;
            foreach (var (actor, _) in parts.Values) actor.SetPerforming(true);
            Active = true;
            error = null;
            return true;
        }

        // Check the proposed leg at the same spacing as playback, without starting a track.
        public bool WaypointClear(ToioActor actor, Vector2 from, Vector2 to) =>
            actor.CanMove && Clear(actor, from, to, 0, Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(from, to))));

        // Check each synchronized segment, including stationary peers.
        // During playback check actual positions through the SDK's predicted stop.
        bool Clear(ToioActor actor, Vector2 from, Vector2 to, int sample = -1, int wallSteps = 1)
        {
            if (!manager.board.TryGetMatTarget(from, out _) || !manager.board.TryGetMatTarget(to, out _))
                return false;
            foreach (var wall in actor.Navigator.Walls())
            for (int i = 1; i <= wallSteps; i++)
            {
                var p = wallSteps == 1 ? to : Vector2.Lerp(from, to, (float)i / wallSteps);
                var point = new MathUtils.Vector(p.x, p.y);
                if (wall.DistToPoint_TruncatedByEnds(point) < actor.Navigator.avoid.margin + wall.margin)
                    return false;
            }
            foreach (var peer in manager.Manager.navigators)
            {
                var cube = peer.cube;
                if (cube == actor.Cube || !cube.isConnected || !cube.isGrounded) continue;
                var a = cube.pos;
                var b = a;
                if (sample < 0) b = Stopping(peer.handle);
                else if (parts.TryGetValue(cube, out var part))
                {
                    // Before launch use the planned segment. Once moving, start at the live pose.
                    if (!Active) a = Position(At(part.path, Mathf.Max(0, sample - 1)));
                    b = Position(At(part.path, sample));
                }
                var separation = from - a;
                var change = to - b - separation;
                float t = change.sqrMagnitude == 0 ? 0 :
                    Mathf.Clamp01(-Vector2.Dot(separation, change) / change.sqrMagnitude);
                if ((separation + change * t).sqrMagnitude < Clearance * Clearance) return false;
            }
            return true;
        }

        public bool Tick(out string error)
        {
            error = null;
            if (!Active) return false;
            float now = Time.unscaledTime;
            if (now > deadline || now - advanced > 2 || now - previous > .5f)
                return Abort("Story movement timed out.", out error);

            float advance = Mathf.Min(.075f, now - previous) * SamplesPerSecond;
            bool arrived = progress >= last;
            foreach (var (actor, path) in parts.Values)
            {
                if (!actor || !actor.CanMove || !actor.Performing || actor.Cube.isCollisionDetected)
                    return Abort("Story interrupted. Check the cubes.", out error);
                var goal = At(path, (int)progress);
                float gap = Vector2.Distance(actor.MatPosition, Position(goal));
                float turn = Mathf.Abs(Mathf.DeltaAngle(actor.Heading, goal.heading));
                if (gap > 28 || turn > 100 || !Clear(actor, actor.MatPosition, Stopping(actor.Handle)))
                    return Abort("Cube off route or blocked.", out error);
                // Allow for the next 100 ms motor command as well as braking.
                const int lookahead = SamplesPerSecond / 10;
                int ahead = (int)progress + lookahead;
                if (!Clear(actor, actor.MatPosition, Position(At(path, ahead)), ahead, lookahead))
                    return Abort("The story route is blocked.", out error);
                // Limit the lead continuously so the shared clock doesn't surge
                // and pause as the slowest cube catches up. Never skip a spin.
                advance = turn > 55 ? 0 : Mathf.Min(advance, 18 - gap);
                if (gap > 5 || turn > 8) arrived = false;
            }

            if (arrived)
            {
                if (settled == 0)
                {
                    foreach (var (actor, _) in parts.Values) actor.Handle.Stop();
                    settled = now;
                }
                if (now - settled < .2f) return false;
                Active = false; // Keep this turn lit for the speaker.
                return true;
            }
            settled = 0;
            if (!manager.Manager.synced) return false;
            if (advance > 0 && progress < last)
            {
                progress = Mathf.Min(last, progress + advance);
                advanced = now;
            }
            previous = now;
            // A block or another cube may have moved onto the route since Begin.
            foreach (var (actor, path) in parts.Values)
                if (!Clear(actor, actor.MatPosition, Position(At(path, (int)progress)), (int)progress))
                    return Abort("The story route is blocked.", out error);
            foreach (var (actor, path) in parts.Values) Drive(actor, path, (int)progress);
            return false;
        }

        void Drive(ToioActor actor, StoryPose[] path, int index)
        {
            var goal = At(path, index);
            var h = actor.Handle;
            var delta = Position(goal) - Stopping(h);
            float facing = (float)h.stopRadPred;
            float turn = Mathf.DeltaAngle(facing * Mathf.Rad2Deg, goal.heading);
            float travel = 0;
            // At the endpoint, correct the heading in place once within the five-dot
            // arrival tolerance. A small travel component can stall both wheels.
            if (delta.sqrMagnitude > (progress >= last ? 25 : 9) && Mathf.Abs(turn) < 45)
            {
                // The signed projection drives backwards without turning the cube around.
                var forward = new Vector2(Mathf.Cos(facing), Mathf.Sin(facing));
                travel = Vector2.Dot(delta, forward);
                var step = Position(goal) - Position(At(path, Mathf.Max(0, index - 1)));
                if (step.sqrMagnitude > 0 && delta.sqrMagnitude > 25)
                {
                    // Aiming directly at a nearby sample turns a one-dot tracking
                    // error into a sharp swerve. Steer back to the line gradually,
                    // keeping speed and stopping distance tied to the timed sample.
                    var axis = step.normalized;
                    float along = Vector2.Dot(delta, axis);
                    var aim = delta + axis * Mathf.Max(0, SteeringLookahead - along);
                    if (Vector2.Dot(forward, axis) < 0) aim = -aim;
                    turn = Vector2.SignedAngle(forward, aim);
                    if (Mathf.Abs(turn) > 12) travel = 0;
                }
            }

            // Aim to close the error in 120 ms. Limit both wheels before the SDK
            // applies its border check, avoiding its automatic dead-zone boost.
            const float horizon = .12f;
            // One sample moves at most one dot. Don't launch faster after turning.
            travel = Mathf.Clamp(travel, -horizon * SamplesPerSecond, horizon * SamplesPerSecond);
            float arc = Mathf.Abs(turn) < 4 ? 0 : turn * Mathf.Deg2Rad * (float)CubeHandle.TireWidthDot / 2;
            int limit = Mathf.Min(manager.DriveSpeed, actor.Cube.maxSpd);
            float scale = Mathf.Max(horizon * (float)CubeHandle.VDotOverU, (Mathf.Abs(travel) + Mathf.Abs(arc)) / limit);
            int Wheel(float dots)
            {
                int speed = Mathf.RoundToInt(dots / scale);
                // A small correction in place still needs both motors to turn.
                if (travel == 0 && speed != 0 && Mathf.Abs(speed) < actor.Cube.deadzone)
                    return speed < 0 ? -actor.Cube.deadzone : actor.Cube.deadzone;
                return Mathf.Abs(speed) < actor.Cube.deadzone ? 0 : speed;
            }
            int left = Wheel(travel + arc), right = Wheel(travel - arc);
            h.Move((left + right) * .5, left - right, 100);
        }

        bool Abort(string reason, out string error)
        {
            Stop();
            error = reason;
            return false;
        }

        public void Stop()
        {
            foreach (var (actor, _) in parts.Values)
                if (actor && actor.Performing) actor.Stop();
            parts.Clear();
            Active = false;
        }
    }
}
