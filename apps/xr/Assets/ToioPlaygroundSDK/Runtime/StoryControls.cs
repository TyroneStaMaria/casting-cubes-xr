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
        (StoryMovement movement, Vector2 position, float heading) guide;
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
            if (!keepDraft) teaching.Clear();
            readAhead = placing = false;
            textPage = 0;
            guide = default;
            ink.StoryPath(null, Mint);
        }

        void Show(Page next)
        {
            Stop();
            page = Library.Count == 0 ? Page.Teach : next;
            rebuild();
        }

        public void Tick()
        {
            if (story.Tick())
            {
                if (story.Ready == null) { readAhead = false; textPage = 0; }
                rebuild();
            }
            // Reposition the guide if the user moves the cube by hand. During a
            // preview it stays on the original route as the cube travels along it.
            if (story.Previewing != null) return;
            var movement = page == Page.Library ? Library[movementIndex] : teaching.Draft;
            if (movement == null) return;
            if (!Teacher || !Teacher.IsTracked)
            {
                if (guide.movement != null) ink.StoryPath(null, Mint);
                guide = default;
                return;
            }
            var pose = (movement, Teacher.MatPosition, Teacher.Heading);
            if (guide == pose) return;
            guide = pose;
            ink.StoryPath(StoryTeaching.Trace(Teacher, movement), Mint);
        }

        public string Hint()
        {
            if (!string.IsNullOrEmpty(story.Message)) return story.Message;
            if (page == Page.Setup) return story.Loading ? "Loading browser setup..." : "Loading or starting over never moves the cubes.";
            if (page == Page.Guide) return placing
                ? ToioMRSetup.OnHeadset ? "Pinch just above the mat to place the outline." : "Click the mat to place the outline."
                : "Choose performers or leave on Auto. A target applies to the next turn only.";
            if (story.Previewing != null) return "Keep the mat clear. The cube stays at its new position.";
            if (page is Page.Library or Page.Teach)
            {
                if (!Teacher || !Teacher.IsTracked) return $"Place cube {actorIndex + 1} on the mat.";
                if (teaching.Turning)
                {
                    int degrees = teaching.Degrees;
                    string turn = degrees == 0 ? "Turn a little farther" : $"{Math.Abs(degrees)}° {(degrees < 0 ? "left" : "right")}";
                    return turn + (ToioMRSetup.OnHeadset ? ". Open your hand to finish." : ". Release to finish.");
                }
                if (page == Page.Teach && teaching.Draft == null) return "The cube stays still while you teach. Save a move to use it in the story.";
                return $"Preview moves cube {actorIndex + 1} from its current position. Clear its path first.";
            }
            if (story.Playing != null) return "Read aloud at your own pace. Stop interrupts the entire turn.";
            if (story.Finished) return "The end. Start over keeps the layout and movements.";
            if (story.Loading) return $"Preparing turn {story.Number} in the background...";
            if (story.Ready != null) return $"Turn {story.Number} ready. Press Next when you want the cubes to move.";
            return "Prepare the next turn, then press Next when you are ready to speak.";
        }

        public void Build()
        {
            ink.StoryZones(page is Page.Teach or Page.Library ? null : Zones.ConvertAll(z => z.Bounds));
            if (story.Previewing is { } preview)
            {
                panel.Section($"PREVIEWING    /    CUBE {actorIndex + 1}");
                panel.Note(preview.name + "\n" + preview.Description);
                panel.Row(("Stop preview", () => { Stop(); rebuild(); }, Amber));
                return;
            }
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
                ("Back to cubes", BackToCubes, default));
        }

        void Setup()
        {
            panel.Section("STORY SETUP");
            panel.Note($"{(story.Setup.farm ? "Farm fable" : "Custom story")}   /   {Library.Count} movements\n{Zones.Count} landmarks   /   {story.Number - 1} turns played");
            panel.Row(("Start over", story.Loading ? null : () => { story.Reset(); Show(Page.Performance); }, default));
            panel.Section("CHANGE STORY");
            panel.Note("Keep your moves. Load a shared story and add new moves by name, or return to the farm.");
            panel.Row(("Load browser", story.Loading ? null : () => { story.LoadSetup(); rebuild(); }, Mint),
                ("Farm fable", story.Loading ? null : () => { story.Reset(StorySetup.Farm()); Show(Page.Performance); }, default));
            panel.Row((story.Loading ? "Cancel" : "Back", () => Show(Page.Performance), default));
        }

        void ChangeActor()
        {
            actorIndex = (actorIndex + 1) % manager.actors.Length;
            story.Stop();
            rebuild();
        }

        void Preview(StoryMovement movement)
        {
            story.Preview(actorIndex, movement);
            rebuild();
        }

        void Movements()
        {
            movementIndex = Mathf.Clamp(movementIndex, 0, Library.Count - 1);
            var movement = Library[movementIndex];
            bool full = Library.Count == StorySetup.MaxMovements;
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
            panel.Row(($"Cube {actorIndex + 1}", ChangeActor, default), ("Preview", () => Preview(movement), default));
            panel.Row((full ? "Library full" : "Teach another", full ? null : () => Show(Page.Teach), default),
                ("Remove", () => { Library.RemoveAt(movementIndex); Show(Page.Library); }, default));
            if (manager.actors.Length is >= 2 and <= 6)
                panel.Row(("Back to cubes", BackToCubes, default),
                    (story.Last == null ? "Start story" : "Resume story", () => Show(Page.Performance), Mint));
            else
            {
                panel.Note("Stories need two to six cube roles. You can teach and preview with one.");
                panel.Row(("Back to cubes", BackToCubes, default));
            }
        }

        string MovementName(StoryMovement draft)
        {
            string[] names = draft.kind == "turn"
                ? new[] { draft.degrees < 0 ? "Turn left" : "Turn right", "Look around", "Celebrate" }
                : new[] { "Follow the path", "Explore", "Slip away", "Rush ahead" };
            string title = names[nameIndex % names.Length];
            string name = title;
            for (int n = 2; story.Setup.HasMovement(name); n++) name = title + " " + n;
            return name;
        }

        void Teach()
        {
            var draft = teaching.Draft;
            panel.Section("TEACH A MOVEMENT");
            panel.Note(ToioMRSetup.OnHeadset ? "Pinch to draw. To turn, face your palm down, spread and curl your fingers, then twist like a dial."
                : "Left-drag to draw a path. Right-drag an arc around the cube to rotate.");
            panel.Row(($"Cube {actorIndex + 1}", ChangeActor, default), ("Clear", () => Show(Page.Teach), default));
            if (draft != null)
            {
                draft.name = MovementName(draft);
                panel.Note(draft.name + "\n" + draft.Description);
                panel.Row(("Another name", () => { nameIndex++; rebuild(); }, default),
                    ("Preview", () => Preview(draft), default));
            }
            else panel.Note(ToioMRSetup.OnHeadset ? "Hold still to add a pause. Open your hand to finish, then save your movement."
                : "Hold still to add a pause. Release the mouse to finish, then save your movement.");
            panel.Row(("Save", draft == null ? null : () =>
            {
                Library.Add(draft);
                movementIndex = Library.Count - 1;
                Show(Page.Library);
            }, draft != null ? Mint : default), Library.Count == 0
                ? ("Back to cubes", BackToCubes, default) : ("Cancel", () => Show(Page.Library), default));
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
            if (story.Previewing != null) return false;
            if (page == Page.Teach)
            {
                var draft = teaching.Draft;
                bool used = teaching.Update(setup, Teacher, out hit);
                if (teaching.Draft == null) ink.StoryPath(teaching.Points, Mint);
                if (draft != teaching.Draft) { story.Stop(); nameIndex = 0; rebuild(); }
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
