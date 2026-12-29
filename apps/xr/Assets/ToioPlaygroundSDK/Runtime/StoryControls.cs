using System;
using System.Collections.Generic;
using UnityEngine;
using static toio.Playground.PlaygroundPanel;

namespace toio.Playground
{
    // An exclusive page of the playground. Mat gestures here can only teach a
    // movement or place a landmark, never fall through to manual driving.
    internal sealed class StoryControls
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
        Page page;
        int actorIndex, movementIndex, placeIndex, nameIndex, textPage;
        bool placing, readAhead;
        public bool Open { get; private set; }
        public bool Capturing => teaching.Active;
        ToioActor Teacher => manager.actors[actorIndex];
        List<StoryMovement> Library => story.Setup.library;
        List<StoryZone> Zones => story.Setup.zones;
        string[] Places => story.Setup.farm ? places : story.Last?.landmarks ?? blank;
        string Role(int i) => story.Setup.farm ? animals[i] : story.Last?.cast[i] ?? $"Cube {i + 1}";

        public StoryControls(ToioManager manager, string server, PlaygroundPanel panel,
            PlaygroundInk ink, Action rebuild, Action<string> notify)
        {
            this.manager = manager;
            this.panel = panel;
            this.ink = ink;
            this.rebuild = rebuild;
            this.notify = notify;
            story = new StoryDirector(manager, server);
            teaching = new StoryTeaching(manager.board, notify);
        }

        public void Enter()
        {
            Open = true;
            Show(Page.Performance);
        }

        public void Close()
        {
            Open = false;
            Stop();
            ink.StoryZones(null);
        }

        public void Stop(string reason = null)
        {
            story.Stop(reason);
            teaching.Clear();
            readAhead = placing = false;
            textPage = 0;
            ink.StoryPath(null, Mint);
        }

        void Show(Page next)
        {
            Stop();
            page = next;
            rebuild();
        }

        public void Tick()
        {
            if (story.Tick())
            {
                if (story.Ready == null) { readAhead = false; textPage = 0; }
                rebuild();
            }
        }

        public string Hint()
        {
            if (!string.IsNullOrEmpty(story.Message)) return story.Message;
            if (page == Page.Setup) return story.Loading ? "Loading browser setup..." : "Loading or starting over never moves the cubes.";
            if (page == Page.Guide) return placing
                ? ToioMRSetup.OnHeadset ? "Pinch just above the mat to place the outline." : "Click the mat to place the outline."
                : "Choose performers or leave on Auto. A target applies to the next turn only.";
            if (page == Page.Library || page == Page.Teach)
                return !Teacher.IsTracked ? "Check the selected cube on the mat." : "Teaching and previews only draw guides. Cubes stay still.";
            if (story.Playing != null) return "Read aloud at your own pace. Stop interrupts the entire turn.";
            if (story.Finished) return "The end. Start over keeps the layout and movements.";
            if (story.Loading) return $"Preparing turn {story.Number} in the background...";
            if (story.Ready != null) return $"Turn {story.Number} ready. Press Next when you want the cubes to move.";
            return "Prepare the next turn, then press Next when you are ready to speak.";
        }

        public void Build()
        {
            ink.StoryZones(Zones.ConvertAll(z => z.Bounds));
            switch (page)
            {
                case Page.Performance: Performance(); break;
                case Page.Setup: Setup(); break;
                case Page.Guide: Guide(); break;
                case Page.Library: Movements(); break;
                case Page.Teach: Teach(); break;
            }
        }

        void Performance()
        {
            var cue = story.Playing ?? (readAhead ? story.Ready : story.Last) ?? story.Ready;
            if (cue == null) panel.Section("OPENING");
            else
            {
                string cast = string.Join(" + ", Array.ConvertAll(cue.tracks, t => cue.cast[t.rover - 1]));
                if (cast.Length > 24) cast = $"{cue.cast[cue.tracks[0].rover - 1]} + {cue.tracks.Length - 1} others";
                panel.Section($"{(cue == story.Ready ? "UP NEXT" : "TURN")} {cue.number} / {StoryDirector.Turns}    {cast}");
            }
            panel.Passage(cue?.narration ?? story.Setup.story, textPage, n => { textPage = n; rebuild(); });

            bool moving = story.Playing != null;
            if (story.Finished) panel.Row(("Start over", () => { story.Reset(); Show(Page.Performance); }, Mint));
            else
            {
                bool busy = moving || story.Loading;
                string button = moving ? "Performing" : story.Loading ? "Preparing..." : story.Ready != null ? "Next" : "Prepare";
                panel.Row((button, busy ? null : () =>
                {
                    readAhead = false;
                    textPage = 0;
                    if (story.Ready != null) story.Next();
                    else story.Prepare();
                    rebuild();
                }, busy ? default : Mint), ("Stop", () => { Stop("Stopped. Prepare again when ready."); rebuild(); }, Amber));
            }
            panel.Row(("Cast & map", moving ? null : () => Show(Page.Guide), default),
                ("Movements", moving ? null : () => Show(Page.Library), default),
                ("Setup", moving ? null : () => Show(Page.Setup), default));
            panel.Row((readAhead ? "Current line" : "Read next", story.Ready != null && story.Last != null
                    ? () => { readAhead = !readAhead; textPage = 0; rebuild(); } : null, default),
                ("Back to cubes", () => { Close(); rebuild(); }, default));
        }

        void Setup()
        {
            panel.Section("STORY SETUP");
            panel.Note($"{(story.Setup.farm ? "Farm fable" : "Custom story")}   /   {Library.Count} movements\n{Zones.Count} landmarks   /   {story.Number - 1} turns played");
            panel.Row(("Start over", story.Loading ? null : () => { story.Reset(); Show(Page.Performance); }, default));
            panel.Section("REPLACE SETUP");
            panel.Note("Load the opening, places and movements shared by the browser, or restore the farm presets.");
            panel.Row(("Load browser", story.Loading ? null : () => { story.LoadSetup(); rebuild(); }, Mint),
                ("Farm presets", story.Loading ? null : () => { story.Reset(StorySetup.Farm()); Show(Page.Performance); }, default));
            panel.Row((story.Loading ? "Cancel" : "Back", () => Show(Page.Performance), default));
        }

        void ChangeActor()
        {
            actorIndex = (actorIndex + 1) % manager.actors.Length;
            Show(page);
        }

        void Movements()
        {
            movementIndex = Mathf.Clamp(movementIndex, 0, Mathf.Max(0, Library.Count - 1));
            panel.Section($"MOVEMENTS    {Library.Count} / 12");
            if (Library.Count > 0)
            {
                var movement = Library[movementIndex];
                panel.Note(movement.name + "\n" + movement.Description);
                void Select(int step)
                {
                    movementIndex = (movementIndex + step + Library.Count) % Library.Count;
                    Show(Page.Library);
                }
                panel.Row(("Previous", () => Select(-1), default), ($"{movementIndex + 1} / {Library.Count}", null, default),
                    ("Next", () => Select(1), default));
                panel.Row(("Preview", () =>
                {
                    if (Teacher.IsTracked) ink.StoryPath(StoryTeaching.Trace(Teacher, movement), Mint);
                    else notify("Place this cube on the mat first.");
                }, default), ("Remove", () => { Library.RemoveAt(movementIndex); Show(Page.Library); }, default));
            }
            else panel.Note("Teach your first movement or add the farm presets.");
            panel.Row(($"Cube {actorIndex + 1}", ChangeActor, default), ("Add presets", () =>
            {
                foreach (var preset in StorySetup.Farm().library)
                    if (Library.Count < 12 && !Taken(preset.name)) Library.Add(preset);
                Show(Page.Library);
            }, default));
            panel.Row((Library.Count < 12 ? "Teach" : "Library full", Library.Count < 12 ? () => Show(Page.Teach) : null, Mint),
                ("Back", () => Show(Page.Performance), default));
        }

        bool Taken(string name) => Library.Exists(m => string.Equals(m.name, name, StringComparison.OrdinalIgnoreCase));

        string MovementName(StoryMovement draft)
        {
            string[] names = draft.kind == "turn"
                ? new[] { draft.degrees < 0 ? "Turn left" : "Turn right", "Look around", "Celebrate" }
                : new[] { "Follow the path", "Explore", "Slip away", "Rush ahead" };
            string title = names[nameIndex % names.Length];
            string name = title;
            for (int n = 2; Taken(name); n++) name = title + " " + n;
            return name;
        }

        void Teach()
        {
            var draft = teaching.Draft;
            panel.Section("TEACH A MOVEMENT");
            panel.Note(ToioMRSetup.OnHeadset ? "Pinch to trace a path. Make a fist and trace an arc around the cube to rotate."
                : "Left-drag to draw a path. Right-drag an arc around the cube to rotate.");
            panel.Row(($"Cube {actorIndex + 1}", ChangeActor, default), ("Clear", () => Show(Page.Teach), default));
            if (draft != null)
            {
                draft.name = MovementName(draft);
                panel.Note(draft.name + "\n" + draft.Description);
                panel.Row(("Another name", () => { nameIndex++; rebuild(); }, default));
            }
            else panel.Note("Open your hand or release the mouse to finish. Hold still on a path to add a pause.");
            panel.Row(("Save", draft == null ? null : () =>
            {
                Library.Add(draft);
                movementIndex = Library.Count - 1;
                Show(Page.Library);
            }, draft != null ? Mint : default), ("Cancel", () => Show(Page.Library), default));
        }

        void Guide()
        {
            panel.Section(story.Performers.Count == 0 ? "PERFORMERS    /    AUTO" : "PERFORMERS    /    NEXT TURN");
            for (int start = 0; start < manager.actors.Length; start += 3)
            {
                var row = new (string, Action, Color)[Math.Min(3, manager.actors.Length - start)];
                for (int j = 0; j < row.Length; j++)
                {
                    int id = start + j + 1;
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
            if (page == Page.Teach)
            {
                var draft = teaching.Draft;
                bool used = teaching.Update(setup, Teacher, out hit);
                ink.StoryPath(teaching.Points, Mint);
                if (draft != teaching.Draft) { nameIndex = 0; rebuild(); }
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
