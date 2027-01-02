using System;
using System.Collections.Generic;
using UnityEngine;
using static toio.Playground.PlaygroundPanel;

namespace toio.Playground
{
    // Both story pages own the mat exclusively, including while waiting for a reply.
    internal interface IStoryControls
    {
        bool Open { get; }
        bool Capturing { get; }
        CubeGesture Selection { get; }
        void Enter(CubeGesture manual);
        void Close();
        void Stop(string reason);
        void Build();
        void Tick();
        string Hint();
        bool Point(ToioMRSetup setup, out Vector3 hit);
    }

    // An exclusive page of the playground. Mat gestures here can only teach a
    // movement or place a landmark, never fall through to manual driving.
    internal sealed class StoryControls : IStoryControls
    {
        enum Page { Performance, Setup, Library, Teach, Guide }
        readonly StoryDirector story;
        readonly StoryTeaching teaching;
        readonly ToioManager manager;
        readonly PlaygroundPanel panel;
        readonly PlaygroundInk ink;
        readonly Action rebuild;
        readonly Action<string> notify;
        readonly string[] animals = { "Cow", "Duck", "Pig", "Sheep", "Horse", "Hen" };
        readonly string[] places = { "Barn", "Gate", "Haystack", "Pond" };
        readonly string[] blank = { "Place 1", "Place 2", "Place 3", "Place 4" };
        int shownCast;
        Page page;
        readonly (StoryMovement movement, Vector2 position, float heading)[] guides;
        int movementIndex, placeIndex, nameIndex, readerTurn, textPage;
        bool placing;
        public bool Open { get; private set; }
        public bool Reading => Open && page == Page.Performance;
        // Turn zero is the opening. Only Proceed advances past the completed text.
        StoryCue Cue => story.Playing ?? (readerTurn == story.Number ? story.Ready : null);
        public bool Capturing => teaching.Gesture.Active;
        public CubeGesture Selection => Open && story.Previewing == null &&
            (page == Page.Teach || (page == Page.Library && !Current.Group)) ? teaching.Gesture : null;
        StoryMovement Current => page == Page.Library ? Library[movementIndex] : teaching.Draft;
        int[] Targets => Current?.Group == true ? Current.members : teaching.Selection;
        bool ShowGhost => page == Page.Teach && teaching.SoloIndex >= 0 && Current?.kind != "turn";
        static string Cubes(int[] ids) => ids.Length > 1 ? "Cubes " + string.Join(", ", ids) : $"Cube {ids[0]}";
        List<StoryMovement> Library => story.Setup.library;
        List<StoryZone> Zones => story.Setup.zones;
        string[] Places => story.Setup.farm ? places : story.Last?.landmarks ?? blank;
        string Role(int i)
        {
            if (story.Setup.farm && i < animals.Length) return animals[i];
            var cast = (Cue ?? story.Last)?.cast;
            return cast != null && i < cast.Length && !string.IsNullOrEmpty(cast[i]) ? cast[i] : $"Cube {i + 1}";
        }

        public StoryControls(ToioManager manager, string server, PlaygroundPanel panel,
            PlaygroundInk ink, Action rebuild, Action<string> notify)
        {
            this.manager = manager;
            this.panel = panel;
            this.ink = ink;
            this.rebuild = rebuild;
            this.notify = notify;
            story = new StoryDirector(manager, server);
            guides = new (StoryMovement, Vector2, float)[manager.actors.Length];
            teaching = new StoryTeaching(manager, story, notify);
        }

        public void Enter(CubeGesture manual)
        {
            Open = true;
            teaching.Gesture.Select(manual.Selected.ContainsKey);
            Show(Page.Library);
        }

        public void Close()
        {
            Open = false;
            Stop();
            ink.StoryZones(null);
        }

        void BackToCubes()
        {
            Close();
            rebuild();
        }

        public void Stop(string reason = null)
        {
            bool keepDraft = Open && story.Previewing != null;
            story.Stop(keepDraft ? null : reason);
            if (!keepDraft)
            {
                teaching.Clear();
                nameIndex = 0;
            }
            placing = false;
            readerTurn = story.Passages.Count;
            textPage = 0;
            ink.PerformerNumbers(null);
            ClearGuide();
        }

        void ClearGuide()
        {
            Array.Clear(guides, 0, guides.Length);
            ink.StoryPath(null, Mint);
        }

        void Show(Page next)
        {
            Stop();
            page = next == Page.Library && Library.Count == 0 ? Page.Teach : next;
            teaching.Gesture.LassoOnly = page == Page.Library;
            if (page == Page.Performance) story.Prepare();
            rebuild();
        }

        public void Tick()
        {
            if (story.Tick() || (page == Page.Guide && shownCast != PresentCast())) rebuild();
            if (Reading)
            {
                if (Cue != null) ink.PerformerNumbers(Cue.tracks);
                return;
            }
            // Keep every guide at its starting pose during physical preview.
            if (story.Previewing != null || Capturing) return;
            var movement = Current;
            if (movement == null && !ShowGhost) return;
            if (page == Page.Library && !movement.Group && teaching.SoloIndex < 0) return;
            var ids = Targets;
            bool changed = false;
            for (int i = 0; i < ids.Length; i++)
            {
                int index = ids[i] - 1;
                var actor = index >= 0 && index < manager.actors.Length ? manager.actors[index] : null;
                if (!actor || !actor.IsTracked)
                {
                    if (guides[0] != default) ClearGuide();
                    return;
                }
                var pose = (movement, actor.MatPosition, actor.Heading);
                changed |= guides[i] != pose;
                guides[i] = pose;
            }
            if (!changed) return;
            for (int i = 0; i < ids.Length; i++)
            {
                var actor = manager.actors[ids[i] - 1];
                var line = movement == null ? null : StoryTeaching.Trace(actor, movement);
                ink.StoryPath(line, Mint, ShowGhost, i);
                if (!ShowGhost) continue;
                if (line == null) ink.Waypoint(actor.MatPosition, actor.Heading, Amber);
                else DrawPoint(line[^2], line[^1], false);
            }
        }

        void DrawPoint(Vector2 from, Vector2 target, bool pending)
        {
            var delta = target - from;
            float heading = delta == Vector2.zero ? manager.actors[teaching.SoloIndex].Heading : Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
            ink.Waypoint(target, heading, pending && teaching.Waypoints.Problem != null ? Color.red : Amber,
                pending ? from : null);
        }

        public string Hint()
        {
            if (!string.IsNullOrEmpty(story.Message)) return story.Message;
            if (page == Page.Setup) return story.Loading ? "Loading browser setup..." : "Loading or starting over never moves the cubes.";
            if (page == Page.Guide) return placing
                ? ToioMRSetup.OnHeadset ? "Pinch just above the mat to place the outline." : "Click the mat to place the outline."
                : "Choose performers or leave on Auto. A target applies to the next turn only.";
            if (story.Previewing != null) return "Keep the mat clear. Stop preview interrupts the movement.";
            if (page is Page.Library or Page.Teach)
            {
                if (teaching.DraggingGhost) return teaching.Waypoints.Problem ??
                    (ToioMRSetup.OnHeadset ? "Open your hand to place this point." : "Release to place this point.");
                if (Selection is { Dragging: true }) return "Release to keep the draft. A red target cancels the whole drag.";
                if (Selection?.Lasso.Count > 0) return "Release to select the highlighted cubes.";
                if (page == Page.Library && !Current.Group && teaching.SoloIndex < 0)
                    return "Trace a loop around one cube to preview this movement.";
                var ids = Targets;
                if (ids.Length == 0) return "Trace a loop around one or more cubes to start.";
                foreach (int id in ids)
                    if (id > manager.actors.Length || !manager.actors[id - 1].IsTracked)
                        return $"Place cube {id} on the mat.";
                if (Selection is { Turning: true })
                {
                    int degrees = Selection.Degrees;
                    string turn = degrees == 0 ? "Sweep around the white ring" : $"{Math.Abs(degrees)}° {(degrees < 0 ? "left" : "right")}";
                    return turn + (ToioMRSetup.OnHeadset ? ". Hold your hand open to finish." : ". Release to finish.");
                }
                if (page == Page.Teach && teaching.Draft == null) return "Cubes stay still while you teach. Only Preview moves them.";
                if (Current.Group) return $"Preview moves cubes {string.Join(", ", Current.members)} together. Clear their paths first.";
                return $"Preview moves cube {ids[0]} from its current position. Clear its path first.";
            }
            return null;
        }

        public void Build()
        {
            var roles = new string[manager.actors.Length];
            for (int i = 0; i < roles.Length; i++) roles[i] = Role(i);
            panel.StoryCast = roles;
            if (Reading) { Performance(); return; }
            ink.StoryZones(page is Page.Teach or Page.Library ? null : Zones.ConvertAll(z => z.Bounds));
            if (story.Previewing is { } preview)
            {
                panel.Section($"PREVIEWING    /    {Cubes(Targets)}");
                panel.Note(preview.name + "\n" + preview.Description);
                panel.Row(("Stop preview", () => { Stop(); rebuild(); }, Amber));
                return;
            }
            switch (page)
            {
                case Page.Setup: Setup(); break;
                case Page.Guide: Guide(); break;
                case Page.Library: Movements(); break;
                case Page.Teach: Teach(); break;
            }
        }

        void Performance()
        {
            var cue = Cue;
            // A stopped or invalidated turn has no passage. Background replies
            // leave both the selected passage and its current text page alone.
            int latest = story.Passages.Count;
            if (cue == null && readerTurn > latest) { readerTurn = latest; textPage = 0; }
            PerformanceMap(cue);

            void Read(int turn) { readerTurn = turn; textPage = 0; rebuild(); }
            void Halt() { Stop("Stopped. Retry when ready."); rebuild(); }
            void Retry() { story.Prepare(); rebuild(); }
            void Next() { story.Next(); rebuild(); }
            void Restart() { story.Reset(); Show(Page.Performance); }

            string progress = readerTurn == 0 ? "Opening" : $"Turn {readerTurn} of {StoryDirector.Turns}";
            void Display(string title, string passage, (string, Action) left, (string, Action) middle,
                (string, Action) right, bool highlight = false) =>
                panel.ReaderPage(title, progress, passage.Replace("” “", "”\n“"), left, middle, right,
                    highlight, textPage, n => { textPage = n; rebuild(); });

            (string, Action) stop = ("Stop", Halt);
            if (cue != null)
            {
                string cast = string.Join(" + ", Array.ConvertAll(cue.tracks, t => $"#{t.rover} {Role(t.rover - 1)}"));
                if (cast.Length > 32) cast = string.Join(" + ", Array.ConvertAll(cue.tracks, t => $"#{t.rover}"));
                // Keep Next away from Proceed so a double tap cannot start the robots.
                if (story.Playing != null)
                    Display($"Moving   ·   {cast}", cue.narration, stop, default, ("Performing...", null), true);
                else
                    Display($"Next moves {cast}", cue.narration, stop, ("Next", Next), ("Reread", () => Read(latest)), true);
                return;
            }

            string text = readerTurn == 0 ? story.Setup.story : story.Passages[readerTurn - 1];
            bool pending = story.Loading || story.Ready != null;
            (string, Action) setup = ("Setup", () => Show(Page.Setup));
            var left = pending ? stop : setup;
            (string, Action) earlier = readerTurn > 0 ? ("Earlier", () => Read(readerTurn - 1)) : pending ? setup : default;
            if (readerTurn < latest)
                Display("Earlier passage", text, left, earlier, ("Latest passage", () => Read(latest)));
            else if (story.Finished)
                Display("The end", text, left, earlier, ("Start over", Restart));
            else
            {
                string title = story.Setup.farm ? "Farm fable" : "Custom story";
                (string, Action) action = story.Loading ? ("Loading cue...", null)
                    : story.Ready != null ? ("Proceed", () => Read(story.Number)) : ("Retry", Retry);
                Display(story.Message ?? title, text, left, earlier, action, story.Message != null);
            }
        }

        void PerformanceMap(StoryCue cue)
        {
            // Landmarks can be placed in any order and some may be absent.
            var bounds = new Rect[4];
            foreach (var zone in Zones) bounds[zone.id] = zone.Bounds;
            int goal = -1;
            if (cue != null)
            {
                var end = cue.tracks[0].path[^1];
                goal = story.Goal >= 0 ? story.Goal : Zones.Find(z => z.Contains(new Vector2(end.x, end.y)))?.id ?? -1;
            }
            ink.StoryZones(bounds, cue?.landmarks ?? Places, goal);
            ink.PerformerNumbers(cue?.tracks);
            if (cue == null) { ink.StoryPath(null, Mint); return; }
            var line = new List<Vector2>();
            for (int i = 0; i < cue.tracks.Length; i++)
            {
                var path = cue.tracks[i].path;
                line.Clear();
                foreach (var pose in path)
                {
                    var point = new Vector2(pose.x, pose.y);
                    if (line.Count == 0 || point != line[^1]) line.Add(point);
                }
                // A turn in place has only one position. Show the same arc as in teaching.
                if (line.Count == 1)
                    StoryTeaching.DrawTurn(line, line[0], path[0].heading, Mathf.RoundToInt(path[^1].heading - path[0].heading));
                ink.StoryPath(line, Mint, index: i);
            }
        }

        void Setup()
        {
            panel.Section("STORY SETUP");
            panel.Note($"{(story.Setup.farm ? "Farm fable" : "Custom story")}   /   {Library.Count} movements\n{Zones.Count} landmarks   /   {story.Number - 1} turns played");
            panel.Row(("Cast & map", story.Loading ? null : () => Show(Page.Guide), default),
                ("Movements", story.Loading ? null : () => Show(Page.Library), default));
            panel.Row(("Start over", story.Loading ? null : () => { story.Reset(); Show(Page.Performance); }, default));
            panel.Section("CHANGE STORY");
            panel.Note("Keep your moves. Load a shared story and add new moves by name, or return to the farm.");
            panel.Row(("Load browser", story.Loading ? null : () => { story.LoadSetup(); rebuild(); }, Mint),
                ("Farm fable", story.Loading ? null : () => { story.Reset(StorySetup.Farm()); Show(Page.Performance); }, default));
            panel.Row(("Exit story", BackToCubes, default),
                (story.Loading ? "Cancel" : "Open story", () => Show(story.Loading ? Page.Setup : Page.Performance), Mint));
        }

        void Preview(StoryMovement movement)
        {
            story.Preview(teaching.SoloIndex, movement);
            if (ShowGhost && story.Previewing != null)
            {
                ClearGuide();
                ink.StoryPath(StoryTeaching.Trace(manager.actors[teaching.SoloIndex], movement), Mint, true);
            }
            rebuild();
        }

        void Movements()
        {
            movementIndex = Mathf.Clamp(movementIndex, 0, Library.Count - 1);
            var movement = Library[movementIndex];
            bool full = Library.Count >= StorySetup.MaxMovements;
            panel.Section($"MOVEMENTS    {Library.Count} / {StorySetup.MaxMovements}");
            panel.Note(movement.name + "\n" + movement.Description);
            void Select(int step)
            {
                movementIndex = (movementIndex + step + Library.Count) % Library.Count;
                Show(Page.Library);
            }
            if (Library.Count > 1)
                panel.Row(("Previous", () => Select(-1), default), ($"{movementIndex + 1} / {Library.Count}", null, default),
                    ("Next", () => Select(1), default));
            if (movement.Group || teaching.SoloIndex >= 0)
                panel.Row(($"Preview {Cubes(Targets)}", () => Preview(movement), default));
            else panel.Note("Lasso one cube to preview this solo movement.");
            panel.Row((full ? "Library full" : "Teach another", full ? null : () => Show(Page.Teach), default),
                ("Remove", () => { Library.RemoveAt(movementIndex); Show(Page.Library); }, default));
            if (manager.actors.Length is >= 1 and <= 6)
            {
                panel.Row(("Setup", () => Show(Page.Setup), default));
                panel.Row(("Back to cubes", BackToCubes, default),
                    (story.Last == null ? "Start story" : "Resume story", () => Show(Page.Performance), Mint));
            }
            else
            {
                panel.Note("Stories support one to six cube roles.");
                panel.Row(("Back to cubes", BackToCubes, default));
            }
        }

        string MovementName(StoryMovement draft)
        {
            string[] names = draft.kind == "turn"
                ? new[] { draft.degrees < 0 ? "Turn left" : "Turn right", "Look around", "Celebrate" }
                : draft.Straight ? new[] { draft.Group ? "Move together" : "Move straight", "Make way", "Rush ahead" }
                : new[] { "Follow the path", "Explore", "Slip away", "Rush ahead" };
            string title = names[nameIndex % names.Length];
            string name = title;
            for (int n = 2; story.Setup.HasMovement(name); n++) name = title + " " + n;
            return name;
        }

        void Teach()
        {
            var draft = teaching.Draft;
            var ids = teaching.Selection;
            panel.Section(ids.Length == 0 ? "TEACH    /    SELECT CUBES" : $"TEACH    /    {Cubes(ids)}");
            panel.Note(ToioMRSetup.OnHeadset
                ? "Pinch a loop to select. Drag a fist to move. Sweep a palm-down claw around the ring to turn."
                : "Left-drag a loop to select. Right-drag to move. Shift + right-drag an arc to turn.");
            panel.Note(ids.Length switch
            {
                0 => "Select one cube for a solo move or path. Loop around several to teach them together.",
                1 => "Drag once for a straight move. Drag again anywhere on the mat to extend the path from the ghost.",
                _ => "A drag keeps the cubes spaced apart. A turn rotates each cube in place."
            });
            string cancelLabel = Library.Count == 0 ? "Back to cubes" : "Cancel";
            Action cancel = Library.Count == 0 ? BackToCubes : () => Show(Page.Library);
            if (draft == null)
            {
                panel.Row((cancelLabel, cancel, default));
                return;
            }
            draft.name = MovementName(draft);
            panel.Note(draft.name + "\n" + draft.Description);
            void Clear() => Show(Page.Teach);
            if (ShowGhost)
                panel.Row(("Undo point", () => { teaching.Undo(); story.Stop(); nameIndex = 0; rebuild(); }, default),
                    ("Clear", Clear, default));
            else panel.Row(("Clear", Clear, default));
            panel.Row(("Another name", () => { nameIndex++; rebuild(); }, default),
                ("Preview", () => Preview(draft), default));
            panel.Row(("Save", () =>
            {
                Library.Add(draft);
                movementIndex = Library.Count - 1;
                Show(Page.Library);
            }, Mint), (cancelLabel, cancel, default));
        }

        int PresentCast()
        {
            int mask = 0;
            for (int i = 0; i < manager.actors.Length; i++)
                if (story.Present(i)) mask |= 1 << i;
            return mask;
        }

        void Guide()
        {
            shownCast = PresentCast();
            story.Performers.RemoveAll(id => !story.Present(id - 1));
            panel.Section(story.Performers.Count == 0 ? "PERFORMERS    /    AUTO" : "PERFORMERS    /    NEXT TURN");
            for (int start = 0; start < manager.actors.Length; start += 3)
            {
                var row = new (string, Action, Color)[Math.Min(3, manager.actors.Length - start)];
                for (int j = 0; j < row.Length; j++)
                {
                    int id = start + j + 1;
                    if (!story.Present(id - 1))
                    {
                        row[j] = ($"{id}  {Role(id - 1)} (away)", null, default);
                        continue;
                    }
                    row[j] = ($"{id}  {Role(id - 1)}", () =>
                    {
                        if (!story.Performers.Remove(id)) story.Performers.Add(id);
                        rebuild();
                    }, story.Performers.Contains(id) ? Mint : default);
                }
                panel.Row(row);
            }
            panel.Section(story.Goal < 0 ? "LANDMARKS    /    NO TARGET" : $"TARGET    /    {Places[story.Goal]}");
            var zone = Zones.Find(z => z.id == placeIndex);
            void Select(int delta)
            {
                placeIndex = (placeIndex + delta + 4) % 4;
                placing = false;
                rebuild();
            }
            panel.Row(("<", () => Select(-1), default), (Places[placeIndex], null, zone != null ? Mint : default),
                (">", () => Select(1), default));
            panel.Row((placing ? "Cancel" : "Place", () => { placing = !placing; rebuild(); }, placing ? Amber : default),
                ("Remove", zone == null || (story.Setup.farm && zone.id == 1) ? null : () =>
                {
                    Zones.Remove(zone);
                    if (story.Goal == zone.id) story.Goal = -1;
                    placing = false;
                    rebuild();
                }, default),
                ("Target", zone == null ? null : () => { story.Goal = story.Goal == zone.id ? -1 : zone.id; rebuild(); },
                    story.Goal == placeIndex ? Mint : default));
            panel.Row(("Auto", () => { story.Performers.Clear(); story.Goal = -1; rebuild(); }, default),
                ("Done", () => Show(Page.Performance), Mint));
            if (zone == null) ink.StoryPath(null, Mint);
            else Outline(zone);
        }

        void Outline(StoryZone zone)
        {
            var b = zone.Bounds;
            ink.StoryPath(new[] { b.min, new Vector2(b.xMax, b.yMin), b.max, new Vector2(b.xMin, b.yMax), b.min }, Mint);
        }

        public bool Point(ToioMRSetup setup, out Vector3 hit)
        {
            hit = default;
            if (story.Previewing != null) return false;
            if (Selection != null)
            {
                bool held = teaching.DraggingGhost;
                var draft = teaching.Draft;
                var ids = teaching.Selection;
                bool used = teaching.Update(setup, out hit);
                if (teaching.DraggingGhost)
                {
                    if (draft?.kind == "turn" && guides[0] != default) ClearGuide();
                    DrawPoint(teaching.Waypoints.From, teaching.Waypoints.Target, true);
                }
                else if (held || (Capturing && guides[0] != default)) ClearGuide();
                if (draft != teaching.Draft || ids != teaching.Selection) { story.Stop(); nameIndex = 0; rebuild(); }
                return used;
            }
            if (!placing) return false;
            bool select;
            if (ToioMRSetup.OnHeadset)
            {
                var hand = setup.LeftHand is { down: true } ? setup.LeftHand : setup.RightHand ?? setup.LeftHand;
                if (!hand.HasValue) return false;
                hit = hand.Value.tip;
                select = hand.Value.down;
            }
            else
            {
                if (!setup.HasPointer) return false;
                hit = setup.Tip;
                select = setup.Pressed;
            }
            var board = manager.board;
            if (Mathf.Abs(board.transform.InverseTransformPoint(hit).y) > .12f || !board.TryGetTarget(hit, out var dots))
                return false;
            var zone = new StoryZone
            {
                id = placeIndex, x = Mathf.Clamp(Mathf.RoundToInt(dots.x), 155, 345),
                y = story.Setup.farm && placeIndex == 1 ? 191 : Mathf.Clamp(Mathf.RoundToInt(dots.y), 191, 309),
            };
            Outline(zone);
            if (!select) return true;
            if (Zones.Exists(z => z.id != zone.id && Math.Abs(z.x - zone.x) <= 70 && Math.Abs(z.y - zone.y) <= 54))
            {
                notify("Leave a gap between landmarks.");
                return true;
            }
            Zones.RemoveAll(z => z.id == zone.id);
            Zones.Add(zone);
            placing = false;
            rebuild();
            return true;
        }
    }
}
