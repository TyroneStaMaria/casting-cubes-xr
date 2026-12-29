using System;
using System.Collections.Generic;
using UnityEngine;
using static toio.Playground.StoryTeaching;

namespace toio.Playground
{
    // Solo drags start at the last point, in the selected cube's local frame.
    internal sealed class StoryWaypoints
    {
        readonly ToioBoard board;
        readonly StoryDirector story;
        readonly Action<string> notify;
        readonly List<StorySample> samples = new() { new StorySample() };
        Vector2 offset;
        int ms;

        public Vector2 From { get; private set; }
        public Vector2 Target { get; private set; }
        public string Problem { get; private set; }

        public StoryWaypoints(ToioBoard board, StoryDirector story, Action<string> notify)
        {
            this.board = board;
            this.story = story;
            this.notify = notify;
        }

        public void Clear() => samples.RemoveRange(1, samples.Count - 1);

        StoryMovement Movement()
        {
            if (samples.Count == 1) return null;
            var points = samples.ToArray();
            // A single leg is a straight move. Keep its travel time for later extensions.
            if (points.Length == 2) points[1] = new StorySample { x = points[1].x, y = points[1].y };
            return new StoryMovement { kind = "path", samples = points };
        }

        public StoryMovement Undo()
        {
            samples.RemoveAt(samples.Count - 1);
            return Movement();
        }

        public void Drag(ToioActor actor, Vector2 displacement)
        {
            var last = samples[^1];
            var start = new Vector2(last.x, last.y);
            var forward = Direction(actor.Heading);
            var delta = Rotate(new Vector2(forward.x, -forward.y), displacement);
            offset = start + new Vector2(Mathf.Round(delta.x), Mathf.Round(delta.y));
            From = actor.MatPosition + Rotate(forward, start);
            Target = actor.MatPosition + Rotate(forward, offset);
            // Only travel takes time. Waiting between grips never adds a pause.
            float distance = Vector2.Distance(start, offset);
            ms = last.ms + Mathf.RoundToInt(distance * 1000 / StoryPlayback.SamplesPerSecond);
            Problem = distance < 6 ? "Drag a little farther."
                : samples.Count >= 64 || ms > 30000 ? "Path full. Undo a point or save."
                : !board.TryGetMatTarget(Target, out _) ? "Keep the point inside the playable area."
                : !story.WaypointClear(actor, From, Target) ? "Leave room around cubes and blocks."
                : null;
        }

        public StoryMovement Drop(ToioActor actor)
        {
            if (Problem != null) { notify(Problem); return null; }
            samples.Add(new StorySample { x = (int)offset.x, y = (int)offset.y, ms = ms });
            var next = Movement();
            if (StoryPreviewRoute.Build(actor.MatPosition, actor.Heading, next) == null)
            {
                samples.RemoveAt(samples.Count - 1);
                notify("Path too long. Undo a point or save.");
                return null;
            }
            return next;
        }
    }
}
