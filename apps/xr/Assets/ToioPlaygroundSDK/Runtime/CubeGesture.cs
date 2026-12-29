using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace toio.Playground
{
    // One hand owns the gesture until it opens. All distances on the mat are in dots.
    internal sealed class CubeGesture
    {
        readonly ToioBoard board;
        readonly ToioActor[] actors;
        readonly Action<string> notify;
        readonly Action<Vector2> onDrag;
        readonly Action<int> onTurn;
        bool left, leftReady, rightReady;
        float openSince, turn, fistUntil, lastTracked;
        float? bearing;
        Vector2 anchor, lastHeld;

        public readonly List<Vector2> Lasso = new();
        public readonly Dictionary<ToioActor, Vector2> Selected = new();
        public DragRoute Route { get; set; }
        public StoryZone Goal { get; set; }
        public event Action SelectionChanged;
        public bool LassoOnly { get; set; }
        public bool Blocked { get; set; }
        public bool Dragging { get; private set; }
        public bool Turning { get; private set; }
        public bool? SweepUsesLeftHand => Turning ? left : null;
        public bool? ActiveLeftHand => Active ? left : null;
        public bool Active => Dragging || Turning || Lasso.Count > 0;
        public bool HasDrag => Offset.magnitude >= 6;
        public Vector2 Offset { get; private set; }
        public Vector2 Pivot => anchor;
        public int Degrees => Mathf.Abs(turn) < 5 ? 0 : Mathf.RoundToInt(turn / 5) * 5;

        public CubeGesture(ToioBoard board, ToioActor[] actors, Action<string> notify,
            Action<Vector2> onDrag, Action<int> onTurn = null)
        {
            this.board = board;
            this.actors = actors;
            this.notify = notify;
            this.onDrag = onDrag;
            this.onTurn = onTurn;
        }

        public void Cancel()
        {
            Lasso.Clear();
            Route?.Points.Clear();
            Blocked = Dragging = Turning = leftReady = rightReady = false;
            openSince = -1f;
            Offset = Vector2.zero;
            bearing = null;
            turn = 0;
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
            SelectionChanged?.Invoke();
        }

        bool Begin(ToioMRSetup.HandContact? hand, ref bool ready)
        {
            // After tracking loss or a menu action, a held pose must not start a new gesture.
            if (!hand.HasValue || hand is { pinching: false, fist: false, claw: false })
            {
                ready = hand.HasValue;
                return false;
            }
            var h = hand.Value;
            if ((LassoOnly && !h.pinching) || (h.claw && onTurn == null)) return false;
            if (!ready) return false;
            ready = false;
            return h.pinching ? NearMat(h.tip) : NearMat(h.palm, .18f);
        }

        public bool NearMat(Vector3 point, float maxHeight = .12f, float margin = .025f)
        {
            var local = board.transform.InverseTransformPoint(point);
            var half = board.SizeMeters * .5f;
            return local.y >= -.025f && local.y <= maxHeight &&
                   Mathf.Abs(local.x) <= half.x + margin && Mathf.Abs(local.z) <= half.y + margin;
        }

        public bool Hover(ToioMRSetup setup, out Vector3 hit)
        {
            hit = default;
            if (Active) return false;
            if (leftReady && setup.LeftHand is { pinching: false, fist: false, claw: false } l && NearMat(l.tip))
                hit = board.MatToWorld(board.WorldToMat(l.tip));
            else if (rightReady && setup.RightHand is { pinching: false, fist: false, claw: false } r && NearMat(r.tip))
                hit = board.MatToWorld(board.WorldToMat(r.tip));
            else return false;
            return true;
        }

        public bool Point(ToioMRSetup setup, out Vector3 point)
        {
            if (ToioMRSetup.OnHeadset) return Update(setup, out point) || Hover(setup, out point);
            point = setup.Tip;
            if (!setup.HasPointer || Mouse.current == null)
            {
                Cancel();
                return false;
            }
            if (!Active && !NearMat(point)) return false;
            var right = Mouse.current.rightButton;
            if (Active || setup.Pressed || right.wasPressedThisFrame)
                UpdateDesktop(point, setup.Held, right.isPressed, Keyboard.current?.shiftKey.isPressed == true);
            return true;
        }

        public void UpdateDesktop(Vector3 hit, bool lassoHeld, bool dragHeld, bool turnModifier = false)
        {
            var dots = board.WorldToMat(hit);
            if (LassoOnly) { Trace(dots, lassoHeld); return; }
            if (!Active && dragHeld && turnModifier && onTurn == null) return;
            // Keep the first button in control until it is released.
            if (Turning || (!Active && dragHeld && !lassoHeld && turnModifier && onTurn != null)) Turn(dots, dragHeld);
            else if (Dragging || (!Active && dragHeld && !lassoHeld)) Drag(dots, dragHeld);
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
            // A sweep can rise or swing past the edge after starting over the mat.
            if (!contact.HasValue || (Turning && !NearMat(contact.Value.palm, .28f, .10f)))
            {
                if (Turning && Time.unscaledTime - lastTracked < .2f)
                {
                    // Resume from the next reliable bearing without counting the gap.
                    bearing = null;
                    openSince = -1f;
                    hit = board.MatToWorld(lastHeld);
                    return true;
                }
                Cancel();
                notify(contact.HasValue ? "Left the mat. Try again." : "Hand lost. Open your hand and try again.");
                return true;
            }

            lastTracked = Time.unscaledTime;
            var hand = contact.Value;
            // A fist can pass through a claw while closing, but shouldn't steal an established sweep.
            if (Turning && hand.fist && Time.unscaledTime < fistUntil) Cancel();

            // A half-open fist can lose its classification before the user lets go.
            bool open = !hand.fist && !hand.pinching && !hand.claw &&
                (!(Dragging || Turning) || hand.fingersExtended);
            if (!open) openSince = -1f;
            if ((Dragging && !hand.fist) || (Turning && open))
            {
                // Freeze the preview while confirming release.
                if (open && openSince < 0) openSince = Time.unscaledTime;
                if (!open || Time.unscaledTime - openSince < (Turning ? .2f : .06f))
                {
                    hit = board.MatToWorld(lastHeld);
                    return true;
                }
            }
            // Curling mid-loop must not move the old selection.
            if ((hand.fist || hand.claw) && (LassoOnly || StartedLasso()))
            {
                hit = board.MatToWorld(Lasso[^1]);
                return true;
            }

            if (!open) lastHeld = board.WorldToMat(hand.pinching && !Turning ? hand.tip : hand.palm);
            hit = board.MatToWorld(lastHeld);
            if (Turning || (hand.claw && onTurn != null)) Turn(lastHeld, !open);
            else if (Dragging || hand.fist) Drag(lastHeld, hand.fist);
            else Trace(lastHeld, hand.pinching);

            // The release frame itself counts as showing an open hand.
            if (open)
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

        bool CheckSelection()
        {
            if (Selected.Count == 0)
            {
                Cancel();
                notify("Trace around the cubes first.");
                return false;
            }
            foreach (var actor in actors)
            {
                if (!Selected.ContainsKey(actor)) continue;
                if (!actor.CanMove)
                {
                    Cancel();
                    notify("Selected cube lost. Move canceled.");
                    return false;
                }
                if (!Dragging && !Turning) Selected[actor] = actor.MatPosition;
            }
            return true;
        }

        void Turn(Vector2 point, bool held)
        {
            if (!CheckSelection()) return;
            if (!held)
            {
                if (Degrees == 0) notify("Sweep a wider arc around the selection.");
                else onTurn(Degrees);
                Cancel();
                return;
            }
            if (!Turning)
            {
                Lasso.Clear();
                Turning = true;
                fistUntil = Time.unscaledTime + .15f;
                anchor = Vector2.zero;
                foreach (var start in Selected.Values) anchor += start;
                anchor /= Selected.Count;
            }
            // Mat Y points down, so a clockwise sweep is positive. Reacquire
            // away from the pivot to avoid a half-turn when crossing its center.
            var radius = point - anchor;
            if (radius.sqrMagnitude < 16 * 16) { bearing = null; return; }
            float angle = Mathf.Atan2(radius.y, radius.x) * Mathf.Rad2Deg;
            if (bearing.HasValue) turn = Mathf.Clamp(turn + Mathf.DeltaAngle(bearing.Value, angle), -360, 360);
            if (Degrees != 0) fistUntil = 0;
            bearing = angle;
        }

        void Drag(Vector2 point, bool closed)
        {
            if (!CheckSelection()) return;
            if (closed)
            {
                if (!Dragging)
                {
                    Lasso.Clear();
                    anchor = point;
                    Dragging = true;
                }
                Offset = point - anchor;
                if (Route != null)
                {
                    Blocked = false;
                    Route.Points.Clear();
                    if (!HasDrag) return;
                    StoryZone zone = null;
                    if (Goal != null)
                        foreach (var start in Selected.Values)
                            if (Goal.Contains(start + Offset)) zone = Goal;
                    Blocked = !Route.Plan(Selected, Offset, zone);
                }
                return;
            }

            // Each handler checks its own origin (the real cubes or the last ghost point).
            if (Blocked || (Route != null && HasDrag && Route.Points.Count < 2))
                notify("No clear route. Aim for another spot.");
            else if (HasDrag) onDrag(Route?.Offset ?? Offset);
            Cancel();
        }
    }
}
