using System;
using System.Collections.Generic;
using UnityEngine;

namespace toio.Playground
{
    // Match motion.ts locally so a preview works offline. The same player checks
    // the expanded track against the live mat and other cubes before it moves.
    internal static class StoryPreviewRoute
    {
        const double Rad = Math.PI / 180;
        const int MaxPoses = 60 * StoryPlayback.SamplesPerSecond + 1;

        public static StoryPose[] Build(Vector2 start, float heading, StoryMovement movement) =>
            Valid(movement) ? Expand(start, heading, movement, default) : null;

        public static StoryPose[] Drag(Vector2 start, float heading, IReadOnlyList<Vector2> offsets, bool group) =>
            Expand(start, heading, null, offsets, group);

        static StoryPose[] Expand(Vector2 start, float heading, StoryMovement movement,
            IReadOnlyList<Vector2> offsets, bool group = false)
        {
            var path = new List<StoryPose> { new() { x = start.x, y = start.y, heading = heading } };
            double x = start.x, y = start.y, facing = heading;

            // Interpolate unwrapped headings so signed turns and full spins survive.
            bool Append(double endX, double endY, double degrees, double duration)
            {
                if (!double.IsFinite(duration) || duration > MaxPoses - path.Count) return false;
                int count = (int)Math.Ceiling(duration);
                for (int i = 1; i <= count; i++)
                {
                    double t = (double)i / count;
                    path.Add(new StoryPose
                    {
                        x = (float)(x + (endX - x) * t),
                        y = (float)(y + (endY - y) * t),
                        heading = (float)(facing + degrees * t),
                    });
                }
                x = endX;
                y = endY;
                facing += degrees;
                return true;
            }

            bool Turn(double degrees) => Append(x, y, degrees, Math.Abs(degrees) * Rad * 16);
            if (movement == null)
            {
                for (int i = 1; i < offsets.Count; i++)
                {
                    var delta = offsets[i] - offsets[i - 1];
                    double angle = ((Math.Atan2(delta.y, delta.x) / Rad - facing) % 360 + 540) % 360 - 180;
                    // A shared first turn gives the entire formation time to line up.
                    double duration = group && i == 1 ? Math.PI * 16 : Math.Abs(angle) * Rad * 16;
                    var target = start + offsets[i];
                    if (!Append(x, y, angle, duration) || !Append(target.x, target.y, 0, delta.magnitude)) return null;
                }
                return path.ToArray();
            }
            if (movement.kind == "turn") return Turn(movement.degrees) ? path.ToArray() : null;

            if (movement.Group)
            {
                // As in motion.ts, allow the same half-turn time for everyone
                // before translating by the shared offset in mat coordinates.
                var end = movement.samples[1];
                double angle = ((Math.Atan2(end.y, end.x) / Rad - facing) % 360 + 540) % 360 - 180;
                return Append(x, y, angle, Math.PI * 16) &&
                    Append(x + end.x, y + end.y, 0, Math.Sqrt(end.x * end.x + end.y * end.y)) ? path.ToArray() : null;
            }

            double cos = Math.Cos(heading * Rad), sin = Math.Sin(heading * Rad);
            if (heading % 90 == 0) { cos = Math.Round(cos); sin = Math.Round(sin); }
            if (movement.kind == "move")
            {
                // A negative step travels backwards without changing the heading.
                return Append(x + movement.dots * cos, y + movement.dots * sin, 0, Math.Abs(movement.dots))
                    ? path.ToArray() : null;
            }

            var samples = movement.samples;
            for (int i = 1; i < samples.Length; i++)
            {
                var p = samples[i];
                double endX = start.x + p.x * cos - p.y * sin;
                double endY = start.y + p.x * sin + p.y * cos;
                double dx = endX - x, dy = endY - y;
                double dots = Math.Sqrt(dx * dx + dy * dy);
                double bearing = Math.Atan2(dy, dx) / Rad;
                double angle = dots == 0 ? 0 : ((bearing - facing) % 360 + 540) % 360 - 180;
                // Turn in place at sharp bends. Repeated samples preserve pauses.
                if (Math.Abs(angle) > 35)
                {
                    if (!Turn(angle)) return null;
                    angle = 0;
                }
                double duration = (p.ms - samples[i - 1].ms) * StoryPlayback.SamplesPerSecond / 1000.0;
                if (!Append(endX, endY, angle, Math.Max(dots, duration))) return null;
            }
            return path.ToArray();
        }

        // Bound expansion of shared drawings before allocating per-dot poses.
        static bool Valid(StoryMovement movement)
        {
            if (movement == null) return false;
            if (movement.Group && (movement.members.Length < 2 || (movement.kind != "turn" && !movement.Straight))) return false;
            if (movement.kind == "turn") return movement.degrees is >= -360 and <= 360 and not 0;
            if (movement.kind == "move") return movement.dots is >= -150 and <= 150 and not 0;
            var samples = movement.samples;
            if (movement.kind != "path" || samples == null || samples.Length is < 2 or > 64 ||
                samples[0] is not { x: 0, y: 0, ms: 0 }) return false;
            int previousMs = 0;
            bool moved = false;
            foreach (var p in samples)
            {
                if (p == null || p.ms < previousMs || p.ms > 30000) return false;
                double reach = (double)p.x * p.x + (double)p.y * p.y;
                if (reach > 315 * 315) return false;
                if (reach >= 3 * 3) moved = true;
                previousMs = p.ms;
            }
            return moved;
        }
    }
}
