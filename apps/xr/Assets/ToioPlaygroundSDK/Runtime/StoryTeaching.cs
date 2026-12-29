using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace toio.Playground
{
    // A demonstration only produces mat ink and a relative movement for the story library.
    internal sealed class StoryTeaching
    {
        readonly ToioBoard board;
        readonly Action<string> notify;
        readonly List<Vector2> points = new();
        readonly List<StorySample> samples = new();
        ToioActor owner;
        bool left, leftReady, rightReady, turning;
        Vector2 origin, anchor, forward;
        Vector3 lastPoint;
        float started, heading, bearing, turn;

        public bool Active => owner is not null;
        public StoryMovement Draft { get; private set; }
        public IReadOnlyList<Vector2> Points => points;

        public StoryTeaching(ToioBoard board, Action<string> notify)
        {
            this.board = board;
            this.notify = notify;
        }

        public void Clear()
        {
            owner = null;
            leftReady = rightReady = false;
            Draft = null;
            points.Clear();
            samples.Clear();
        }

        void Cancel(string message)
        {
            Clear();
            notify(message);
        }

        public bool Update(ToioMRSetup setup, ToioActor actor, out Vector3 point)
        {
            point = default;
            if (!actor || !actor.IsTracked || (Active && actor != owner))
            {
                leftReady = rightReady = false;
                if (Active) Cancel("Cube lost or changed. Try again.");
                return false;
            }

            if (ToioMRSetup.OnHeadset)
            {
                if (!Active)
                {
                    bool startLeft = BeginHand(setup.LeftHand, ref leftReady);
                    bool startRight = BeginHand(setup.RightHand, ref rightReady);
                    if (!startLeft && !startRight)
                        return Hover(setup.LeftHand, out point) || Hover(setup.RightHand, out point);
                    left = startLeft;
                }
                var contact = left ? setup.LeftHand : setup.RightHand;
                if (!contact.HasValue)
                {
                    Cancel("Hand lost. Open your hand and try again.");
                    return false;
                }
                var hand = contact.Value;
                point = lastPoint;
                if (!hand.pinching && !hand.claw && !hand.fist)
                {
                    // A narrower grip or a tilted wrist isn't a release.
                    if (turning && !Project(hand.palm, out _))
                    {
                        Cancel("Left the mat. Try again.");
                        return false;
                    }
                    if (turning && hand.fingersBent) return true;
                    // Opening the hand moves the fingers. Keep the last held sample.
                    Finish();
                    leftReady = left;
                    rightReady = !left;
                    return true;
                }
                if (hand.fist || (Active && turning != hand.claw))
                {
                    Cancel("Gesture changed. Open your hand and try again.");
                    return true;
                }
                if (hand.claw)
                {
                    // Mat +Y is local -Z. A clockwise wrist turn increases the cube heading.
                    var axis = board.transform.InverseTransformDirection(hand.palmForward);
                    return Record(actor, hand.palm, true, true, out point, Angle(new Vector2(axis.x, -axis.z)));
                }
                return Record(actor, hand.tip, false, true, out point);
            }

            if (!setup.HasPointer || Mouse.current == null)
            {
                rightReady = false;
                if (Active) Cancel("Pointer lost. Try again.");
                return false;
            }
            // Sample the edge here just like the left drag in ToioMRSetup. A
            // held button cannot restart a cancelled capture until released.
            bool right = Mouse.current.rightButton.isPressed;
            bool arc = Active ? turning : right && rightReady;
            rightReady = !right;
            if (!Active && !setup.Pressed && !arc) return Project(setup.Tip, out point);
            return Record(actor, setup.Tip, arc, arc ? right : setup.Held, out point);
        }

        bool BeginHand(ToioMRSetup.HandContact? hand, ref bool ready)
        {
            // Require an open hand after a menu action, capture or tracking loss.
            bool begin = ready && hand is { } h && (h.down || h.claw)
                && Project(h.claw ? h.palm : h.tip, out _);
            ready = hand is { pinching: false, fist: false, claw: false };
            return begin;
        }

        bool Hover(ToioMRSetup.HandContact? hand, out Vector3 point)
        {
            point = default;
            return hand is { pinching: false, fist: false, claw: false } h && Project(h.tip, out point);
        }

        bool Project(Vector3 input, out Vector3 point)
        {
            var local = board.transform.InverseTransformPoint(input);
            var half = board.SizeMeters * .5f;
            point = board.MatToWorld(board.WorldToMat(input));
            return local.y >= -.025f && local.y <= .18f &&
                Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.z) <= half.y;
        }

        bool Record(ToioActor actor, Vector3 input, bool rotate, bool held, out Vector3 point, float? dial = null)
        {
            if (!Project(input, out point))
            {
                if (Active) Cancel("Left the mat. Try again.");
                return false;
            }
            lastPoint = point;
            var dots = board.WorldToMat(input);
            if (!Active)
            {
                if (!rotate && !board.TryGetMatTarget(actor.MatPosition, out _))
                {
                    notify("Move the cube inside the playable area first.");
                    return true;
                }
                Clear();
                owner = actor;
                turning = rotate;
                origin = actor.MatPosition;
                heading = actor.Heading;
                forward = Direction(heading);
                anchor = dots;
                started = Time.unscaledTime;
                bearing = dial ?? Angle(dots - origin);
                turn = 0;
                if (!rotate)
                {
                    samples.Add(new StorySample());
                    points.Add(origin);
                }
            }
            if (turning)
            {
                var radius = dots - origin;
                if (!dial.HasValue && radius.magnitude < 16)
                {
                    Cancel("Trace an arc around the cube, clear of its center.");
                    return true;
                }
                float angle = dial ?? Angle(radius);
                turn = Mathf.Clamp(turn + Mathf.DeltaAngle(bearing, angle), -360, 360);
                bearing = angle;
                DrawTurn(points, origin, heading, Degrees);
            }
            else if (Time.unscaledTime - started >= 30)
            {
                Finish();
                if (Draft != null) notify("Kept the first 30 seconds of this path.");
                return true;
            }
            else AddSample(origin + (dots - anchor));
            if (!held) Finish();
            return true;
        }

        static float Angle(Vector2 v) => Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;
        static int Round(float value) => Mathf.FloorToInt(value + .5f); // Match JS Math.round.
        int Degrees => ToioMRSetup.OnHeadset && Mathf.Abs(turn) < 5 ? 0 : Round(turn / 5) * 5;
        bool Moved(int distance) => samples.Exists(p => p.x * p.x + p.y * p.y >= distance * distance);

        Vector2 LocalOffset(Vector2 target) => Rotate(new Vector2(forward.x, -forward.y), target - origin);

        Vector2 RoundInside(Vector2 local)
        {
            var rounded = new Vector2(Round(local.x), Round(local.y));
            var target = origin + Rotate(forward, rounded);
            if (board.TryGetMatTarget(target, out _)) return rounded;

            // Rounding in the cube's frame can cross a mat edge by up to sqrt(0.5) dots.
            var rect = board.PlayableRect;
            var inset = Vector2.one * .71f;
            local = LocalOffset(Vector2.Max((Vector2)rect.min + inset, Vector2.Min(target, (Vector2)rect.max - inset)));
            return new Vector2(Round(local.x), Round(local.y));
        }

        void AddSample(Vector2 target)
        {
            var rect = board.PlayableRect;
            var offset = RoundInside(LocalOffset(Vector2.Max(rect.min, Vector2.Min(target, rect.max))));
            int ms = Round((Time.unscaledTime - started) * 1000);
            var last = samples[^1];
            bool moved = offset != Offset(last);
            bool held = ms - last.ms > 150;
            if (!moved && !held) return;
            if (moved && held)
            {
                samples.Add(new StorySample { x = last.x, y = last.y, ms = ms - 16 });
                points.Add(points[^1]);
            }
            samples.Add(new StorySample { x = (int)offset.x, y = (int)offset.y, ms = ms });
            points.Add(origin + Rotate(forward, offset));
        }

        void Finish()
        {
            owner = null;
            if (turning && Mathf.Abs(Degrees) >= 5)
                Draft = new StoryMovement { kind = "turn", degrees = Degrees };
            else if (!turning && Moved(3))
            {
                Straighten();
                Draft = new StoryMovement { kind = "path", samples = Simplify() };
                DrawPath(points, origin, forward, Draft.samples);
            }
            else if (!turning) Cancel("Draw a longer path.");
            else Cancel(ToioMRSetup.OnHeadset ? "Turn your wrist a little farther." : "Trace a wider arc.");
        }

        static Vector2 Offset(StorySample p) => new(p.x, p.y);

        void Straighten()
        {
            // Project only a narrow, forward-progressing stroke onto its chord.
            // Keep the original times and distances along it, including holds.
            var end = Offset(samples[^1]);
            float length = end.magnitude;
            if (length < 12) return;
            var axis = end / length;
            float tolerance = Mathf.Clamp(length * .05f, 2, 4);
            float furthest = 0;
            foreach (var sample in samples)
            {
                var p = Offset(sample);
                float along = Vector2.Dot(axis, p);
                if (along < furthest - tolerance || (p - axis * along).magnitude > tolerance) return;
                furthest = Mathf.Max(furthest, along);
            }
            furthest = 0;
            foreach (var sample in samples)
            {
                furthest = Mathf.Clamp(Vector2.Dot(axis, Offset(sample)), furthest, length);
                var p = RoundInside(axis * furthest);
                sample.x = (int)p.x;
                sample.y = (int)p.y;
            }
        }

        // As in motion.ts, split where interpolation by elapsed time misses the stroke most.
        StorySample[] Simplify()
        {
            var kept = new List<int> { 0, samples.Count - 1 };
            while (kept.Count < 64)
            {
                float error = 1.5f * 1.5f;
                int split = 0, at = 0;
                for (int j = 1; j < kept.Count; j++)
                {
                    int first = kept[j - 1], last = kept[j];
                    var a = samples[first];
                    var b = samples[last];
                    for (int i = first + 1; i < last; i++)
                    {
                        var p = samples[i];
                        float t = a.ms == b.ms ? (float)(i - first) / (last - first)
                            : (float)(p.ms - a.ms) / (b.ms - a.ms);
                        float deviation = (Offset(p) - Vector2.Lerp(Offset(a), Offset(b), t)).sqrMagnitude;
                        if (deviation <= error) continue;
                        error = deviation;
                        split = i;
                        at = j;
                    }
                }
                if (split == 0) break;
                kept.Insert(at, split);
            }
            return kept.ConvertAll(i => samples[i]).ToArray();
        }

        static Vector2 Direction(float degrees)
        {
            float angle = degrees * Mathf.Deg2Rad;
            var axis = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            return degrees % 90 == 0 ? new Vector2(Round(axis.x), Round(axis.y)) : axis;
        }

        static Vector2 Rotate(Vector2 axis, Vector2 p) =>
            new(axis.x * p.x - axis.y * p.y, axis.y * p.x + axis.x * p.y);

        static void DrawPath(List<Vector2> line, Vector2 start, Vector2 axis, StorySample[] path)
        {
            line.Clear();
            foreach (var p in path) line.Add(start + Rotate(axis, Offset(p)));
        }

        static void DrawTurn(List<Vector2> line, Vector2 center, float heading, int degrees)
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
            else DrawPath(line, start, Direction(actor.Heading), movement.samples);
            return line;
        }
    }
}
