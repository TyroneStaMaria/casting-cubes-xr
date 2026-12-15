using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace toio.Playground
{
    // One hand owns a lasso or a drag until it opens. All distances on the mat are in dots.
    internal sealed class CubeGesture
    {
        readonly ToioBoard board;
        readonly ToioActor[] actors;
        readonly Action<string> notify;
        bool left, leftReady, rightReady;
        float openSince;
        Vector2 anchor;

        public readonly List<Vector2> Lasso = new();
        public readonly Dictionary<ToioActor, Vector2> Selected = new();
        public bool Dragging { get; private set; }
        public bool Active => Dragging || Lasso.Count > 0;
        public Vector2 Offset { get; private set; }

        public CubeGesture(ToioBoard board, ToioActor[] actors, Action<string> notify)
        {
            this.board = board;
            this.actors = actors;
            this.notify = notify;
        }

        public void Cancel()
        {
            Lasso.Clear();
            Dragging = leftReady = rightReady = false;
            openSince = -1f;
            Offset = Vector2.zero;
        }

        public void Deselect()
        {
            Cancel();
            Selected.Clear();
        }

        public void Select(Predicate<ToioActor> include)
        {
            Selected.Clear();
            foreach (var actor in actors)
                if (actor.CanMove && include(actor)) Selected.Add(actor, actor.MatPosition);
            Cancel();
        }

        bool Begin(ToioMRSetup.HandContact? hand, ref bool ready)
        {
            // After tracking loss or a menu action, a held pose must not start a new gesture.
            if (!hand.HasValue || hand is { pinching: false, fist: false })
            {
                ready = hand.HasValue;
                return false;
            }
            if (!ready) return false;
            ready = false;
            var h = hand.Value;
            return h.fist ? NearMat(h.palm, .18f) : NearMat(h.tip);
        }

        public bool NearMat(Vector3 point, float maxHeight = .12f)
        {
            var local = board.transform.InverseTransformPoint(point);
            var half = board.SizeMeters * .5f;
            return local.y >= -.025f && local.y <= maxHeight &&
                   Mathf.Abs(local.x) <= half.x + .025f && Mathf.Abs(local.z) <= half.y + .025f;
        }

        public bool Hover(ToioMRSetup setup, out Vector3 hit)
        {
            hit = default;
            if (Active) return false;
            if (leftReady && setup.LeftHand is { pinching: false, fist: false } l && NearMat(l.tip))
                hit = board.MatToWorld(board.WorldToMat(l.tip));
            else if (rightReady && setup.RightHand is { pinching: false, fist: false } r && NearMat(r.tip))
                hit = board.MatToWorld(board.WorldToMat(r.tip));
            else return false;
            return true;
        }

        public void UpdateDesktop(Vector3 hit, bool lassoHeld, bool dragHeld)
        {
            var dots = board.WorldToMat(hit);
            // Keep the first button in control until it is released.
            if (Dragging || (Lasso.Count == 0 && dragHeld && !lassoHeld)) Drag(dots, dragHeld);
            else Trace(dots, lassoHeld);
        }

        public bool Update(ToioMRSetup setup, out Vector3 hit)
        {
            hit = default;
            if (!Active)
            {
                if (Begin(setup.LeftHand, ref leftReady)) left = true;
                else if (Begin(setup.RightHand, ref rightReady)) left = false;
                else return false;
            }

            var contact = left ? setup.LeftHand : setup.RightHand;
            if (!contact.HasValue)
            {
                Cancel();
                notify("Hand lost. Open your hand and try again.");
                return true;
            }

            var hand = contact.Value;
            if (hand.fist || hand.pinching) openSince = -1f;
            if (Dragging && !hand.fist)
            {
                // Keep the last target through a pinch or a brief false open from occlusion.
                if (!hand.pinching && openSince < 0) openSince = Time.unscaledTime;
                if (hand.pinching || Time.unscaledTime - openSince < .06f)
                {
                    hit = board.MatToWorld(anchor + Offset);
                    return true;
                }
            }
            // A brief pinch can precede a fist, but curling mid-loop must not drag the old selection.
            if (hand.fist && StartedLasso())
            {
                hit = board.MatToWorld(Lasso[^1]);
                return true;
            }

            var dots = board.WorldToMat(hand.fist ? hand.palm : hand.tip);
            hit = board.MatToWorld(dots);
            if (Dragging || hand.fist) Drag(dots, hand.fist);
            else Trace(dots, hand.pinching);

            // The release frame itself counts as showing an open hand.
            if (!hand.pinching && !hand.fist)
            {
                leftReady = left;
                rightReady = !left;
            }
            return true;
        }

        void Trace(Vector2 dots, bool held)
        {
            if (held)
            {
                if (Lasso.Count == 0 || Vector2.Distance(dots, Lasso[^1]) >= 2) Lasso.Add(dots);
            }
            else if (HasLoop())
            {
                Select(actor => Inside(actor.MatPosition));
                if (Selected.Count == 0) notify("No cubes inside. Try a wider loop.");
            }
            else Cancel();
        }

        bool StartedLasso()
        {
            // Closing the hand can produce many pinch samples over just a few millimeters.
            foreach (var point in Lasso)
                if (Vector2.Distance(point, Lasso[0]) >= 24) return true;
            return HasLoop();
        }

        public bool HasLoop()
        {
            // Ignore taps and straight strokes. Opposite lobes of a crossed loop must not cancel.
            float twiceArea = 0;
            for (int i = 2; i < Lasso.Count; i++)
            {
                var a = Lasso[i - 1] - Lasso[0];
                var b = Lasso[i] - Lasso[0];
                twiceArea += Mathf.Abs(a.x * b.y - a.y * b.x);
            }
            return twiceArea >= 256;
        }

        public bool Inside(Vector2 point)
        {
            if (Lasso.Count < 3) return false;
            // Count crossings of a ray to the right, including the closing edge and its ink.
            bool inside = false;
            var a = Lasso[^1];
            foreach (var b in Lasso)
            {
                var edge = b - a;
                if (edge.sqrMagnitude == 0) continue;
                var closest = a + edge * Mathf.Clamp01(Vector2.Dot(point - a, edge) / edge.sqrMagnitude);
                if ((point - closest).sqrMagnitude <= 1) return true;
                if ((a.y > point.y) != (b.y > point.y) && point.x < a.x + (point.y - a.y) * edge.x / edge.y)
                    inside = !inside;
                a = b;
            }
            return inside;
        }

        void Drag(Vector2 point, bool closed)
        {
            if (Selected.Count == 0)
            {
                Cancel();
                notify("Trace around the cubes first.");
                return;
            }
            foreach (var actor in actors)
            {
                if (!Selected.ContainsKey(actor)) continue;
                if (!actor.CanMove)
                {
                    Cancel();
                    notify("Selected cube lost. Move canceled.");
                    return;
                }
                if (!Dragging) Selected[actor] = actor.MatPosition;
            }
            if (closed)
            {
                if (!Dragging)
                {
                    Lasso.Clear();
                    anchor = point;
                    Dragging = true;
                }
                Offset = point - anchor;
                return;
            }

            // Use the last preview, not the position of the opening hand. Reject the group as a unit.
            bool valid = true;
            foreach (var start in Selected.Values)
                if (!board.TryGetMatTarget(start + Offset, out _)) valid = false;
            if (!valid) notify("Target outside the mat. Drag again to retry.");
            else if (Offset.magnitude >= 6)
                foreach (var pair in Selected)
                    pair.Key.MoveTo(board.MatToWorld(pair.Value + Offset)).Forget();
            Cancel();
        }
    }
}
