using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace toio.Playground
{
    // Both pages share one floor-space window. Only the closed shortcut follows the eye.
    internal sealed class PlaygroundPanel
    {
        const int Width = 368, QuestHeight = 666, Padding = 24;
        const float MetersPerPixel = .00058f;
        static readonly Rect GripZone = new(-92, -QuestHeight * .5f - 52, 184, 56);
        static Sprite disk;

        public static readonly Color Mint = new Color32(125, 242, 201, 255);
        public static readonly Color Amber = new Color32(255, 194, 103, 255);
        static readonly Color Ink = new Color32(14, 26, 40, 255);
        static readonly Color Slate = new Color32(42, 59, 78, 255);
        static readonly Color Subtle = new Color32(167, 191, 210, 255);
        static readonly Color RestingGrip = new Color32(227, 235, 245, 175);
        static readonly Color RestingIcon = new Color32(14, 26, 40, 180);

        readonly RectTransform panel, content, shortcut;
        readonly Image grip, close, settings, tapFlash;
        readonly Text notice;
        readonly Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        readonly List<(Image image, Color color, Action click)> buttons = new();
        readonly bool headset = ToioMRSetup.OnHeadset;
        readonly Text status;
        readonly Text detail;
        bool leftReady, rightReady, pointerLeft, dragging, placed;
        Vector3 grabPoint;
        float grabDistance;
        Vector2? aim;
        public bool Visible => panel.gameObject.activeSelf;
        public bool Engaged { get; private set; }
        public Vector3 TouchNormal { get; private set; }
        float aspect;
        int y;

        public PlaygroundPanel(Transform parent)
        {
            int height = headset ? QuestHeight : 740;
            var canvas = new GameObject("Playground controls", typeof(Canvas)).GetComponent<Canvas>();
            canvas.transform.SetParent(parent, false);
            canvas.renderMode = headset ? RenderMode.WorldSpace : RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            if (headset)
            {
                var rt = (RectTransform)canvas.transform;
                rt.sizeDelta = new Vector2(Width, height);
                rt.localScale = Vector3.one * MetersPerPixel;
                canvas.gameObject.SetActive(false);
            }
            else
            {
                var scaler = canvas.gameObject.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1440, 860);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 1;
            }

            panel = Element("Panel", (RectTransform)canvas.transform, 0, 0, Width, height);
            panel.anchorMin = panel.anchorMax = new Vector2(headset ? .5f : 1, .5f);
            panel.pivot = new Vector2(headset ? .5f : 1, .5f);
            panel.anchoredPosition = headset ? Vector2.zero : new Vector2(-28, 0);
            panel.gameObject.AddComponent<Image>().color = Ink;
            Element("Accent", panel, 0, 0, Width, 5).gameObject.AddComponent<Image>().color = Mint;
            Label("toio   /   PLAYGROUND", panel, Padding, 17, headset ? 222 : 320, 42, headset ? 19 : 23, Color.white, true);
            status = Label("", panel, Padding, 55, 320, 52, 17, Mint);
            detail = Label("", panel, Padding, headset ? 588 : 656, 320, 70, 17, Subtle);
            content = Element("Page", panel, 0, 0, Width, height);
            if (!headset) return;

            close = Element("Close", panel, 252, 11, 104, 48).gameObject.AddComponent<Image>();
            close.color = Slate;
            Label("Close", close.rectTransform, 0, 0, 104, 48, 19, Color.white, true, true);

            grip = Element("Window grip", panel, 0, 0, 124, 9).gameObject.AddComponent<Image>();
            grip.rectTransform.anchorMin = grip.rectTransform.anchorMax = grip.rectTransform.pivot = Vector2.one * .5f;
            grip.rectTransform.anchoredPosition = GripZone.center;
            grip.sprite = Disk();
            grip.type = Image.Type.Sliced;
            grip.pixelsPerUnitMultiplier = 64f / 9;
            grip.color = RestingGrip;
            tapFlash = Element("Tap", panel, 0, 0, 0, 0).gameObject.AddComponent<Image>();

            var icon = new GameObject("Settings", typeof(Canvas)).GetComponent<Canvas>();
            icon.renderMode = RenderMode.WorldSpace;
            icon.sortingOrder = canvas.sortingOrder;
            shortcut = (RectTransform)icon.transform;
            shortcut.SetParent(parent, false);
            shortcut.sizeDelta = new Vector2(84, 84);
            shortcut.localScale = Vector3.one * MetersPerPixel;
            settings = Element("Sliders", shortcut, 14, 14, 56, 56).gameObject.AddComponent<Image>();
            settings.sprite = Disk();
            settings.color = RestingIcon;
            for (int i = 0; i < 3; i++)
            {
                int y = 18 + i * 10;
                Element("Track", settings.rectTransform, 14, y - 1, 28, 2).gameObject.AddComponent<Image>().color = Color.white;
                var knob = Element("Knob", settings.rectTransform, i == 1 ? 31 : 18, y - 4, 8, 8).gameObject.AddComponent<Image>();
                knob.sprite = Disk();
                knob.color = Mint;
            }
            shortcut.gameObject.SetActive(false);

            var message = Element("Feedback", (RectTransform)canvas.transform, 0, 0, 300, 60);
            message.pivot = Vector2.one * .5f;
            message.gameObject.AddComponent<Image>().color = RestingIcon;
            notice = Label("", message, 8, 0, 284, 60, 17, Subtle, center: true);
            message.gameObject.SetActive(false);
        }

        // One small mask for the icon, slider knobs and rounded ends of the grip.
        static Sprite Disk()
        {
            if (disk) return disk;
            var mask = new Texture2D(64, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                float radius = new Vector2(x - 31.5f, y - 31.5f).magnitude;
                mask.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(32 - radius)));
            }
            mask.Apply(false, true);
            disk = Sprite.Create(mask, new Rect(0, 0, 64, 64), Vector2.one * .5f, 100, 0,
                SpriteMeshType.FullRect, Vector4.one * 31);
            return disk;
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

        public void SetText(string connection, string hint, string feedback, ToioBoard board)
        {
            status.text = connection;
            detail.text = hint;
            if (!headset) return;
            var message = notice.transform.parent;
            bool show = !Visible && !string.IsNullOrEmpty(feedback);
            message.gameObject.SetActive(show);
            if (!show) return;
            message.SetPositionAndRotation(board.transform.TransformPoint(0, .045f, board.SizeMeters.y * .5f + .04f),
                board.transform.rotation * Quaternion.Euler(35, 0, 0));
            notice.text = feedback;
        }

        public void Reset()
        {
            for (int i = content.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(content.GetChild(i).gameObject);
            y = 106;
            buttons.Clear();
        }

        public void Section(string title)
        {
            Label(title, content, Padding, y + 3, Width - 2 * Padding, 27, 14, Subtle, true);
            y += 34;
        }

        public void Note(string text)
        {
            Label(text, content, Padding, y, Width - 2 * Padding, 62, 17, Color.white);
            y += 70;
        }

        public void Row(params (string label, Action action, Color accent)[] items)
        {
            int height = headset ? 55 : 49;
            float w = (Width - Padding * 2f - 8 * (items.Length - 1)) / items.Length;
            float x = Padding;
            foreach (var (label, action, accent) in items)
            {
                var rect = Element(label, content, x, y, w, height);
                bool active = accent.a > 0;
                var background = rect.gameObject.AddComponent<Image>();
                background.color = active ? accent : Slate;
                Label(label, rect, 0, 0, w, height, 18, active ? Ink : Color.white, true, true);
                buttons.Add((background, background.color, action));
                x += w + 8;
            }
            y += height + 8;
        }

        void PlaceNear(Transform eye)
        {
            var yaw = MatPlacement.LevelRotation(eye);
            var offset = yaw * new Vector3(.375f, -.07f, .60f);
            panel.parent.SetPositionAndRotation(eye.position + offset,
                Quaternion.LookRotation(Vector3.ProjectOnPlane(offset, Vector3.up)));
        }

        public void Place(ToioMRSetup setup, bool canClose)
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
            var eye = setup.ViewCamera.transform;
            if (!placed)
            {
                // Wait for the floor-level rig's first valid eye height before fixing the window in the room.
                if (eye.position.y < .1f) return;
                PlaceNear(eye);
                placed = true;
                panel.parent.gameObject.SetActive(true);
            }
            if (!Visible)
            {
                if (canClose) shortcut.SetPositionAndRotation(eye.TransformPoint(.245f, .18f, .56f), eye.rotation);
                else ShowPanel(true, eye);
            }
            close.gameObject.SetActive(canClose);
        }

        void ShowPanel(bool open, Transform eye)
        {
            var normal = TouchNormal;
            CancelInteraction();
            TouchNormal = normal; // The cursor still needs the tap normal for this frame.
            if (open)
            {
                // Keep a nearby placement. Calling the menu from across the room brings it back into view.
                var offset = panel.position - eye.position;
                if (offset.magnitude > 1.25f || Vector3.Dot(eye.forward, offset.normalized) < .7f ||
                    Vector3.Dot(panel.forward, offset.normalized) < .5f)
                    PlaceNear(eye);
                notice.transform.parent.gameObject.SetActive(false);
            }
            else shortcut.SetPositionAndRotation(eye.TransformPoint(.245f, .18f, .56f), eye.rotation);
            panel.gameObject.SetActive(open);
            shortcut.gameObject.SetActive(!open);
        }

        public void CancelInteraction()
        {
            TouchNormal = default;
            aim = null;
            leftReady = rightReady = dragging = false;
            foreach (var (image, color, _) in buttons) image.color = color;
            if (!headset) return;
            close.color = Slate;
            settings.color = RestingIcon;
            grip.color = RestingGrip;
            grip.rectTransform.localScale = Vector3.one;
            tapFlash.rectTransform.sizeDelta = Vector2.zero;
        }

        bool Contains(RectTransform surface, Vector2 local) =>
            surface.rect.Contains(local) || (surface == panel && GripZone.Contains(local));

        bool Touch(RectTransform surface, ToioMRSetup.HandContact? hand, ref bool ready, out Vector2 local, out bool tap)
        {
            local = default;
            tap = false;
            if (!hand.HasValue)
            {
                ready = false;
                return false;
            }
            var tip = hand.Value.tip;
            float front = Vector3.Dot(surface.position - tip, surface.forward);
            local = surface.InverseTransformPoint(tip);
            if (!Contains(surface, local) || front < -.04f || front > .055f)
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

        bool Aim(ToioMRSetup setup, RectTransform surface, out Vector2 point)
        {
            point = default;
            var plane = new Plane(surface.forward, surface.position);
            if (!setup.HasPointer || !plane.Raycast(setup.Pointer, out float distance)) return false;

            point = surface.InverseTransformPoint(setup.Pointer.GetPoint(distance));
            // From behind the window only its grip works. Pulling it turns the window back toward you.
            if (Vector3.Dot(setup.Pointer.direction, surface.forward) < 0 &&
                (surface != panel || !GripZone.Contains(point))) return false;
            if (aim is Vector2 previous && pointerLeft == setup.PointerLeft && Vector2.Distance(point, previous) < 75)
                point = Vector2.Lerp(previous, point, 1 - Mathf.Exp(-28 * Time.unscaledDeltaTime));
            pointerLeft = setup.PointerLeft;
            aim = point;
            return true;
        }

        bool Drag(ToioMRSetup setup, out Vector3 hit)
        {
            // Keep the original contact point attached to the same finger or ray in three dimensions.
            var hand = pointerLeft ? setup.LeftHand : setup.RightHand;
            Vector3 target;
            if (grabDistance == 0 && hand is { pinching: true } contact)
            {
                TouchNormal = -panel.forward;
                target = contact.tip;
            }
            else if (grabDistance > 0 && setup.HasPointer && setup.Held && setup.PointerLeft == pointerLeft)
                target = setup.Pointer.GetPoint(grabDistance);
            else
            {
                hit = panel.TransformPoint((Vector2)grabPoint);
                CancelInteraction();
                return true;
            }

            var root = panel.parent;
            var local = grabPoint * MetersPerPixel;
            var direction = Vector3.ProjectOnPlane(target - root.rotation * local - setup.ViewCamera.transform.position, Vector3.up);
            var yaw = direction.sqrMagnitude > .04f ? Quaternion.LookRotation(direction) : root.rotation;
            var center = target - yaw * local;
            center.y = Mathf.Max(.24f, center.y);
            float blend = 1 - Mathf.Exp(-30 * Time.unscaledDeltaTime);
            root.SetPositionAndRotation(Vector3.Lerp(root.position, center, blend), Quaternion.Slerp(root.rotation, yaw, blend));
            hit = panel.TransformPoint((Vector2)grabPoint);
            return true;
        }

        bool Highlight(Image image, Color color, bool inside, Vector3 hit)
        {
            var rect = image.rectTransform;
            var bounds = rect.rect;
            if (headset)
            {
                bounds.min -= Vector2.one * 3;
                bounds.max += Vector2.one * 3;
            }
            bool over = inside && bounds.Contains(rect.InverseTransformPoint(hit));
            image.color = over ? Color.Lerp(color, Color.white, .35f) : color;
            return over;
        }

        public bool Point(ToioMRSetup setup, bool allowAim, out Vector3 hit)
        {
            hit = default;
            TouchNormal = default;
            Engaged = dragging;
            bool click = setup.Pressed;
            Vector2 local;
            if (headset)
            {
                if (!placed) return false;
                if (dragging) return Drag(setup, out hit);
                var surface = Visible ? panel : shortcut;
                bool pinch = click;
                bool left = Touch(surface, setup.LeftHand, ref leftReady, out var leftPoint, out bool leftTap);
                bool right = Touch(surface, setup.RightHand, ref rightReady, out var rightPoint, out bool rightTap);
                if (left || right)
                {
                    pointerLeft = left && !rightTap && !(right && setup.RightHand?.down == true);
                    local = pointerLeft ? leftPoint : rightPoint;
                    TouchNormal = -surface.forward;
                    click = pointerLeft ? leftTap : rightTap;
                    pinch = (pointerLeft ? setup.LeftHand : setup.RightHand)?.down == true;
                    aim = null;
                }
                else if (!allowAim || !Aim(setup, surface, out local))
                {
                    CancelInteraction();
                    return false;
                }
                hit = surface.TransformPoint(local);
                bool onSurface = Contains(surface, local);
                Engaged = onSurface && (click || pinch);
                if (surface == shortcut)
                {
                    settings.color = onSurface ? Slate : RestingIcon;
                    if (onSurface && click) ShowPanel(true, setup.ViewCamera.transform);
                    return onSurface;
                }
                if (close.gameObject.activeSelf && Highlight(close, Slate, onSurface, hit) && click)
                {
                    ShowPanel(false, setup.ViewCamera.transform);
                    return true;
                }
                bool overGrip = GripZone.Contains(local);
                grip.color = overGrip ? Color.white : RestingGrip;
                grip.rectTransform.localScale = Vector3.one * (overGrip ? 1.12f : 1);
                if (overGrip && pinch)
                {
                    // Preserve fingertip depth in the window's frame as it turns.
                    grabPoint = aim.HasValue ? (Vector3)local :
                        panel.InverseTransformPoint((pointerLeft ? setup.LeftHand : setup.RightHand).Value.tip);
                    grabDistance = aim.HasValue ? Vector3.Distance(setup.Pointer.origin, hit) : 0;
                    dragging = true;
                    grip.color = Mint;
                }
            }
            else
            {
                if (Mouse.current == null) return false;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(panel,
                    Mouse.current.position.ReadValue(), null, out local);
            }
            bool inside = headset ? Contains(panel, local) : panel.rect.Contains(local);
            var buttonPoint = headset ? hit : panel.TransformPoint(local);
            Action invoke = null;
            foreach (var (image, color, action) in buttons)
            {
                if (!Highlight(image, color, inside, buttonPoint) || !click) continue;
                invoke = action;
                if (headset)
                {
                    // The flash survives callbacks that immediately rebuild the row.
                    tapFlash.rectTransform.anchoredPosition = image.rectTransform.anchoredPosition;
                    tapFlash.rectTransform.sizeDelta = image.rectTransform.sizeDelta;
                    tapFlash.canvasRenderer.SetAlpha(.32f);
                    tapFlash.CrossFadeAlpha(0, .16f, true);
                }
            }
            invoke?.Invoke();
            return inside;
        }
    }
}
