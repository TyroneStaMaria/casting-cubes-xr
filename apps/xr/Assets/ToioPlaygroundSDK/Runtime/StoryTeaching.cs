using System;
using System.Collections.Generic;
using UnityEngine;

namespace toio.Playground
{
    // The same lasso and drag as manual control, with draft-only release handlers.
    internal sealed class StoryTeaching
    {
        readonly ToioActor[] actors;
        readonly ToioBoard board;
        readonly Action<string> notify;
        public readonly CubeGesture Gesture;
        public readonly StoryWaypoints Waypoints;
        public int[] Selection { get; private set; } = Array.Empty<int>();
        public StoryMovement Draft { get; private set; }
        public int SoloIndex => Selection.Length == 1 ? Selection[0] - 1 : -1;
        public bool DraggingGhost => Gesture.Dragging && SoloIndex >= 0;
        int[] Members => Selection.Length > 1 ? Selection : null;

        public StoryTeaching(ToioManager manager, StoryDirector story, Action<string> notify)
        {
            actors = manager.actors;
            board = manager.board;
            this.notify = notify;
            Waypoints = new StoryWaypoints(board, story, notify);
            Gesture = new CubeGesture(board, actors, notify, Drag, degrees =>
            {
                Waypoints.Clear();
                Draft = new StoryMovement { kind = "turn", degrees = degrees, members = Members };
            });
            Gesture.SelectionChanged += () =>
            {
                var ids = new List<int>();
                for (int i = 0; i < actors.Length; i++)
                    if (Gesture.Selected.ContainsKey(actors[i])) ids.Add(i + 1);
                Selection = ids.ToArray();
                Waypoints.Clear();
                Draft = null;
            };
        }

        public void Clear()
        {
            Gesture.Cancel();
            Waypoints.Clear();
            Draft = null;
        }

        public void Undo() => Draft = Waypoints.Undo();

        void Drag(Vector2 delta)
        {
            if (SoloIndex >= 0)
            {
                Draft = Waypoints.Drop(actors[SoloIndex]) ?? Draft;
                return;
            }

            // A group shares a mat offset even when the cubes face different directions.
            var end = new StorySample { x = Round(delta.x), y = Round(delta.y) };
            var offset = new Vector2(end.x, end.y);
            foreach (var start in Gesture.Selected.Values)
            {
                if (board.TryGetMatTarget(start, out _) && board.TryGetMatTarget(start + delta, out _) &&
                    board.TryGetMatTarget(start + offset, out _)) continue;
                notify("Keep all cubes and targets inside the playable area.");
                return;
            }
            Draft = new StoryMovement { kind = "path", members = Members, samples = new[] { new StorySample(), end } };
        }

        public bool Update(ToioMRSetup setup, out Vector3 point)
        {
            bool used = Gesture.Point(setup, out point);
            if (DraggingGhost)
            {
                Waypoints.Drag(actors[SoloIndex], Gesture.Offset);
                point = board.MatToWorld(Waypoints.Target);
            }
            return used;
        }

        static int Round(float value) => Mathf.FloorToInt(value + .5f);

        internal static Vector2 Direction(float degrees)
        {
            float angle = degrees * Mathf.Deg2Rad;
            var axis = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            return degrees % 90 == 0 ? new Vector2(Round(axis.x), Round(axis.y)) : axis;
        }

        internal static Vector2 Rotate(Vector2 axis, Vector2 p) =>
            new(axis.x * p.x - axis.y * p.y, axis.y * p.x + axis.x * p.y);

        public static void DrawTurn(List<Vector2> line, Vector2 center, float heading, int degrees)
        {
            line.Clear();
            int count = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(degrees) / 5f));
            for (int i = 0; i <= count; i++)
                line.Add(center + Direction(heading + degrees * (float)i / count) * 24);
        }

        public static IReadOnlyList<Vector2> Trace(ToioActor actor, StoryMovement movement)
        {
            var line = new List<Vector2>();
            var start = actor.MatPosition;
            if (movement.kind == "turn") DrawTurn(line, start, actor.Heading, movement.degrees);
            else if (movement.kind == "move")
            {
                line.Add(start);
                line.Add(start + Direction(actor.Heading) * movement.dots);
            }
            else
            {
                var axis = movement.Group ? Vector2.right : Direction(actor.Heading);
                foreach (var p in movement.samples) line.Add(start + Rotate(axis, new Vector2(p.x, p.y)));
            }
            return line;
        }
    }
}
