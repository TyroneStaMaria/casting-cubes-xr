using System.Collections.Generic;
using UnityEngine;

namespace toio.Playground
{
    // Work in offsets from the grab so a selection can follow one route in formation.
    // Only the preview uses this map. Playback rechecks the entire route at release.
    internal sealed class DragRoute
    {
        const int Step = 6;
        const float Padding = 6; // Tracking error and room to turn at a corner.
        const float EndpointPadding = 4; // Leave room for two actors in one landmark.
        const int MaxAdjustment = 48;
        readonly List<(Vector2 a, Vector2 b, float radius)> obstacles = new();
        readonly List<(Vector2 point, int parent)> reachable = new();
        readonly HashSet<Vector2> visited = new();
        readonly List<Vector2> chain = new();
        int count;
        Vector2 min, max;

        public readonly List<Vector2> Points = new();
        public readonly Dictionary<ToioActor, StoryZone> Goals = new();
        public Vector2 Offset => Points[^1];

        void Obstacle(Vector2 a, Vector2 b, float radius)
        {
            var shape = (a, b, radius);
            if (count == obstacles.Count) obstacles.Add(shape);
            else if (obstacles[count] == shape) { count++; return; }
            else obstacles[count] = shape;
            reachable.Clear();
            count++;
        }

        // Reuse the reachable cells while just the hand moves. A changed cube,
        // block, mat or selection invalidates the map, including during a drag.
        bool Map(Dictionary<ToioActor, Vector2> selection)
        {
            count = 0;
            var lo = Vector2.negativeInfinity;
            var hi = Vector2.positiveInfinity;
            foreach (var (actor, from) in selection)
            {
                if (!actor || !actor.CanMove || actor.manager.Manager == null) return false;
                foreach (var (other, start) in selection)
                    if (actor != other && Vector2.Distance(from, start) < StoryPlayback.Clearance) return false;
                var bounds = actor.manager.board.PlayableRect;
                lo = Vector2.Max(lo, bounds.min - from);
                hi = Vector2.Min(hi, bounds.max - from);
                foreach (var wall in actor.Navigator.Walls())
                    Obstacle(new Vector2((float)wall.point1.x, (float)wall.point1.y) - from,
                        new Vector2((float)wall.point2.x, (float)wall.point2.y) - from,
                        (float)(actor.Navigator.avoid.margin + wall.margin));
                foreach (var nav in actor.manager.Manager.navigators)
                {
                    var cube = nav.cube;
                    if (!cube.isConnected || !cube.isGrounded) continue;
                    bool moving = false;
                    foreach (var member in selection.Keys)
                        if (member.Cube == cube) { moving = true; break; }
                    if (moving) continue;
                    var center = cube.pos - from;
                    Obstacle(center, center, StoryPlayback.Clearance);
                }
            }
            if (count < obstacles.Count)
            {
                obstacles.RemoveRange(count, obstacles.Count - count);
                reachable.Clear();
            }
            if (min != lo || max != hi) reachable.Clear();
            min = lo;
            max = hi;
            return selection.Count > 0 && Clear(Vector2.zero, 0);
        }

        bool Inside(Vector2 p) => p.x >= min.x && p.y >= min.y && p.x <= max.x && p.y <= max.y;

        bool Clear(Vector2 p, float extra)
        {
            if (!Inside(p)) return false;
            foreach (var (a, b, radius) in obstacles)
            {
                var edge = b - a;
                float t = edge.sqrMagnitude == 0 ? 0 : Mathf.Clamp01(Vector2.Dot(p - a, edge) / edge.sqrMagnitude);
                if ((p - a - edge * t).sqrMagnitude < (radius + extra) * (radius + extra)) return false;
            }
            return true;
        }

        bool Visible(Vector2 a, Vector2 b)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / 3));
            for (int i = 1; i <= steps; i++)
            {
                var p = Vector2.Lerp(a, b, (float)i / steps);
                // Ease into the extra buffer while leaving a tight spot. The
                // physical clearance always applies, even at either endpoint.
                // Neighboring grid points can straddle the edge of a rounded
                // obstacle. Reserve one dot of their padding for the chord.
                float extra = Mathf.Min(Padding - 1, p.magnitude * .5f);
                if (!Clear(p, Mathf.Min(extra, EndpointPadding + Vector2.Distance(p, b) * .5f))) return false;
            }
            return true;
        }

        void Explore()
        {
            if (reachable.Count > 0) return;
            visited.Clear();
            visited.Add(Vector2.zero);
            reachable.Add((Vector2.zero, -1));
            for (int i = 0; i < reachable.Count; i++)
            for (int y = -1; y <= 1; y++)
            for (int x = -1; x <= 1; x++)
            {
                var p = reachable[i].point + new Vector2(x, y) * Step;
                if (visited.Add(p) && Clear(p, Padding)) reachable.Add((p, i));
            }
        }

        bool Connect(Vector2 target)
        {
            if (Visible(Vector2.zero, target))
            {
                Points.Add(Vector2.zero);
                Points.Add(target);
                return true;
            }

            // The final connection may begin away from the landmark.
            Explore();
            float best = 4 * Step * Step;
            int end = -1;
            for (int i = 1; i < reachable.Count; i++)
            {
                var p = reachable[i].point;
                float error = (p - target).sqrMagnitude;
                if (error >= best || !Visible(p, target)) continue;
                best = error;
                end = i;
            }
            if (end < 0) return false;

            // Collapse the grid walk to the longest clear straight legs.
            chain.Clear();
            if (target != reachable[end].point) chain.Add(target);
            for (int i = end; i >= 0; i = reachable[i].parent) chain.Add(reachable[i].point);
            Points.Add(Vector2.zero);
            for (int i = chain.Count - 1; i > 0;)
            {
                int j = 0;
                while (j < i && !Visible(Offset, chain[j])) j++;
                if (j == i) { Points.Clear(); return false; }
                Points.Add(chain[j]);
                i = j;
            }
            return true;
        }

        public bool Plan(Dictionary<ToioActor, Vector2> selection, Vector2 offset, bool suggestion = false)
        {
            Points.Clear();
            if (!Map(selection)) return false;

            // Keep a common target rectangle inside the rounded guides and playable mat.
            bool aimed = Goals.Count > 0;
            var low = min;
            var high = max;
            foreach (var (actor, zone) in Goals)
            {
                if (!selection.TryGetValue(actor, out var start)) return false;
                if (!suggestion && !zone.Near(start + offset)) { aimed = false; break; }
                var padding = Vector2.one * (StoryZone.GuideMargin - StoryZone.Radius);
                low = Vector2.Max(low, zone.Bounds.min - padding - start);
                high = Vector2.Min(high, zone.Bounds.max + padding - start);
            }
            if (aimed && suggestion)
            {
                if (low.x > high.x || low.y > high.y) return false;
                offset = Vector2.Max(low, Vector2.Min(offset, high));
            }
            if (!Inside(offset)) return false;
            if ((!suggestion || offset.sqrMagnitude >= 144) && Clear(offset, EndpointPadding))
            {
                if (Connect(offset)) return true;
                // Don't snap a clear but unreachable drag to the near side of a barrier.
                if (!suggestion) return false;
            }

            Explore();
            float best = suggestion ? float.PositiveInfinity : MaxAdjustment * MaxAdjustment;
            Vector2 target = default;

            void Consider(Vector2 p)
            {
                float error = (p - offset).sqrMagnitude;
                if (error >= best || (suggestion ? p.sqrMagnitude < 144 : Vector2.Dot(p, offset) <= 0)) return;
                if (aimed)
                    foreach (var (actor, zone) in Goals)
                        if (!zone.Near(selection[actor] + p)) return;
                best = error;
                target = p;
            }
            for (int i = 1; i < reachable.Count; i++) Consider(reachable[i].point);
            if (target != default && Connect(target)) return true;
            if (!aimed) return false;

            // A clear corner across a prop mustn't hide a reachable one on this side.
            target = default;
            for (int i = 0; i < 4; i++)
            {
                var p = new Vector2(i < 2 ? low.x : high.x, i % 2 == 0 ? low.y : high.y);
                if (!Clear(p, EndpointPadding) || !Connect(p)) continue;
                Consider(p);
                Points.Clear();
            }
            return target != default && Connect(target);
        }
    }
}
