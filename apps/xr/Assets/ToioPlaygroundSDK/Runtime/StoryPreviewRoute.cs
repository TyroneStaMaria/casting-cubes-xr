using System;
using System.Collections.Generic;

namespace toio.Playground
{
    // Builds a bounded single-actor preview track with libs/story/src/motion.ts semantics.
    internal static class StoryPreviewRoute
    {
        internal const float SamplesPerSecond = 80;
        internal const int MaxSamples = 64;
        internal const int MaxTurnDegrees = 360;
        internal const int MaxMoveDots = 150;
        internal const int MaxPathReach = 315;
        internal const int MaxPathDurationMs = 30000;
        internal const int MinPathMove = 3;
        internal const int MaxTrackPoses = 4801; // Up to 60 s at 80 samples/s plus start pose.

        const double Rad = Math.PI / 180;
        const double TurnRadius = 16;
        const double DirectBendLimit = 35;

        public static bool TryBuild(int rover, float x, float y, float heading, StoryMovement movement,
            out StoryTrack track, out string error)
        {
            track = null;
            if (rover < 1) return Fail("Select a valid cube first.", out error);
            if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(heading))
                return Fail("Invalid cube pose.", out error);
            if (movement == null) return Fail("Choose a movement to preview.", out error);

            var route = new Trajectory(x, y, heading);
            switch (movement.kind)
            {
                case "turn":
                    if (movement.degrees == 0 || movement.degrees < -MaxTurnDegrees || movement.degrees > MaxTurnDegrees)
                        return Fail("Use turns of 1-360 degrees.", out error);
                    if (!route.Turn(movement.degrees)) return Fail("Preview route is too long.", out error);
                    break;
                case "move":
                    if (movement.dots == 0 || movement.dots < -MaxMoveDots || movement.dots > MaxMoveDots)
                        return Fail("Use steps of 1-150 dots.", out error);
                    var (moveCos, moveSin) = Direction(heading);
                    if (!route.Append(x + movement.dots * moveCos, y + movement.dots * moveSin, 0, Math.Abs(movement.dots)))
                        return Fail("Preview route is too long.", out error);
                    break;
                case "path":
                    if (!ValidatePath(movement.samples, out error)) return false;
                    var (cos, sin) = Direction(heading);
                    var samples = movement.samples;
                    for (int i = 1; i < samples.Length; i++)
                    {
                        var a = samples[i - 1];
                        var b = samples[i];
                        double targetX = x + b.x * cos - b.y * sin;
                        double targetY = y + b.x * sin + b.y * cos;
                        double duration = (b.ms - a.ms) * (double)SamplesPerSecond / 1000;
                        if (!route.Travel(targetX, targetY, duration))
                            return Fail("Preview route is too long.", out error);
                    }
                    break;
                default:
                    return Fail("Unsupported movement kind.", out error);
            }

            if (route.Count < 2) return Fail("Invalid movement.", out error);
            string label = string.IsNullOrWhiteSpace(movement.name) ? movement.kind : movement.name;
            track = new StoryTrack { rover = rover, primitives = new[] { label }, path = route.ToArray() };
            error = null;
            return true;
        }

        static bool ValidatePath(StorySample[] samples, out string error)
        {
            if (samples == null || samples.Length < 2 || samples.Length > MaxSamples)
                return Fail("Teach a path on the mat lasting up to 30 seconds.", out error);
            var start = samples[0];
            if (start == null || start.x != 0 || start.y != 0 || start.ms != 0)
                return Fail("Teach a path on the mat lasting up to 30 seconds.", out error);

            bool moved = false;
            int previousMs = 0;
            const long maxReachSq = (long)MaxPathReach * MaxPathReach;
            const long minMoveSq = (long)MinPathMove * MinPathMove;
            for (int i = 0; i < samples.Length; i++)
            {
                var p = samples[i];
                if (p == null) return Fail("Teach a path on the mat lasting up to 30 seconds.", out error);
                long reachSq = (long)p.x * p.x + (long)p.y * p.y;
                if (reachSq > maxReachSq || p.ms < 0 || p.ms > MaxPathDurationMs || p.ms < previousMs)
                    return Fail("Teach a path on the mat lasting up to 30 seconds.", out error);
                if (reachSq >= minMoveSq) moved = true;
                previousMs = p.ms;
            }
            if (!moved) return Fail("Teach a path on the mat lasting up to 30 seconds.", out error);
            error = null;
            return true;
        }

        static (double cos, double sin) Direction(double heading)
        {
            double angle = heading * Rad;
            double cos = Math.Cos(angle);
            double sin = Math.Sin(angle);
            // Keep cardinal travel exactly parallel to the mat boundary.
            return heading % 90 == 0 ? (Math.Round(cos), Math.Round(sin)) : (cos, sin);
        }

        static double SignedTurn(double degrees) => ((degrees % 360 + 540) % 360) - 180;

        static bool Fail(string reason, out string error)
        {
            error = reason;
            return false;
        }

        sealed class Trajectory
        {
            readonly List<StoryPose> poses = new();
            double x, y, heading;

            public int Count => poses.Count;

            public Trajectory(double x, double y, double heading)
            {
                this.x = x;
                this.y = y;
                this.heading = heading;
                poses.Add(new StoryPose { x = (float)x, y = (float)y, heading = (float)heading });
            }

            // One pose per dot of the speed budget, with unwrapped headings so full turns survive playback.
            public bool Append(double targetX, double targetY, double degrees, double duration)
            {
                if (!double.IsFinite(duration) || duration > MaxTrackPoses) return false;
                int count = duration <= 0 ? 0 : (int)Math.Ceiling(duration);
                if (count < 0 || poses.Count + count > MaxTrackPoses) return false;
                double fromX = x, fromY = y, fromHeading = heading;
                for (int i = 1; i <= count; i++)
                {
                    double t = (double)i / count;
                    poses.Add(new StoryPose
                    {
                        x = (float)(i == count ? targetX : fromX + (targetX - fromX) * t),
                        y = (float)(i == count ? targetY : fromY + (targetY - fromY) * t),
                        heading = (float)(fromHeading + degrees * t),
                    });
                }
                if (count > 0)
                {
                    x = targetX;
                    y = targetY;
                    heading = fromHeading + degrees;
                }
                return true;
            }

            public bool Turn(double degrees) => Append(x, y, degrees, Math.Abs(degrees) * Rad * TurnRadius);

            public bool Travel(double targetX, double targetY, double duration)
            {
                double dx = targetX - x;
                double dy = targetY - y;
                double dots = Math.Sqrt(dx * dx + dy * dy);
                double angle = dots > 0 ? SignedTurn(Math.Atan2(dy, dx) / Rad - heading) : 0;
                if (Math.Abs(angle) > DirectBendLimit)
                {
                    if (!Turn(angle)) return false;
                    angle = 0;
                }
                return Append(targetX, targetY, angle, Math.Max(dots, duration));
            }

            public StoryPose[] ToArray() => poses.ToArray();
        }
    }
}
