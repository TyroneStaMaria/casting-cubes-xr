using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace toio.Playground
{
    // The window can be moved independently of the fixed shortcuts and robot readout.
    internal sealed class PlaygroundPanel
    {
        const int Width = 368, QuestHeight = 666, Padding = 24, ShortcutWidth = 168;
        const int ReaderWidth = 660, ReaderHeight = 270, CueHeight = 108;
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
        static readonly Color OpenIcon = new Color32(30, 100, 94, 240);

        readonly RectTransform panel, content, shortcut, robots, reader;
        readonly Image grip, close, settings, robotIcon, tapFlash;
        readonly Text notice;
        readonly Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        readonly List<(Image image, Color color, Action click)> buttons = new();
        readonly List<(ToioActor actor, Text role, Text position, Text battery)> readings = new();
        readonly bool headset = ToioMRSetup.OnHeadset;
        readonly Text status;
        readonly Text detail;
        Text cueTitle, cueHint;

        struct MenuHit
        {
            public RectTransform surface;
            public Vector2 local;
            public bool touch, click, pinch;
            public bool Pressed => click || pinch;
        }

        struct HandHover
        {
            public RectTransform ready;
            public MenuHit aim;
        }

        bool pointerLeft, dragging, placed;
        HandHover leftHover, rightHover;
        MenuHit pointer;
        Vector3 grabPoint;
        float grabDistance;
        bool usingReader;
        RectTransform Window => usingReader ? reader : panel;
        public string[] StoryCast { private get; set; }
        public bool Visible => Window.gameObject.activeSelf;
        public bool Engaged { get; private set; }
        public Vector3 TouchNormal { get; private set; }
        public (Vector3 origin, Vector3 hit)? OtherAim { get; private set; }
        float aspect;
        int y;

        public PlaygroundPanel(Transform parent, ToioActor[] actors, ToioBoard board)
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
            panel.anchoredPosition = headset ? Vector2.zero : new Vector2(-28, -31);
            panel.gameObject.AddComponent<Image>().color = Ink;
            Element("Accent", panel, 0, 0, Width, 5).gameObject.AddComponent<Image>().color = Mint;
            Label("toio   /   PLAYGROUND", panel, Padding, 17, headset ? 222 : 320, 42, headset ? 19 : 23, Color.white, true);
            status = Label("", panel, Padding, 55, 320, 52, 17, Mint);
            detail = Label("", panel, Padding, headset ? 588 : 656, 320, 70, 17, Subtle);
            content = Element("Page", panel, 0, 0, Width, height);

            // Resize from the bottom so Stop stays put between reading and acting.
            reader = Element("Story reader", (RectTransform)canvas.transform, 0, 0, ReaderWidth, ReaderHeight);
            reader.pivot = new Vector2(.5f, 0);
            if (headset)
            {
                reader.SetParent(board.transform, false);
                var book = reader.gameObject.AddComponent<Canvas>();
                book.renderMode = RenderMode.WorldSpace;
                book.sortingOrder = canvas.sortingOrder;
                reader.localScale = Vector3.one * (.444f / ReaderWidth);
                reader.localPosition = new Vector3(0, .012f, board.SizeMeters.y * .5f + .08f);
                reader.localRotation = Quaternion.Euler(30, 0, 0);
            }
            else
            {
                reader.anchorMin = reader.anchorMax = new Vector2(.5f, 1);
                reader.anchoredPosition = new Vector2(0, -ReaderHeight - 18);
            }
            Rounded(reader, Ink, 22);
            reader.gameObject.SetActive(false);

            if (headset)
            {
                var dock = new GameObject("Playground shortcuts", typeof(Canvas)).GetComponent<Canvas>();
                dock.renderMode = RenderMode.WorldSpace;
                dock.sortingOrder = canvas.sortingOrder + 1;
                shortcut = (RectTransform)dock.transform;
                shortcut.SetParent(parent, false);
                shortcut.sizeDelta = new Vector2(ShortcutWidth, 84);
                shortcut.localScale = Vector3.one * MetersPerPixel;
                shortcut.gameObject.SetActive(false);
            }
            else
            {
                shortcut = Element("Playground shortcuts", (RectTransform)canvas.transform, 0, 0, ShortcutWidth, 84);
                shortcut.anchorMin = shortcut.anchorMax = Vector2.one;
                shortcut.pivot = Vector2.one * .5f;
                shortcut.anchoredPosition = new Vector2(-120, -44);
            }
            robotIcon = ShortcutIcon("Robot status", 14);
            var face = robotIcon.rectTransform;
            Element("Antenna", face, 27, 12, 2, 7).gameObject.AddComponent<Image>().color = Mint;
            Element("Head", face, 13, 18, 30, 21).gameObject.AddComponent<Image>().color = Color.white;
            Element("Visor", face, 16, 21, 24, 15).gameObject.AddComponent<Image>().color = Ink;
            foreach (int x in new[] { 20, 31 })
                Element("Eye", face, x, 25, 5, 7).gameObject.AddComponent<Image>().color = Mint;
            settings = ShortcutIcon("Settings", 98);
            for (int i = 0; i < 3; i++)
            {
                int y = 18 + i * 10;
                Element("Track", settings.rectTransform, 14, y - 1, 28, 2).gameObject.AddComponent<Image>().color = Color.white;
                var knob = Element("Knob", settings.rectTransform, i == 1 ? 31 : 18, y - 4, 8, 8).gameObject.AddComponent<Image>();
                knob.sprite = Disk();
                knob.color = Mint;
            }
            // The status window opens to the left of Settings, even with the shortcuts on the right.
            int statusX = headset ? ShortcutWidth - 2 * Width - Padding : -572;
            robots = Element("Robot status", shortcut, statusX, 96, Width, 88 + 58 * actors.Length);
            robots.gameObject.AddComponent<Image>().color = Ink;
            Label("ROBOT STATUS", robots, Padding, 8, 320, 36, 20, Color.white, true);
            Label("ROLE", robots, Padding, 45, 112, 28, 14, Subtle, true);
            Label("MAT  (X, Y)", robots, 136, 45, 120, 28, 14, Subtle, true, true);
            Label("BATTERY", robots, 260, 45, 84, 28, 14, Subtle, true, true);
            foreach (var actor in actors)
            {
                int top = 74 + readings.Count * 58;
                Element("Divider", robots, Padding, top, 320, 1).gameObject.AddComponent<Image>().color = Slate;
                var role = Label("", robots, Padding, top, 112, 58, 17, Color.white, true);
                var position = Label("", robots, 136, top, 120, 58, 17, Color.white, center: true);
                var battery = Label("", robots, 260, top, 84, 58, 17, Color.white, true, true);
                readings.Add((actor, role, position, battery));
            }
            robots.gameObject.SetActive(false);
            HighlightShortcuts();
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

            var message = Element("Feedback", (RectTransform)canvas.transform, 0, 0, 300, 60);
            message.pivot = Vector2.one * .5f;
            message.gameObject.AddComponent<Image>().color = RestingIcon;
            notice = Label("", message, 8, 0, 284, 60, 17, Subtle, center: true);
            message.gameObject.SetActive(false);
        }

        Image ShortcutIcon(string name, int x)
        {
            var icon = Element(name, shortcut, x, 14, 56, 56).gameObject.AddComponent<Image>();
            icon.sprite = Disk();
            return icon;
        }

        void RefreshRobots()
        {
            for (int i = 0; i < readings.Count; i++)
            {
                var (actor, role, position, battery) = readings[i];
                role.text = StoryCast != null && i < StoryCast.Length ? $"#{i + 1}\n{StoryCast[i]}"
                    : actor ? actor.role : "Unassigned";
                role.color = actor ? actor.color : Subtle;
                bool connected = actor && actor.IsConnected;
                bool tracked = actor && actor.IsTracked;
                position.text = tracked ? $"{actor.MatPosition.x:0}, {actor.MatPosition.y:0}"
                    : connected ? "Off mat" : "Offline";
                position.color = tracked ? Color.white : Subtle;
                int charge = actor ? actor.Battery : -1;
                battery.text = charge is >= 0 and <= 100 ? $"{charge}%" : "-";
                battery.color = charge < 0 ? Subtle : charge <= 20 ? Amber : Mint;
            }
        }

        // One small mask for the icon, slider knobs and rounded ends of the grip.
        internal static Sprite Disk()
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

        static Image Rounded(RectTransform rect, Color color, float radius)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.sprite = Disk();
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 32 / radius;
            return image;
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
            text.supportRichText = false;
            text.text = value;
            text.raycastTarget = false;
            return text;
        }

        public void SetText(string heading, string hint, string feedback, ToioBoard board)
        {
            if (cueTitle)
            {
                cueTitle.text = heading;
                cueHint.text = hint;
            }
            else if (!usingReader)
            {
                status.text = heading;
                detail.text = hint;
            }
            if (robots.gameObject.activeSelf) RefreshRobots();
            if (!headset) return;
            var message = notice.transform.parent;
            bool show = !Visible && board.isActiveAndEnabled && !string.IsNullOrEmpty(feedback);
            message.gameObject.SetActive(show);
            if (!show) return;
            message.SetPositionAndRotation(board.transform.TransformPoint(0, .045f, board.SizeMeters.y * .5f + .04f),
                board.transform.rotation * Quaternion.Euler(35, 0, 0));
            notice.text = feedback;
        }

        public void Reset(bool useReader)
        {
            var page = usingReader ? reader : content;
            for (int i = page.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(page.GetChild(i).gameObject);
            if (usingReader != useReader)
            {
                bool visible = Visible;
                Window.gameObject.SetActive(false);
                usingReader = useReader;
                Window.gameObject.SetActive(visible);
                if (usingReader) robots.gameObject.SetActive(false);
                HighlightShortcuts();
                aspect = 0;
            }
            cueTitle = cueHint = null;
            StoryCast = null;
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

        void ReaderButton((string label, Action action) item, int x, int width, bool primary = false, int top = -1)
        {
            var (label, action) = item;
            if (label == null) return;
            var rect = Element(label, reader, x, top < 0 ? reader.sizeDelta.y - 76 : top, width, 60);
            bool stop = label == "Stop";
            var bg = Rounded(rect, stop ? new Color32(71, 56, 51, 255) : primary && action != null ? Mint : Slate, 15);
            var color = stop ? Amber : action == null ? Subtle : primary ? Ink : Color.white;
            if (stop) Rounded(Element("Stop icon", rect, 31, 23, 14, 14), Amber, 2);
            int inset = stop ? 22 : 0;
            Label(label, rect, inset, 0, width - inset, 60, 21, color, true, true);
            if (action != null) buttons.Add((bg, bg.color, action));
        }

        public void ReaderPage(string title, string progress, string passage,
            (string, Action) left, (string label, Action action) middle, (string, Action) right, bool warning = false,
            int page = 0, Action<int> showPage = null)
        {
            reader.sizeDelta = new Vector2(ReaderWidth, ReaderHeight);
            var heading = Label(title, reader, Padding, 10, 456, 38, 21, warning ? Amber : Mint, true);
            heading.resizeTextForBestFit = true;
            heading.resizeTextMinSize = 15;
            heading.resizeTextMaxSize = 21;
            Label(progress, reader, 480, 10, 156, 38, 19, Subtle, true).alignment = TextAnchor.MiddleRight;
            var body = Label(passage, reader, Padding, 48, ReaderWidth - 2 * Padding, 136, 24, Color.white);
            body.lineSpacing = 1.08f;
            if (showPage == null)
            {
                body.resizeTextForBestFit = true;
                body.resizeTextMinSize = 18;
                body.resizeTextMaxSize = 24;
            }
            else if (body.preferredHeight > 136)
            {
                body.fontSize = 21;
                if (body.preferredHeight > 136) Paginate(body, heading, page, showPage);
            }
            ReaderButton(left, Padding, 136);
            bool perform = middle.label == "Next";
            ReaderButton(middle, 180, 162, perform);
            ReaderButton(right, 434, 202, !perform);
        }

        public void ReaderCue(Action stop, Action reread)
        {
            reader.sizeDelta = new Vector2(ReaderWidth, CueHeight);
            ReaderButton(("Stop", stop), Padding, 136);
            int width = reread == null ? 456 : 300;
            cueTitle = Label("", reader, 180, 18, width, 34, 23, Amber, true);
            cueHint = Label("", reader, 180, 52, width, 46, 19, Color.white);
            cueHint.resizeTextForBestFit = true;
            cueHint.resizeTextMinSize = 16;
            cueHint.resizeTextMaxSize = 19;
            if (reread != null) ReaderButton(("Reread", reread), 500, 136);
        }

        // Keep text navigation separate from the fixed row of performance controls.
        void Paginate(Text label, Text heading, int page, Action<int> showPage)
        {
            string value = label.text;
            label.alignment = TextAnchor.UpperLeft;
            label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 504);
            var pages = new List<string>();
            while (value.Length > 0)
            {
                int low = 1, high = value.Length;
                while (low < high)
                {
                    int mid = (low + high + 1) / 2;
                    label.text = value.Substring(0, mid);
                    if (label.preferredHeight <= label.rectTransform.rect.height) low = mid;
                    else high = mid - 1;
                }
                int space = low < value.Length ? value.LastIndexOfAny(new[] { ' ', '\n' }, low) : -1;
                if (space > low / 2) low = space;
                if (low > 1 && char.IsHighSurrogate(value[low - 1])) low--;
                pages.Add(value.Substring(0, low));
                value = value.Substring(low).TrimStart();
            }
            page = Mathf.Clamp(page, 0, pages.Count - 1);
            label.text = pages[page];
            heading.text += $"    ·    Page {page + 1}/{pages.Count}";
            ReaderButton(("Prev", page > 0 ? () => showPage(page - 1) : null), 548, 88, top: 48);
            ReaderButton(("More", page + 1 < pages.Count ? () => showPage(page + 1) : null), 548, 88, top: 124);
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
                Label(label, rect, 0, 0, w, height, items.Length == 3 ? 16 : 18, active ? Ink : Color.white, true, true);
                if (action != null) buttons.Add((background, background.color, action));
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

        public void Place(ToioMRSetup setup)
        {
            if (!setup.ViewCamera) return;
            if (!headset)
            {
                var camera = setup.ViewCamera;
                if (aspect == camera.aspect) return;
                aspect = camera.aspect;
                const float panelWidth = (Width + 28f) / 860f;
                var size = setup.board.SizeMeters;
                if (usingReader)
                {
                    // Reserve the full reading area even while the cue is short. The mat stays still.
                    const float top = (ReaderHeight + 64f) / 860f;
                    camera.orthographicSize = Mathf.Max(size.y * .53f / (1 - top), size.x * .56f / aspect);
                    camera.transform.position = setup.board.transform.position - camera.transform.forward
                        + camera.transform.up * (camera.orthographicSize * top);
                    return;
                }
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
                // Align the right edges once. Moving the window or turning the head leaves the buttons in place.
                float shortcutX = (Width - ShortcutWidth) * .5f;
                shortcut.SetPositionAndRotation(panel.parent.TransformPoint(shortcutX, 430, 0), panel.rotation);
                shortcut.gameObject.SetActive(true);
                placed = true;
                panel.parent.gameObject.SetActive(true);
            }
        }

        void ShowPanel(bool open, Transform eye)
        {
            CancelInteraction();
            if (open && headset)
            {
                // Keep a nearby placement. Calling the menu from across the room brings it back into view.
                var offset = panel.position - eye.position;
                if (offset.magnitude > 1.25f || Vector3.Dot(eye.forward, offset.normalized) < .7f ||
                    Vector3.Dot(panel.forward, offset.normalized) < .5f)
                    PlaceNear(eye);
                notice.transform.parent.gameObject.SetActive(false);
            }
            Window.gameObject.SetActive(open);
            HighlightShortcuts();
        }

        void HighlightShortcuts(Image hover = null)
        {
            Color Tint(Image icon, bool open)
            {
                var color = open ? OpenIcon : RestingIcon;
                return hover == icon ? Color.Lerp(color, Color.white, .3f) : color;
            }
            settings.color = Tint(settings, Visible);
            robotIcon.color = Tint(robotIcon, robots.gameObject.activeSelf);
        }

        public void CancelInteraction()
        {
            TouchNormal = default;
            OtherAim = null;
            pointer = default;
            leftHover = rightHover = default;
            Engaged = dragging = false;
            foreach (var (image, color, _) in buttons) image.color = color;
            HighlightShortcuts();
            if (!headset) return;
            close.color = Slate;
            grip.color = RestingGrip;
            grip.rectTransform.localScale = Vector3.one;
            tapFlash.rectTransform.sizeDelta = Vector2.zero;
        }

        bool Contains(RectTransform surface, Vector2 local)
        {
            // Prose is passive. A ray crossing it must not claim a pinch above the mat.
            if (surface == reader)
            {
                var point = reader.TransformPoint(local);
                foreach (var (image, _, _) in buttons)
                    if (Over(image, point)) return true;
                return false;
            }
            if (surface.rect.Contains(local)) return true;
            if (surface == panel) return GripZone.Contains(local);
            return robots.gameObject.activeSelf && robots.rect.Contains(robots.InverseTransformPoint(surface.TransformPoint(local)));
        }

        bool Near(RectTransform surface, Vector3 tip, out Vector2 local, out float front)
        {
            front = Vector3.Dot(surface.position - tip, surface.forward);
            local = surface.InverseTransformPoint(tip);
            return front >= -.04f && front <= .055f && Contains(surface, local);
        }

        RectTransform Touch(ToioMRSetup.HandContact hand, ref RectTransform ready, out Vector2 local, out bool tap)
        {
            tap = false;
            var surface = shortcut;
            bool overDock = Near(shortcut, hand.tip, out local, out float front);
            if (Visible && Near(Window, hand.tip, out var panelPoint, out float panelFront) &&
                (!overDock || Mathf.Abs(panelFront) < Mathf.Abs(front)))
            {
                surface = Window;
                local = panelPoint;
                front = panelFront;
            }
            else if (!overDock) return ready = null;
            // Arm on the way in, then require a finger lift before another tap, even across page changes.
            if (ready != surface) ready = null;
            if (front > .02f && !hand.pinching && !hand.fist) ready = surface;
            tap = ready && (front <= .006f || hand.down);
            if (tap) ready = null;
            return surface;
        }

        bool Intersect(Ray ray, RectTransform surface, out Vector2 point, out float distance)
        {
            point = default;
            var plane = new Plane(surface.forward, surface.position);
            if (!plane.Raycast(ray, out distance)) return false;
            point = surface.InverseTransformPoint(ray.GetPoint(distance));
            // From behind the window only its grip works. Pulling it turns the window back toward you.
            if (Vector3.Dot(ray.direction, surface.forward) < 0)
                return surface == panel && GripZone.Contains(point);
            return Contains(surface, point);
        }

        RectTransform Aim(Ray ray, out Vector2 point)
        {
            var surface = shortcut;
            bool overDock = Intersect(ray, shortcut, out point, out float distance);
            if (Visible && Intersect(ray, Window, out var panelPoint, out float panelDistance) &&
                (!overDock || panelDistance < distance))
            {
                surface = Window;
                point = panelPoint;
            }
            else if (!overDock) return null;
            return surface;
        }

        MenuHit Probe(ToioMRSetup.HandContact? hand, Ray? ray, ref HandHover hover, MatPlacement placement)
        {
            // Only a fresh pinch can start an interaction, including after tracking returns.
            if (hand is not { fist: false, claw: false } contact || (contact.pinching && !contact.down))
            {
                hover = default;
                return default;
            }
            var previous = hover.aim;
            hover.aim = default;
            MenuHit hit = default;
            hit.surface = Touch(contact, ref hover.ready, out hit.local, out hit.click);
            if (hit.surface) hit.touch = true;
            else
            {
                if (!ray.HasValue || placement != null && (placement.SettingCenter
                    ? placement.PinNear(hand) : placement.NearHandle(hand))) return default;
                hit.surface = Aim(ray.Value, out hit.local);
                if (!hit.surface) return default;
                if (previous.surface == hit.surface && Vector2.Distance(hit.local, previous.local) < 75)
                    hit.local = Vector2.Lerp(previous.local, hit.local, 1 - Mathf.Exp(-28 * Time.unscaledDeltaTime));
                hit.click = contact.down;
                hover.aim = hit;
            }
            hit.pinch = contact.down;
            return hit;
        }

        MenuHit PickHand(ToioMRSetup setup, MatPlacement placement, bool? capturedLeft)
        {
            var left = Probe(capturedLeft == true ? null : setup.LeftHand, setup.LeftRay, ref leftHover, placement);
            var right = Probe(capturedLeft == false ? null : setup.RightHand, setup.RightRay, ref rightHover, placement);
            if (!left.surface && !right.surface) return default;
            // An idle menu ray must not swallow a press on the mat.
            if (!left.Pressed && !right.Pressed && setup.Pressed) return default;

            bool useLeft = pointerLeft;
            if (!left.surface || !right.surface) useLeft = left.surface;
            else if (left.Pressed != right.Pressed) useLeft = left.Pressed;
            else if (left.touch != right.touch) useLeft = left.touch;
            var hit = useLeft ? left : right;
            if (!hit.touch) setup.SelectRay(useLeft);
            // Show both possible targets until one hand presses or starts a drag.
            var other = useLeft ? right : left;
            if (!hit.Pressed && other.surface && !other.touch && (useLeft ? setup.RightRay : setup.LeftRay) is { } ray)
                OtherAim = (ray.origin, other.surface.TransformPoint(other.local));
            pointerLeft = useLeft;
            return hit;
        }

        bool Holding(ToioMRSetup setup)
        {
            if (!pointer.Pressed || (pointerLeft ? setup.LeftHand : setup.RightHand) is not { } hand) return false;
            if (!pointer.pinch)
                return Near(pointer.surface, hand.tip, out _, out float front) && front <= .02f;
            if (!hand.pinching) return false;
            if (pointer.touch) return true;
            if (!(pointerLeft ? setup.LeftRay : setup.RightRay).HasValue) return false;
            setup.SelectRay(pointerLeft);
            return true;
        }

        Vector3 Drag(ToioMRSetup setup)
        {
            // Keep the original contact point attached to the same finger or ray in three dimensions.
            var target = pointer.touch ? (pointerLeft ? setup.LeftHand : setup.RightHand).Value.tip
                : setup.Pointer.GetPoint(grabDistance);
            var root = panel.parent;
            var local = grabPoint * MetersPerPixel;
            var direction = Vector3.ProjectOnPlane(target - root.rotation * local - setup.ViewCamera.transform.position, Vector3.up);
            var yaw = direction.sqrMagnitude > .04f ? Quaternion.LookRotation(direction) : root.rotation;
            var center = target - yaw * local;
            center.y = Mathf.Max(.24f, center.y);
            float blend = 1 - Mathf.Exp(-30 * Time.unscaledDeltaTime);
            root.SetPositionAndRotation(Vector3.Lerp(root.position, center, blend), Quaternion.Slerp(root.rotation, yaw, blend));
            return panel.TransformPoint((Vector2)grabPoint);
        }

        bool Over(Image image, Vector3 hit)
        {
            var rect = image.rectTransform;
            var bounds = rect.rect;
            if (headset)
            {
                bounds.min -= Vector2.one * 3;
                bounds.max += Vector2.one * 3;
            }
            return bounds.Contains(rect.InverseTransformPoint(hit));
        }

        bool Highlight(Image image, Color color, bool inside, Vector3 hit)
        {
            bool over = inside && Over(image, hit);
            image.color = over ? Color.Lerp(color, Color.white, .35f) : color;
            return over;
        }

        void PointAtShortcuts(Vector2 local, bool click, Transform eye)
        {
            Image hover = shortcut.rect.Contains(local) ? (local.x < 0 ? robotIcon : settings) : null;
            if (click && hover == settings) ShowPanel(!Visible, eye);
            if (click && hover == robotIcon)
            {
                robots.gameObject.SetActive(!robots.gameObject.activeSelf);
                if (robots.gameObject.activeSelf) RefreshRobots();
            }
            HighlightShortcuts(hover);
            foreach (var (image, color, _) in buttons) image.color = color;
            if (!headset) return;
            close.color = Slate;
            grip.color = RestingGrip;
            grip.rectTransform.localScale = Vector3.one;
        }

        public bool Point(ToioMRSetup setup, MatPlacement placement, out Vector3 hit, bool? capturedLeft = null)
        {
            hit = default;
            TouchNormal = default;
            OtherAim = null;
            Engaged = false;
            if (headset)
            {
                if (!placed) return false;
                if (Holding(setup))
                {
                    Engaged = true;
                    hit = dragging ? Drag(setup) : pointer.surface.TransformPoint(pointer.local);
                    if (pointer.touch) TouchNormal = -pointer.surface.forward;
                    return true;
                }
                dragging = false;
                var next = PickHand(setup, placement, capturedLeft);
                if (!next.surface || !Contains(next.surface, next.local))
                {
                    CancelInteraction();
                    return false;
                }
                hit = next.surface.TransformPoint(next.local);
                if (next.surface == shortcut) PointAtShortcuts(next.local, next.click, setup.ViewCamera.transform);
                else PointAtWindow(setup, next, hit);

                // A callback can rebuild or hide the window. Consume the press until this hand releases.
                pointer = next;
                if (next.touch) TouchNormal = -next.surface.forward;
                Engaged = next.Pressed;
                if (Engaged) leftHover = rightHover = default;
                return true;
            }

            if (Mouse.current == null) return false;
            var mouse = Mouse.current.position.ReadValue();
            RectTransformUtility.ScreenPointToLocalPointInRectangle(shortcut, mouse, null, out var local);
            if (Contains(shortcut, local))
            {
                PointAtShortcuts(local, setup.Pressed, setup.ViewCamera.transform);
                return true;
            }
            HighlightShortcuts();
            if (!Visible) return false;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Window, mouse, null, out local);
            bool inside = Window.rect.Contains(local);
            PointAtButtons(Window.TransformPoint(local), inside, setup.Pressed);
            return inside;
        }

        void PointAtWindow(ToioMRSetup setup, MenuHit next, Vector3 hit)
        {
            HighlightShortcuts();
            if (usingReader)
            {
                PointAtButtons(hit, true, next.click);
                return;
            }
            if (close.gameObject.activeSelf && Highlight(close, Slate, true, hit) && next.click)
            {
                ShowPanel(false, setup.ViewCamera.transform);
                return;
            }
            bool overGrip = GripZone.Contains(next.local);
            grip.color = overGrip ? Color.white : RestingGrip;
            grip.rectTransform.localScale = Vector3.one * (overGrip ? 1.12f : 1);
            if (overGrip && next.pinch)
            {
                // Preserve fingertip depth in the window's frame as it turns.
                grabPoint = next.touch ? panel.InverseTransformPoint((pointerLeft ? setup.LeftHand : setup.RightHand).Value.tip)
                    : (Vector3)next.local;
                grabDistance = next.touch ? 0 : Vector3.Distance(setup.Pointer.origin, hit);
                dragging = true;
                grip.color = Mint;
            }
            PointAtButtons(hit, true, next.click);
        }

        void PointAtButtons(Vector3 buttonPoint, bool inside, bool click)
        {
            Action invoke = null;
            foreach (var (image, color, action) in buttons)
            {
                if (!Highlight(image, color, inside, buttonPoint) || !click) continue;
                invoke = action;
                if (headset && !usingReader)
                {
                    // The flash survives callbacks that immediately rebuild the row.
                    tapFlash.rectTransform.anchoredPosition = image.rectTransform.anchoredPosition;
                    tapFlash.rectTransform.sizeDelta = image.rectTransform.sizeDelta;
                    tapFlash.canvasRenderer.SetAlpha(.32f);
                    tapFlash.CrossFadeAlpha(0, .16f, true);
                }
            }
            invoke?.Invoke();
        }
    }
}
