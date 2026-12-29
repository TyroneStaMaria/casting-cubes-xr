using System;
using System.Collections.Generic;
using UnityEngine;
using static toio.Playground.StoryTeaching;

namespace toio.Playground
{
    // Each fist translates the last point. Only an open hand commits the displayed leg.
    internal sealed class StoryWaypoints
    {
        readonly ToioBoard board;
        readonly StoryDirector story;
        readonly Action<string> notify;
        readonly List<StorySample> samples = new() { new StorySample() };
        bool left, leftReady, rightReady;
        float openSince;
        Vector2 anchor, offset;
        int ms;

        public bool Active { get; private set; }
        public StoryMovement Draft { get; private set; }
        public Vector2 From { get; private set; }
        public Vector2 Target { get; private set; }
        public string Problem { get; private set; }

        public StoryWaypoints(ToioBoard board, StoryDirector story, Action<string> notify)
        {
            this.board = board;
            this.story = story;
            this.notify = notify;
        }

        public void Clear()
        {
            Active = leftReady = rightReady = false;
            samples.RemoveRange(1, samples.Count - 1);
            Draft = null;
        }

        public void Undo()
        {
            samples.RemoveAt(samples.Count - 1);
            Draft = samples.Count > 1 ? new StoryMovement { kind = "path", samples = samples.ToArray() } : null;
        }

        bool AboveMat(Vector3 world)
        {
            var local = board.transform.InverseTransformPoint(world);
            var half = board.SizeMeters * .5f;
            return local.y >= -.025f && local.y <= .18f &&
                   Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.z) <= half.y;
        }

        bool Begin(ToioMRSetup.HandContact? hand, ref bool ready)
        {
            if (!hand.HasValue) ready = false;
            else if (hand is { fist: false, claw: false, pinching: false }) ready = true;
            if (hand is not { fist: true } fist) return false;
            bool start = ready && AboveMat(fist.palm);
            ready = false;
            return start;
        }

        bool Lost(string message)
        {
            if (Active) notify(message);
            Active = leftReady = rightReady = false;
            return false;
        }

        public bool Update(ToioMRSetup setup, ToioActor actor, out Vector3 hit)
        {
            hit = default;
            if (!actor || !actor.IsTracked) return Lost("Cube lost. Kept the placed points.");
            if (ToioMRSetup.OnHeadset) return Hands(setup, actor, out hit);
            if (!setup.HasPointer) return Lost("Pointer lost. Kept the placed points.");
            if (!Active && (!setup.Pressed || !AboveMat(setup.Tip))) return false;
            Drag(actor, board.WorldToMat(setup.Tip));
            if (!setup.Held) Drop(actor);
            hit = board.MatToWorld(Target);
            return true;
        }

        bool Hands(ToioMRSetup setup, ToioActor actor, out Vector3 hit)
        {
            hit = default;
            if (!Active)
            {
                bool startLeft = Begin(setup.LeftHand, ref leftReady);
                bool startRight = Begin(setup.RightHand, ref rightReady);
                if (!startLeft && !startRight) return false;
                left = startLeft;
            }
            var contact = left ? setup.LeftHand : setup.RightHand;
            if (contact is not { } hand) return Lost("Hand lost. Kept the placed points.");
            if (hand.fist)
            {
                openSince = -1;
                Drag(actor, board.WorldToMat(hand.palm));
            }
            // Ignore a transient pinch, claw or false open as the fingers uncurl.
            else if (hand.pinching || hand.claw) openSince = -1;
            else if (openSince < 0) openSince = Time.unscaledTime;
            else if (Time.unscaledTime - openSince >= .06f) Drop(actor);
            hit = board.MatToWorld(Target);
            return true;
        }

        void Drag(ToioActor actor, Vector2 point)
        {
            if (!Active) anchor = point;
            Active = true;
            var last = samples[^1];
            var start = new Vector2(last.x, last.y);
            var forward = Direction(actor.Heading);
            var delta = Rotate(new Vector2(forward.x, -forward.y), point - anchor);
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

        void Drop(ToioActor actor)
        {
            Active = leftReady = rightReady = false;
            if (Problem != null) { notify(Problem); return; }
            samples.Add(new StorySample { x = (int)offset.x, y = (int)offset.y, ms = ms });
            var next = new StoryMovement { kind = "path", samples = samples.ToArray() };
            if (StoryPreviewRoute.Build(actor.MatPosition, actor.Heading, next) == null)
            {
                samples.RemoveAt(samples.Count - 1);
                notify("Path too long. Undo a point or save.");
                return;
            }
            Draft = next;
        }
    }
}
