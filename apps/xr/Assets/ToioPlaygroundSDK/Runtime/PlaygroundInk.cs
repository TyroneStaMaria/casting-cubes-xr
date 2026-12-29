using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

namespace toio.Playground
{
    // All dimensions are meters so the preview and passthrough overlays agree.
    internal sealed class PlaygroundInk
    {
        static readonly Color ZoneColor = new Color32(167, 191, 210, 255);
        readonly Material material;
        readonly ToioBoard board;
        readonly LineRenderer beam, cursor, outline, lasso, turnCenter;
        readonly List<LineRenderer> storyPaths = new();
        readonly List<Vector2> turnArc = new();
        readonly LineRenderer ghost, nextLeg;
        readonly RectTransform waypointLabels;
        readonly List<RectTransform> labels = new();
        readonly List<Image> performerNumbers = new();
        readonly LineRenderer otherBeam, otherCursor;
        readonly LineRenderer[] corners = new LineRenderer[4];
        readonly LineRenderer[] stems = new LineRenderer[4], hoops = new LineRenderer[4];
        readonly LineRenderer pinGrip, pinHoop, pinStem;
        readonly MaterialPropertyBlock colors = new();
        readonly Transform handles, pivot, storyZoneRoot;
        readonly List<LineRenderer> storyZones = new();
        readonly Image[] landmarks = new Image[4], castMarkers = new Image[4], suggestedSpots = new Image[4];
        readonly Text[] landmarkNames = new Text[4];
        Image blockedTarget;
        readonly List<(ToioActor actor, LineRenderer ring, LineRenderer guide,
                       LineRenderer target, LineRenderer drag)> selections = new();

        public PlaygroundInk(Transform root, ToioBoard board, Material ink)
        {
            this.board = board;
            material = ink;
            beam = Line(root, "Aim", .0013f, PlaygroundPanel.Mint);
            cursor = Ring(root, "Pointer", .006f, .002f, Color.white);
            // The board is inactive until the first alignment. Its preview must still be visible.
            outline = Line(root, "Mat bounds", .002f, PlaygroundPanel.Mint);
            outline.loop = true;
            lasso = Line(board.transform, "Selection lasso", .003f, PlaygroundPanel.Mint);
            lasso.loop = true;
            lasso.transform.localPosition = Vector3.up * .004f;
            turnCenter = Ring(board.transform, "Turn center", .008f, .0025f, Color.white);
            turnCenter.enabled = false;
            nextLeg = Line(board.transform, "Next leg", .002f, PlaygroundPanel.Amber);
            nextLeg.positionCount = 2;
            nextLeg.transform.localPosition = Vector3.up * .002f;
            ghost = Line(board.transform, "Path ghost", .0025f, PlaygroundPanel.Amber);
            const float r = .016f;
            ghost.loop = true;
            ghost.positionCount = 7;
            ghost.SetPositions(new[] {
                new Vector3(-r, 0, -r), new Vector3(r, 0, -r), new Vector3(r, 0, r),
                new Vector3(.007f, 0, r), new Vector3(0, 0, r + .007f),
                new Vector3(-.007f, 0, r), new Vector3(-r, 0, r)
            });
            nextLeg.enabled = ghost.enabled = false;
            var canvas = new GameObject("Waypoints", typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            waypointLabels = (RectTransform)canvas.transform;
            waypointLabels.SetParent(board.transform, false);
            waypointLabels.localRotation = Quaternion.Euler(90, 0, 0);
            waypointLabels.localPosition = Vector3.up * .004f;
            waypointLabels.localScale = Vector3.one * .00034f;
            storyZoneRoot = new GameObject("Story zones").transform;
            storyZoneRoot.SetParent(board.transform, false);
            storyZoneRoot.localPosition = Vector3.up * .0012f;
            var half = board.SizeMeters * .5f;
            outline.positionCount = 4;
            outline.SetPositions(new[] {
                new Vector3(-half.x, .001f, -half.y), new Vector3(-half.x, .001f, half.y),
                new Vector3(half.x, .001f, half.y), new Vector3(half.x, .001f, -half.y)
            });
            handles = new GameObject("Mat placement").transform;
            handles.SetParent(outline.transform, false);
            handles.gameObject.SetActive(false);
            for (int i = 0; i < corners.Length; i++)
            {
                corners[i] = Ring(handles, "Turn", MatPlacement.CornerRadius, .004f, PlaygroundPanel.Amber);
                var foot = outline.GetPosition(i);
                corners[i].transform.localPosition = foot;
                if (!ToioMRSetup.OnHeadset) continue;

                var center = new Vector3(foot.x, MatPlacement.HandleHeight, foot.z);
                corners[i].transform.localPosition = center;
                hoops[i] = Ring(corners[i].transform, "Grip", MatPlacement.CornerRadius, .004f, PlaygroundPanel.Amber);
                hoops[i].transform.localRotation = Quaternion.Euler(90, 0, 0);
                stems[i] = Line(handles, "Corner stem", .0015f, PlaygroundPanel.Amber);
                stems[i].positionCount = 2;
                stems[i].SetPosition(0, foot);
                stems[i].SetPosition(1, center - Vector3.up * MatPlacement.CornerRadius);
            }
            pivot = Ring(handles, "Rotation center", .008f, .0025f, Color.white).transform;
            if (ToioMRSetup.OnHeadset)
            {
                otherBeam = Line(root, "Other hand aim", .001f, PlaygroundPanel.Mint);
                otherCursor = Ring(root, "Other hand pointer", .005f, .0015f, PlaygroundPanel.Mint);
                otherBeam.enabled = otherCursor.enabled = false;
                const float radius = .035f;
                pinStem = Line(outline.transform, "Center pin", .004f, PlaygroundPanel.Amber);
                pinStem.positionCount = 2;
                pinStem.SetPosition(0, Vector3.zero);
                pinStem.SetPosition(1, Vector3.up * (MatPlacement.HandleHeight - radius));
                pinGrip = Ring(pinStem.transform, "Pin grip", radius, .005f, PlaygroundPanel.Amber);
                pinGrip.transform.localPosition = Vector3.up * MatPlacement.HandleHeight;
                pinHoop = Ring(pinGrip.transform, "Grip", radius, .005f, PlaygroundPanel.Amber);
                pinHoop.transform.localRotation = Quaternion.Euler(90, 0, 0);
                Ring(pinStem.transform, "Pin point", .003f, .004f, Color.white);
                Ring(pinStem.transform, "Pin shadow", .018f, .002f, PlaygroundPanel.Mint);
                pinStem.gameObject.SetActive(false);
            }
            var arrow = Line(handles, "Top edge", .003f, PlaygroundPanel.Mint);
            arrow.positionCount = 3;
            arrow.SetPositions(new[] {
                new Vector3(-.018f, .002f, half.y - .026f), new Vector3(0, .002f, half.y - .008f),
                new Vector3(.018f, .002f, half.y - .026f)
            });
        }

        LineRenderer Line(Transform parent, string name, float width, Color color)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(parent, false);
            line.useWorldSpace = false;
            line.positionCount = 0;
            line.numCornerVertices = 3;
            line.widthMultiplier = width;
            line.sharedMaterial = material;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Tint(line, color);
            return line;
        }

        void Tint(LineRenderer line, Color color)
        {
            colors.SetColor("_BaseColor", color);
            line.SetPropertyBlock(colors);
        }

        LineRenderer Ring(Transform parent, string name, float radius, float width, Color color)
        {
            var ring = Line(parent, name, width, color);
            ring.loop = true;
            ring.positionCount = 40;
            for (int i = 0; i < ring.positionCount; i++)
                ring.SetPosition(i, Quaternion.Euler(0, i * 360f / ring.positionCount, 0) * Vector3.right * radius);
            return ring;
        }

        static void Aim(LineRenderer line, Vector3 origin, Vector3 hit)
        {
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.SetPosition(0, origin);
            line.SetPosition(1, hit);
        }

        public void Pointer(ToioMRSetup setup, Vector3 hit, bool show, bool onBoard, MatPlacement placement,
                            Vector3 touchNormal = default, bool active = false, (Vector3 origin, Vector3 hit)? otherAim = null)
        {
            outline.enabled = setup.IsAligned || placement != null;
            bool moving = ToioMRSetup.OnHeadset && placement is { Dragging: true };
            bool pin = ToioMRSetup.OnHeadset && placement is { SettingCenter: true };
            outline.widthMultiplier = moving ? .004f : .002f;
            Tint(outline, moving ? Color.white : PlaygroundPanel.Mint);
            bool showHandles = placement != null && !pin;
            if (handles.gameObject.activeSelf != showHandles) handles.gameObject.SetActive(showHandles);
            if (ToioMRSetup.OnHeadset && pinStem.gameObject.activeSelf != pin) pinStem.gameObject.SetActive(pin);
            if (pin)
            {
                outline.transform.SetPositionAndRotation(placement.HoldingPin ? placement.PinTip : placement.Preview.position,
                    placement.Preview.rotation);
                pinStem.transform.position = placement.PinTip;
                bool hover = placement.PinNear(setup.LeftHand) || placement.PinNear(setup.RightHand);
                var color = placement.HoldingPin ? PlaygroundPanel.Mint : hover ? Color.white : PlaygroundPanel.Amber;
                pinGrip.widthMultiplier = pinHoop.widthMultiplier = placement.HoldingPin || hover ? .007f : .005f;
                Tint(pinGrip, color);
                Tint(pinHoop, color);
                Tint(pinStem, color);
            }
            else if (placement != null)
            {
                outline.transform.SetPositionAndRotation(placement.Preview.position, placement.Preview.rotation);
                pivot.localPosition = placement.Pivot + Vector3.up * .003f;
                if (ToioMRSetup.OnHeadset)
                {
                    for (int i = 0; i < corners.Length; i++)
                    {
                        bool opposite = placement.HeldCorner >= 0 && i == placement.OppositeCorner;
                        bool held = i == placement.HeldCorner || (opposite && placement.Turning);
                        // The other hand can still be pointing at the menu.
                        bool hover = placement.IsHovered(i);
                        corners[i].enabled = hoops[i].enabled = stems[i].enabled = !moving || held || opposite;
                        corners[i].widthMultiplier = hoops[i].widthMultiplier =
                            held ? .007f : hover ? .006f : opposite ? .005f : .003f;
                        var color = held ? PlaygroundPanel.Mint : hover ? Color.white : PlaygroundPanel.Amber;
                        Tint(corners[i], color);
                        Tint(hoops[i], color);
                        Tint(stems[i], color);
                    }
                }
                foreach (var (actor, _, guide, _, _) in selections)
                {
                    guide.enabled = placement.TryCubePoint(actor, out var point);
                    if (guide.enabled) guide.transform.localPosition = point + Vector3.up * .002f;
                }
            }
            else if (setup.IsAligned)
                outline.transform.SetPositionAndRotation(board.transform.position, board.transform.rotation);
            bool touching = touchNormal != Vector3.zero;
            cursor.enabled = show && !(pin && onBoard);
            if (cursor.enabled)
            {
                // Follow the displayed handle even while the level preview is smoothing.
                int corner = ToioMRSetup.OnHeadset && onBoard && placement != null
                    ? (moving ? placement.HeldCorner : placement.HoveredCorner) : -1;
                if (corner >= 0) hit = corners[corner].transform.position;
                var normal = onBoard ? outline.transform.up : touching ? touchNormal : -setup.Pointer.direction;
                cursor.transform.SetPositionAndRotation(hit + normal * .003f, onBoard ? outline.transform.rotation :
                    Quaternion.FromToRotation(Vector3.up, normal));
                Tint(cursor, !active ? Color.white : corner >= 0 ? PlaygroundPanel.Mint : PlaygroundPanel.Amber);
                cursor.transform.localScale = Vector3.one * (active ? .6f : 1);
            }
            if (ToioMRSetup.OnHeadset)
            {
                otherBeam.enabled = otherCursor.enabled = otherAim.HasValue;
                if (otherAim is { } other)
                {
                    Aim(otherBeam, other.origin, other.hit);
                    var normal = (other.origin - other.hit).normalized;
                    otherCursor.transform.SetPositionAndRotation(other.hit + normal * .003f,
                        Quaternion.FromToRotation(Vector3.up, normal));
                }
            }
            beam.enabled = setup.HasPointer && ToioMRSetup.OnHeadset && !touching && !(placement != null && onBoard);
            if (beam.enabled) Aim(beam, setup.Pointer.origin, show ? hit : setup.Pointer.GetPoint(.65f));
        }

        public void MarkActor(ToioActor actor)
        {
            var ring = Ring(actor.transform, "Selection", .024f, .0025f, actor.color);
            ring.transform.localPosition = Vector3.up * .002f;
            var guide = Ring(handles, actor.role + " position", MatPlacement.CubeRadius, .003f, actor.color);
            var target = Ring(board.transform, actor.role + " target", .014f, .0025f, PlaygroundPanel.Amber);
            var drag = Line(board.transform, actor.role + " drag", .002f, PlaygroundPanel.Mint);
            drag.positionCount = 2;
            drag.transform.localPosition = Vector3.up * .003f;
            selections.Add((actor, ring, guide, target, drag));
        }

        public void Destination(CubeGesture gesture, bool aligned, StoryPlayback playback)
        {
            bool blocked = gesture.Route?.Goals.Count > 0 && gesture.Dragging && gesture.Blocked;
            if (blockedTarget) blockedTarget.gameObject.SetActive(blocked);
            turnCenter.enabled = aligned && gesture.Turning;
            if (turnCenter.enabled)
                turnCenter.transform.localPosition = board.MatToLocal(gesture.Pivot) + Vector3.up * .027f;
            int count = aligned ? gesture.Lasso.Count : 0;
            bool valid = count > 0 && gesture.HasLoop();
            var loopColor = gesture.Blocked ? Color.red : PlaygroundPanel.Mint;
            if (count > 0) Tint(lasso, valid ? loopColor : PlaygroundPanel.Amber);
            int previous = lasso.positionCount;
            if (previous != count)
            {
                lasso.positionCount = count;
                for (int i = previous; i < count; i++)
                    lasso.SetPosition(i, board.MatToLocal(gesture.Lasso[i]));
            }

            foreach (var (rover, ring, _, target, drag) in selections)
            {
                Vector2 start = default;
                bool selected = aligned && gesture.Selected.TryGetValue(rover, out start);
                bool candidate = valid && rover.CanMove && gesture.Inside(rover.MatPosition);
                bool focus = gesture.Route?.Goals.ContainsKey(rover) == true;
                ring.enabled = rover.IsTracked && (valid ? candidate : selected || focus);
                if (ring.enabled) Tint(ring, candidate ? loopColor : selected ? rover.color : PlaygroundPanel.Amber);
                // The ghost already shows the leg from the last placed point.
                drag.enabled = ring.enabled && !nextLeg.enabled && (gesture.Dragging || gesture.Turning);
                var movingTo = playback.Destination(rover);
                target.enabled = drag.enabled || (selected && rover.Movement.IsMoving) || movingTo.HasValue;
                if (!target.enabled) continue;

                if (gesture.Turning)
                {
                    StoryTeaching.DrawTurn(turnArc, start, rover.Heading, gesture.Degrees);
                    SetLine(drag, turnArc, PlaygroundPanel.Mint);
                    target.transform.localPosition = board.MatToLocal(turnArc[^1]) + Vector3.up * .004f;
                    target.transform.localScale = Vector3.one * .3f;
                    Tint(target, PlaygroundPanel.Amber);
                    continue;
                }
                var route = gesture.Route?.Points;
                bool routed = drag.enabled && route is { Count: > 1 };
                var dots = drag.enabled ? start + (routed ? route[^1] : gesture.Offset)
                    : movingTo ?? rover.Movement.Target;
                var color = PlaygroundPanel.Amber;
                if (drag.enabled)
                {
                    if (gesture.Blocked || !board.TryGetMatTarget(dots, out _)) color = Color.red;
                    else if (!focus || gesture.HasDrag) color = PlaygroundPanel.Mint;
                    drag.positionCount = routed ? route.Count : 2;
                    if (routed)
                    {
                        for (int i = 0; i < route.Count; i++)
                            drag.SetPosition(i, board.MatToLocal(start + route[i]));
                    }
                    else
                    {
                        drag.SetPosition(0, board.MatToLocal(start));
                        drag.SetPosition(1, board.MatToLocal(dots));
                    }
                    Tint(drag, color);
                }
                Tint(target, color);
                target.transform.localPosition = board.MatToLocal(dots) + Vector3.up * .003f;
                target.transform.localScale = Vector3.one * (drag.enabled ? 1 : 1 + .13f * Mathf.Sin(Time.time * 6));
                if (focus && blocked)
                {
                    if (!blockedTarget)
                    {
                        var (plate, cross) = Badge("Blocked target", new Vector2(76, 76), 62);
                        blockedTarget = plate;
                        plate.color = Color.clear;
                        cross.color = Color.red;
                        cross.text = "×";
                    }
                    var p = target.transform.localPosition;
                    blockedTarget.rectTransform.anchoredPosition = new Vector2(p.x, p.z) / waypointLabels.localScale.x;
                }
            }
        }

        internal void Waypoint(Vector2 target, float heading, Color color, Vector2? from = null)
        {
            ghost.enabled = true;
            ghost.transform.localPosition = board.MatToLocal(target) + Vector3.up * .027f;
            ghost.transform.rotation = board.MatRotation(heading);
            Tint(ghost, color);
            nextLeg.enabled = from.HasValue;
            if (!from.HasValue) return;
            nextLeg.SetPosition(0, board.MatToLocal(from.Value));
            nextLeg.SetPosition(1, board.MatToLocal(target));
            Tint(nextLeg, color);
        }

        (Image, Text) Badge(string name, Vector2 size, int fontSize)
        {
            var plate = new GameObject(name, typeof(Image)).GetComponent<Image>();
            plate.rectTransform.SetParent(waypointLabels, false);
            plate.rectTransform.sizeDelta = size;
            var text = new GameObject("Label", typeof(Text)).GetComponent<Text>();
            text.rectTransform.SetParent(plate.transform, false);
            text.rectTransform.sizeDelta = size;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = fontSize;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.supportRichText = false;
            text.color = new Color32(14, 26, 40, 255);
            return (plate, text);
        }

        Image Number(int index)
        {
            var (dot, text) = Badge($"Point {index}", new Vector2(52, 52), 34);
            dot.sprite = PlaygroundPanel.Disk();
            dot.color = PlaygroundPanel.Mint;
            text.text = index.ToString();
            return dot;
        }

        internal void PerformerNumbers(StoryTrack[] tracks)
        {
            int active = 0;
            if (tracks != null)
                foreach (var track in tracks) active |= 1 << (track.rover - 1);
            while (active != 0 && performerNumbers.Count < selections.Count)
            {
                var marker = Number(performerNumbers.Count + 1);
                marker.color = PlaygroundPanel.Amber;
                performerNumbers.Add(marker);
            }
            for (int i = 0; i < performerNumbers.Count; i++)
            {
                var marker = performerNumbers[i];
                var actor = selections[i].actor;
                marker.gameObject.SetActive((active & (1 << i)) != 0 && actor && actor.IsTracked);
                if (!marker.gameObject.activeSelf) continue;
                var p = board.MatToLocal(actor.MatPosition);
                marker.rectTransform.localPosition = new Vector3(p.x, p.z, -.028f) / waypointLabels.localScale.x;
            }
        }

        void SetLine(LineRenderer line, IReadOnlyList<Vector2> points, Color color)
        {
            line.positionCount = points.Count;
            for (int i = 0; i < points.Count; i++)
                line.SetPosition(i, board.MatToLocal(points[i]));
            Tint(line, color);
        }

        internal void StoryPath(IReadOnlyList<Vector2> points, Color color, bool numbered = false, int index = 0)
        {
            int count = points?.Count ?? 0;
            if (index == 0)
                foreach (var path in storyPaths) path.enabled = false;
            ghost.enabled = nextLeg.enabled = false;
            int markers = numbered ? count - 1 : 0;
            while (labels.Count < markers) labels.Add(Number(labels.Count + 1).rectTransform);
            for (int i = 0; i < labels.Count; i++)
            {
                labels[i].gameObject.SetActive(i < markers);
                if (i >= markers) continue;
                var p = board.MatToLocal(points[i + 1]);
                labels[i].anchoredPosition = new Vector2(p.x, p.z) / waypointLabels.localScale.x;
            }
            if (count < 2) return;
            if (index == storyPaths.Count)
            {
                var line = Line(board.transform, "Story path", .002f, color);
                line.numCapVertices = 2;
                line.transform.localPosition = Vector3.up * .0018f;
                storyPaths.Add(line);
            }
            storyPaths[index].enabled = true;
            SetLine(storyPaths[index], points, color);
        }

        internal void CastMarker(int rover, Vector2? offset)
        {
            int i = rover - 1;
            if (!castMarkers[i])
            {
                castMarkers[i] = Number(rover);
                suggestedSpots[i] = Number(rover);
                castMarkers[i].color = PlaygroundPanel.Amber;
            }
            var actor = selections[i].actor;
            bool tracked = actor && actor.IsTracked;
            castMarkers[i].gameObject.SetActive(tracked);
            suggestedSpots[i].gameObject.SetActive(tracked && offset.HasValue);
            if (!tracked) return;
            var point = board.MatToLocal(actor.MatPosition);
            // This canvas lies flat. Negative local Z lifts the number above the cube.
            castMarkers[i].rectTransform.localPosition = new Vector3(point.x, point.z, -.028f) / waypointLabels.localScale.x;
            if (!offset.HasValue) return;
            var spot = board.MatToLocal(actor.MatPosition + offset.Value);
            suggestedSpots[i].rectTransform.anchoredPosition = new Vector2(spot.x, spot.z) / waypointLabels.localScale.x;
        }

        void RoundedZone(LineRenderer line, Rect zone)
        {
            const int radius = StoryZone.Radius;
            line.positionCount = 20;
            for (int corner = 0; corner < 4; corner++)
            {
                var center = new Vector2(corner < 2 ? zone.xMax - radius : zone.xMin + radius,
                    corner is 0 or 3 ? zone.yMin + radius : zone.yMax - radius);
                for (int j = 0; j <= 4; j++)
                {
                    float a = (corner - 1 + j / 4f) * Mathf.PI / 2;
                    var point = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
                    line.SetPosition(corner * 5 + j, board.MatToLocal(point));
                }
            }
        }

        internal void StoryZones(IReadOnlyList<Rect> zones, string[] names = null, int goal = -1,
            StoryDirection.Performer[] performers = null)
        {
            int count = zones?.Count ?? 0;
            for (int i = 0; i < landmarks.Length; i++)
            {
                if (landmarks[i]) landmarks[i].gameObject.SetActive(false);
                if (castMarkers[i]) castMarkers[i].gameObject.SetActive(false);
                if (suggestedSpots[i]) suggestedSpots[i].gameObject.SetActive(false);
            }
            while (storyZones.Count < count)
            {
                var line = Line(storyZoneRoot, "Story zone", .0015f, ZoneColor);
                line.loop = true;
                storyZones.Add(line);
            }
            for (int i = 0; i < storyZones.Count; i++)
            {
                var line = storyZones[i];
                if (i >= count || zones[i].width <= 0 || zones[i].height <= 0)
                {
                    line.enabled = false;
                    continue;
                }
                var zone = zones[i];
                line.enabled = true;
                bool highlight = goal == i || (performers != null && System.Array.Exists(performers, p => p.goal == i));
                var color = highlight ? PlaygroundPanel.Amber : ZoneColor;
                Tint(line, color);
                line.widthMultiplier = highlight ? .0035f : names != null ? .0008f : .0015f;
                if (names != null)
                {
                    RoundedZone(line, zone);
                    if (!highlight) continue;
                    if (!landmarks[i])
                    {
                        (landmarks[i], landmarkNames[i]) = Badge("Landmark", new Vector2(246, 48), 31);
                        landmarks[i].color = PlaygroundPanel.Amber;
                    }
                    landmarks[i].gameObject.SetActive(true);
                    landmarkNames[i].text = names[i];
                    // Keep the label off the route and out from under the parked cubes.
                    float y = zone.center.y < board.Rect.center.y ? board.Rect.yMin - 18 : zone.yMax + 16;
                    var pos = board.MatToLocal(new Vector2(zone.center.x, y));
                    landmarks[i].rectTransform.anchoredPosition = new Vector2(pos.x, pos.z) / waypointLabels.localScale.x;
                    continue;
                }
                line.positionCount = 4;
                line.SetPosition(0, board.MatToLocal(new Vector2(zone.xMin, zone.yMin)));
                line.SetPosition(1, board.MatToLocal(new Vector2(zone.xMax, zone.yMin)));
                line.SetPosition(2, board.MatToLocal(new Vector2(zone.xMax, zone.yMax)));
                line.SetPosition(3, board.MatToLocal(new Vector2(zone.xMin, zone.yMax)));
            }
        }
    }
}
