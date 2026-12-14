using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace toio.Playground
{
    // A single panel with the same hit targets in desktop and world space.
    internal sealed class PlaygroundPanel
    {
        const int Width = 368, Height = 740, Padding = 24;
        const float MetersPerPixel = .00058f;
        const string LayoutKey = "toio.playground.menu";

        [Serializable]
        sealed class Layout
        {
            public bool left;
            public float height, depth;
            public float tilt = 45, scale = 1;
        }

        public static readonly Color Mint = new Color32(125, 242, 201, 255);
        public static readonly Color Amber = new Color32(255, 194, 103, 255);
        static readonly Color Ink = new Color32(14, 26, 40, 255);
        static readonly Color Slate = new Color32(42, 59, 78, 255);
        static readonly Color Subtle = new Color32(167, 191, 210, 255);

        readonly RectTransform panel;
        readonly Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        readonly List<(Image image, Color color, Action click)> buttons = new();
        readonly bool headset = ToioMRSetup.OnHeadset;
        readonly Text status;
        readonly Text detail;
        Layout layout = new();
        bool placed, leftReady, rightReady;
        Vector2? aim;
        public Vector3 TouchNormal { get; private set; }
        float aspect;
        int y;

        public PlaygroundPanel(Transform parent)
        {
            var canvas = new GameObject("Playground controls", typeof(Canvas)).GetComponent<Canvas>();
            canvas.transform.SetParent(parent, false);
            canvas.renderMode = headset ? RenderMode.WorldSpace : RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            if (headset)
            {
                if (PlayerPrefs.HasKey(LayoutKey))
                    JsonUtility.FromJsonOverwrite(PlayerPrefs.GetString(LayoutKey), layout);
                var rt = (RectTransform)canvas.transform;
                rt.sizeDelta = new Vector2(Width, Height);
                rt.localScale = Vector3.one * MetersPerPixel;
            }
            else
            {
                var scaler = canvas.gameObject.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1440, 860);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 1;
            }

            panel = Element("Panel", (RectTransform)canvas.transform, 0, 0, Width, Height);
            panel.anchorMin = panel.anchorMax = new Vector2(headset ? .5f : 1, .5f);
            panel.pivot = new Vector2(headset ? .5f : 1, .5f);
            panel.anchoredPosition = new Vector2(headset ? 0 : -28, 0);
            panel.gameObject.AddComponent<Image>().color = Ink;
            Element("Accent", panel, 0, 0, Width, 5).gameObject.AddComponent<Image>().color = Mint;
            Label("toio   /   PLAYGROUND", panel, Padding, 17, 320, 42, 23, Color.white, true);
            status = Label("", panel, Padding, 55, 320, 52, 17, Mint);
            detail = Label("", panel, Padding, 656, 320, 70, 17, Subtle);
        }

        static RectTransform Element(string name, RectTransform parent, float x, float top, float w, float h)
        {
            var rt = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x, -top);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        Text Label(string value, RectTransform parent, int x, int top, float w, int h,
                   int size, Color color, bool bold = false, bool center = false)
        {
            var text = Element("Label", parent, x, top, w, h).gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            text.alignment = center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            text.color = color;
            text.text = value;
            text.raycastTarget = false;
            return text;
        }

        public void SetText(string connection, string hint)
        {
            status.text = connection;
            detail.text = hint;
        }

        public void Reset()
        {
            // Leave the accent and the three permanent labels in place.
            for (int i = panel.childCount - 1; i >= 4; i--)
                UnityEngine.Object.Destroy(panel.GetChild(i).gameObject);
            y = 106;
            buttons.Clear();
        }

        public void Section(string title)
        {
            Label(title, panel, Padding, y + 3, Width - 2 * Padding, 27, 14, Subtle, true);
            y += 34;
        }

        public void Note(string text)
        {
            Label(text, panel, Padding, y, Width - 2 * Padding, 62, 17, Color.white);
            y += 70;
        }

        public void Row(params (string label, Action action, Color accent)[] items)
        {
            int height = headset ? 55 : 49;
            float w = (Width - Padding * 2f - 8 * (items.Length - 1)) / items.Length;
            float x = Padding;
            foreach (var (label, action, accent) in items)
            {
                var rect = Element(label, panel, x, y, w, height);
                bool active = accent.a > 0;
                var background = rect.gameObject.AddComponent<Image>();
                background.color = active ? accent : Slate;
                Label(label, rect, 0, 0, w, height, 18, active ? Ink : Color.white, true, true);
                buttons.Add((background, background.color, action));
                x += w + 8;
            }
            y += height + 8;
        }

        public void AdjustMenu(Action done)
        {
            Section("01     POSITION ON THE MAT");
            Row(("Left side", () => layout.left = true, default),
                ("Right side", () => layout.left = false, default));
            Row(("Closer", () => layout.depth = Mathf.Max(-.16f, layout.depth - .04f), default),
                ("Farther", () => layout.depth = Mathf.Min(.16f, layout.depth + .04f), default));
            Row(("Lower", () => layout.height = Mathf.Max(0, layout.height - .03f), default),
                ("Higher", () => layout.height = Mathf.Min(.18f, layout.height + .03f), default));
            Section("02     ANGLE AND SIZE");
            Row(("More upright", () => layout.tilt = Mathf.Max(15, layout.tilt - 10), default),
                ("Flatter", () => layout.tilt = Mathf.Min(75, layout.tilt + 10), default));
            Row(("Smaller", () => layout.scale = Mathf.Max(.8f, layout.scale - .1f), default),
                ("Larger", () => layout.scale = Mathf.Min(1.3f, layout.scale + .1f), default));
            Section("03     KEEP THIS LAYOUT");
            Row(("Reset", () => layout = new Layout(), default), ("Done", () =>
            {
                PlayerPrefs.SetString(LayoutKey, JsonUtility.ToJson(layout));
                PlayerPrefs.Save();
                done();
            }, Mint));
        }

        public void Place(ToioMRSetup setup, MatPlacement placement)
        {
            if (!setup.ViewCamera) return;
            if (!headset)
            {
                var camera = setup.ViewCamera;
                if (aspect == camera.aspect) return;
                aspect = camera.aspect;
                const float panelWidth = (Width + 28f) / 860f;
                var size = setup.board.SizeMeters;
                camera.orthographicSize = Mathf.Max(size.y * .60f, size.x * .56f / Mathf.Max(.4f, aspect - panelWidth));
                camera.transform.position = setup.board.transform.position - camera.transform.forward
                    + camera.transform.right * (camera.orthographicSize * panelWidth);
                return;
            }
            var root = panel.parent;
            if (placement != null || setup.IsAligned)
            {
                // Stay still while hands are busy, then use the same mat-relative pose through Apply, Save and Load.
                if (placement?.Dragging == true) return;
                var board = setup.board;
                var mat = placement?.Preview ?? new Pose(board.transform.position, board.transform.rotation);
                float scale = MetersPerPixel * layout.scale;
                root.localScale = Vector3.one * scale;
                float side = board.SizeMeters.x * .5f + Width * scale * .5f + .065f;
                float bottom = .02f + layout.height;
                float center = bottom + Height * scale * .5f * Mathf.Cos(layout.tilt * Mathf.Deg2Rad);
                var offset = new Vector3(layout.left ? -side : side, center, layout.depth);
                root.SetPositionAndRotation(mat.position + mat.rotation * offset,
                    mat.rotation * Quaternion.Euler(layout.tilt, 0, 0));
                placed = false;
            }
            else if (!placed)
            {
                var eye = setup.ViewCamera.transform;
                var forward = Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
                if (forward.sqrMagnitude < .5f || eye.position.sqrMagnitude < .0001f) return;
                root.localScale = Vector3.one * MetersPerPixel;
                root.SetPositionAndRotation(eye.position + forward * .58f - Vector3.up * .075f,
                    Quaternion.LookRotation(forward, Vector3.up));
                placed = true;
            }
        }

        bool Touch(ToioMRSetup.HandContact? hand, ref bool ready, out Vector2 local, out bool tap)
        {
            local = default;
            tap = false;
            if (!hand.HasValue)
            {
                ready = false;
                return false;
            }
            var tip = hand.Value.tip;
            float front = Vector3.Dot(panel.position - tip, panel.forward);
            local = panel.InverseTransformPoint(tip);
            if (!panel.rect.Contains(local) || front < -.04f || front > .055f)
            {
                ready = false;
                return false;
            }
            // Arm on the way in, then require a finger lift before another tap, even across page changes.
            if (front > .02f && !hand.Value.pinching) ready = true;
            tap = ready && (front <= .006f || hand.Value.down);
            if (tap) ready = false;
            return true;
        }

        public bool Point(ToioMRSetup setup, bool click, out Vector3 hit)
        {
            hit = default;
            TouchNormal = default;
            Vector2 local;
            if (headset)
            {
                bool left = Touch(setup.LeftHand, ref leftReady, out var leftPoint, out bool leftTap);
                bool right = Touch(setup.RightHand, ref rightReady, out var rightPoint, out bool rightTap);
                if (left || right)
                {
                    local = left && !rightTap ? leftPoint : rightPoint;
                    TouchNormal = -panel.forward;
                    click = leftTap || rightTap;
                    aim = null;
                }
                else
                {
                    var plane = new Plane(panel.forward, panel.position);
                    if (!setup.HasPointer || !plane.Raycast(setup.Pointer, out float distance))
                    {
                        aim = null;
                        foreach (var (image, color, _) in buttons) image.color = color;
                        return false;
                    }
                    local = panel.InverseTransformPoint(setup.Pointer.GetPoint(distance));
                    // Smooth small aim changes, including the motion of closing a pinch.
                    if (aim is Vector2 previous && Vector2.Distance(local, previous) < 75)
                        local = Vector2.Lerp(previous, local, 1 - Mathf.Exp(-28 * Time.unscaledDeltaTime));
                    aim = local;
                }
                hit = panel.TransformPoint(local);
            }
            else
            {
                if (Mouse.current == null) return false;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(panel,
                    Mouse.current.position.ReadValue(), null, out local);
            }
            bool inside = panel.rect.Contains(local);
            Action invoke = null;
            foreach (var (image, color, action) in buttons)
            {
                var rect = image.rectTransform;
                var bounds = rect.rect;
                if (headset)
                {
                    bounds.min -= Vector2.one * 3;
                    bounds.max += Vector2.one * 3;
                }
                bool over = inside && bounds.Contains(rect.InverseTransformPoint(panel.TransformPoint(local)));
                image.color = over ? Color.Lerp(color, Color.white, .35f) : color;
                if (over && click) invoke = action;
            }
            invoke?.Invoke();
            return inside;
        }
    }
}
