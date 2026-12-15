using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace toio.Playground
{
    // Shared page controls with a movable head-relative panel on Quest.
    internal sealed class PlaygroundPanel
    {
        const int Width = 368, Height = 740, Padding = 24;
        const float MetersPerPixel = .00058f;
        const string OffsetX = "toio.playground.headPanel.x", OffsetY = "toio.playground.headPanel.y";
        const string GripHint = "Point and pinch to move";

        public static readonly Color Mint = new Color32(125, 242, 201, 255);
        public static readonly Color Amber = new Color32(255, 194, 103, 255);
        static readonly Color Ink = new Color32(14, 26, 40, 255);
        static readonly Color Slate = new Color32(42, 59, 78, 255);
        static readonly Color Subtle = new Color32(167, 191, 210, 255);

        readonly RectTransform panel, content;
        readonly Image grip, close, settings, tapFlash;
        readonly Text gripLabel, notice;
        readonly Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        readonly List<(Image image, Color color, Action click)> buttons = new();
        readonly bool headset = ToioMRSetup.OnHeadset;
        readonly Text status;
        readonly Text detail;
        bool leftReady, rightReady, pointerLeft, dragging;
        Vector2 grabPoint;
        Vector2? aim;
        public bool Visible => panel.gameObject.activeSelf;
        public bool Engaged { get; private set; }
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
            panel.anchoredPosition = headset
                ? ClampOffset(new Vector2(PlayerPrefs.GetFloat(OffsetX, 420), PlayerPrefs.GetFloat(OffsetY, 30)))
                : new Vector2(-28, 0);
            panel.gameObject.AddComponent<Image>().color = Ink;
            Element("Accent", panel, 0, 0, Width, 5).gameObject.AddComponent<Image>().color = Mint;
            Label("toio   /   PLAYGROUND", panel, Padding, 17, headset ? 222 : 320, 42, headset ? 19 : 23, Color.white, true);
            status = Label("", panel, Padding, 55, 320, 52, 17, Mint);
            detail = Label("", panel, Padding, headset ? 588 : 656, 320, 70, 17, Subtle);
            content = Element("Page", panel, 0, 0, Width, Height);
            if (!headset) return;

            close = Element("Close", panel, 252, 11, 104, 48).gameObject.AddComponent<Image>();
            close.color = Slate;
            Label("Close", close.rectTransform, 0, 0, 104, 48, 19, Color.white, true, true);

            grip = Element("Move panel", panel, 12, 664, Width - 24, 64).gameObject.AddComponent<Image>();
            grip.color = Slate;
            Element("Handle", grip.rectTransform, 118, 10, 108, 6).gameObject.AddComponent<Image>().color = Mint;
            gripLabel = Label(GripHint, grip.rectTransform, 0, 19, Width - 24, 40, 18, Color.white, true, true);
            tapFlash = Element("Tap", panel, 0, 0, 0, 0).gameObject.AddComponent<Image>();

            // A sibling of the panel always stays in the upper right, wherever the grip was released.
            var reopen = Element("Settings", (RectTransform)canvas.transform, 0, 0, 168, 68);
            reopen.anchorMin = reopen.anchorMax = reopen.pivot = Vector2.one * .5f;
            reopen.anchoredPosition = new Vector2(420, 320);
            settings = reopen.gameObject.AddComponent<Image>();
            settings.color = Slate;
            Label("Settings", reopen, 0, 0, 168, 68, 22, Mint, true, true);
            var message = Element("Feedback", reopen, -132, 78, 300, 60);
            message.gameObject.AddComponent<Image>().color = Ink;
            notice = Label("", message, 8, 0, 284, 60, 17, Subtle, center: true);
            message.gameObject.SetActive(false);
            settings.gameObject.SetActive(false);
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

        public void SetText(string connection, string hint, string feedback)
        {
            status.text = connection;
            detail.text = hint;
            if (!headset) return;
            notice.text = feedback;
            notice.transform.parent.gameObject.SetActive(!string.IsNullOrEmpty(feedback));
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

        // In canvas pixels at a fixed viewing distance. Keep even the outer edge and grip within reach.
        static Vector2 ClampOffset(Vector2 offset) =>
            new Vector2(Mathf.Clamp(offset.x, -490, 490), Mathf.Clamp(offset.y, -200, 200));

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
            panel.parent.SetPositionAndRotation(eye.position + eye.forward * .56f, eye.rotation);
            if (!canClose && !Visible) ShowPanel(true);
            close.gameObject.SetActive(canClose);
        }

        void ShowPanel(bool open)
        {
            var normal = TouchNormal;
            CancelInteraction();
            TouchNormal = normal; // The cursor still needs the tap normal for this frame.
            panel.gameObject.SetActive(open);
            settings.gameObject.SetActive(!open);
        }

        public void CancelInteraction()
        {
            TouchNormal = default;
            aim = null;
            leftReady = rightReady = dragging = false;
            foreach (var (image, color, _) in buttons) image.color = color;
            if (!headset) return;
            close.color = settings.color = grip.color = Slate;
            gripLabel.text = GripHint;
            tapFlash.rectTransform.sizeDelta = Vector2.zero;
        }

        static bool Touch(RectTransform surface, ToioMRSetup.HandContact? hand, ref bool ready, out Vector2 local, out bool tap)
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
            if (!surface.rect.Contains(local) || front < -.04f || front > .055f)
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

        bool Aim(ToioMRSetup setup, out Vector2 point)
        {
            point = default;
            var root = panel.parent;
            var plane = new Plane(root.forward, root.position);
            if (!setup.HasPointer || Vector3.Dot(setup.Pointer.direction, root.forward) <= 0 ||
                !plane.Raycast(setup.Pointer, out float distance)) return false;

            // Smooth in the fixed view plane so moving the panel doesn't feed back into the ray.
            point = root.InverseTransformPoint(setup.Pointer.GetPoint(distance));
            if (aim is Vector2 previous && pointerLeft == setup.PointerLeft && Vector2.Distance(point, previous) < 75)
                point = Vector2.Lerp(previous, point, 1 - Mathf.Exp(-28 * Time.unscaledDeltaTime));
            pointerLeft = setup.PointerLeft;
            aim = point;
            return true;
        }

        bool Drag(ToioMRSetup setup, out Vector3 hit)
        {
            // A close pinch follows its fingertip, even if the aiming ray disappears.
            var hand = pointerLeft ? setup.LeftHand : setup.RightHand;
            if (!aim.HasValue && hand is { pinching: true } contact)
            {
                TouchNormal = -panel.forward;
                Vector2 point = panel.parent.InverseTransformPoint(contact.tip);
                panel.anchoredPosition = ClampOffset(point - grabPoint);
            }
            else if (aim.HasValue && setup.HasPointer && setup.Held && setup.PointerLeft == pointerLeft)
            {
                if (Aim(setup, out var point)) panel.anchoredPosition = ClampOffset(point - grabPoint);
            }
            else
            {
                // Keep the last good position even when tracking drops or the active hand changes.
                PlayerPrefs.SetFloat(OffsetX, panel.anchoredPosition.x);
                PlayerPrefs.SetFloat(OffsetY, panel.anchoredPosition.y);
                PlayerPrefs.Save();
                CancelInteraction();
            }
            hit = panel.TransformPoint(grabPoint);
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

        public bool Point(ToioMRSetup setup, out Vector3 hit)
        {
            hit = default;
            TouchNormal = default;
            Engaged = dragging;
            bool click = setup.Pressed;
            Vector2 local;
            if (headset)
            {
                if (dragging) return Drag(setup, out hit);
                var surface = Visible ? panel : settings.rectTransform;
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
                else if (Aim(setup, out var point))
                    local = point - surface.anchoredPosition;
                else
                {
                    CancelInteraction();
                    return false;
                }
                hit = surface.TransformPoint(local);
                bool onSurface = surface.rect.Contains(local);
                Engaged = onSurface && (click || pinch);
                if (surface != panel)
                {
                    settings.color = onSurface ? Color.Lerp(Slate, Color.white, .25f) : Slate;
                    if (onSurface && click) ShowPanel(true);
                    return onSurface;
                }
                if (close.gameObject.activeSelf && Highlight(close, Slate, onSurface, hit) && click)
                {
                    ShowPanel(false);
                    return true;
                }
                if (Highlight(grip, Slate, onSurface, hit) && pinch)
                {
                    grabPoint = local;
                    dragging = true;
                    grip.color = Color.Lerp(Slate, Mint, .32f);
                    gripLabel.text = "Release to keep here";
                }
            }
            else
            {
                if (Mouse.current == null) return false;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(panel,
                    Mouse.current.position.ReadValue(), null, out local);
            }
            bool inside = panel.rect.Contains(local);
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
