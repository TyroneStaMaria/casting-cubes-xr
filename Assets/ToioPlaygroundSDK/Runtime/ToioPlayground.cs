using System;
using System.Collections.Generic;
using System.IO;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using static toio.Playground.PlaygroundPanel;

namespace toio.Playground
{
    /// <summary>Control the board with tracked hands on Quest or a mouse in the desktop simulator.</summary>
    [DefaultExecutionOrder(200)]
    public sealed class ToioPlayground : MonoBehaviour
    {
        public ToioManager manager;
        public ToioMRSetup setup;
        public ToioGroup group;
        public ToioPath route;
        public ToioTrigger checkpoint;
        public ToioRecorder recorder;
        public ToioObstacle blockPrefab;
        public Material lineMaterial;

        enum Tool { Move, Draw, Block }
        const float TouchHeight = .012f, LiftHeight = .028f;
        Tool tool;
        bool together, wasHeld, dragging, setupPage, adjustingMenu, wasAligned, wasReplaying, wasRecording;
        ToioActor picked;
        int selected, corner;
        Vector3 topLeft;
        readonly List<Vector2> stroke = new();
        readonly List<Vector2> waypoints = new();
        bool drawing, penLeft, leftRaised, rightRaised;
        Vector2 pen, lastContact;
        readonly List<ToioObstacle> blocks = new();
        PlaygroundPanel panel;
        PlaygroundInk ink;
        MatPlacement placement;
        CubeGesture gesture;
        Transform destination;
        string feedback;
        float feedbackUntil, nextStatus;
        ToioActor Actor => manager.actors[selected];
        ToioBoard Board => manager.board;
        bool HandsOnBoard => ToioMRSetup.OnHeadset && setup.IsAligned && !setupPage && !adjustingMenu && !recorder.IsReplaying;
        bool TableDrawing => HandsOnBoard && tool == Tool.Draw;
        bool TableMove => HandsOnBoard && tool == Tool.Move;

        void Start()
        {
            panel = new PlaygroundPanel(transform);
            ink = new PlaygroundInk(transform, Board, lineMaterial);
            gesture = new CubeGesture(Board, manager.actors, Notify);
            destination = new GameObject("Drag target").transform;
            destination.SetParent(Board.transform, false);
            setupPage = !setup.IsAligned;
            UpdateBoardVisibility();
            checkpoint.onEnter.AddListener(OnCheckpoint);
            for (int i = 0; i < manager.actors.Length; i++)
            {
                int index = i;
                var actor = manager.actors[i];
                ink.MarkActor(actor);
                actor.onPressed.AddListener(() => Select(index));
                actor.onDisconnected.AddListener(() =>
                {
                    if (!gesture.Selected.Remove(actor)) return;
                    gesture.Cancel();
                    SyncSingleSelection();
                });
                actor.onLifted.AddListener(() => Notify(actor.role + " lifted"));
                actor.onArrived.AddListener(() => Notify(actor.role + " arrived"));
            }
            BuildPanel();
        }

        void OnCheckpoint(ToioActor actor)
        {
            Notify(actor.role + " reached the checkpoint");
            if (actor.IsConnected && !recorder.IsReplaying) actor.Cube.PlayPresetSound(1, 100);
        }

        void Notify(string message)
        {
            feedback = message;
            feedbackUntil = Time.unscaledTime + 2;
        }

        void Select(int index)
        {
            if (drawing) EndStroke(false);
            selected = index;
            together = false;
            if (ToioMRSetup.OnHeadset) gesture.Select(actor => actor == Actor);
            BuildPanel();
        }

        void SyncSingleSelection()
        {
            if (gesture.Selected.Count == 1) selected = Array.FindIndex(manager.actors, gesture.Selected.ContainsKey);
        }

        void SelectAll()
        {
            if (ToioMRSetup.OnHeadset)
            {
                gesture.Select(_ => true);
                SyncSingleSelection();
                tool = Tool.Move;
            }
            else
            {
                together = !together;
                if (together) tool = Tool.Move;
            }
            BuildPanel();
        }

        void SetTool(Tool next)
        {
            tool = next;
            if (next == Tool.Draw) together = false;
            BuildPanel();
        }

        void BuildPanel()
        {
            wasRecording = recorder.IsRecording;
            ink.ShowDrawArea(TableDrawing);
            if (!TableDrawing) leftRaised = rightRaised = false;
            if (!TableMove) gesture.Cancel();
            panel.Reset();
            if (adjustingMenu)
            {
                panel.AdjustMenu(() => { adjustingMenu = false; BuildPanel(); });
                if (!setupPage) panel.Row(("Stop all", Stop, Amber));
            }
            else if (placement != null)
            {
                panel.Section("01     DRAG THE MAT");
                panel.Note(ToioMRSetup.OnHeadset
                    ? "Pinch inside to slide. To turn, pinch two opposite gold corners, one with each hand."
                    : "Drag inside to move. Drag a gold corner to rotate. The arrow marks the top edge.");
                if (ToioMRSetup.OnHeadset)
                {
                    panel.Row((placement.SettingCenter ? "Cancel touch" : "Touch center", () =>
                    {
                        placement.SettingCenter = !placement.SettingCenter;
                        BuildPanel();
                    }, placement.SettingCenter ? Amber : default),
                        ("Bring here", () => { placement.BringHere(setup.ViewCamera.transform); BuildPanel(); }, default));
                    panel.Row(("Lower 5 mm", () => { placement.AdjustHeight(-.005f); BuildPanel(); }, default),
                              ("Raise 5 mm", () => { placement.AdjustHeight(.005f); BuildPanel(); }, default));
                }
                panel.Section("02     OPTIONAL CUBE GUIDE");
                panel.Note("Drag a colored ring onto its cube. Turn the mat around that point to line up another cube.");
                panel.Section("03     CHECK THE OUTLINE");
                panel.Row(("Apply", () => FinishPlacement(true), Mint),
                          ("Cancel", () => FinishPlacement(false), default));
            }
            else if (setupPage)
            {
                panel.Section("01     ALIGN THE MAT");
                panel.Row(("Drag mat", BeginPlacement, Mint));
                panel.Row(("Touch two corners", BeginManual, corner > 0 ? Amber : default));
                if (ToioMRSetup.OnHeadset)
                {
                    panel.Row(("Scan board QR", () => { corner = 0; setup.ScanQr?.Invoke(); }, default));
                    panel.Section("02     LOCAL ANCHOR");
                    panel.Row(("Load", () => { corner = 0; setup.LoadAnchor?.Invoke(); }, default),
                              ("Save", () => setup.SaveAnchor?.Invoke(), default));
                    panel.Row(("Forget saved position", () => setup.ClearAnchor?.Invoke(), default));
                }
                panel.Section("03     CHECK THE OUTLINE");
                panel.Row((setup.IsAligned ? "Use this board" : "Waiting for alignment", () =>
                {
                    if (!setup.IsAligned) return;
                    corner = 0;
                    setupPage = false;
                    BuildPanel();
                }, setup.IsAligned ? Mint : default));
            }
            else
            {
                panel.Section("01     CUBES");
                if (TableMove)
                    panel.Row(("Select all", SelectAll, default), ("Deselect", gesture.Deselect, default));
                else
                    panel.Row((Actor.role + "   >", () => Select((selected + 1) % manager.actors.Length),
                            together ? default : Actor.color),
                        (together ? "All selected" : "Select all", SelectAll, together ? Mint : default));
                panel.Row(("Connect", Connect, default), ("Claim next", manager.ClaimNext, default));
                panel.Section("02     BOARD");
                panel.Row(("Move", () => SetTool(Tool.Move), tool == Tool.Move ? Mint : default),
                    ("Draw", () => SetTool(Tool.Draw), tool == Tool.Draw ? Mint : default),
                    ("Block", () => SetTool(Tool.Block), tool == Tool.Block ? Mint : default));
                panel.Row((together ? group.formation.ToString() + "   >" : "Run path", RunPathOrCycle, default),
                    ("Clear marks", ClearMarks, default));
                panel.Row(("Align board", () => { Stop(); setupPage = true; setup.Status = ""; BuildPanel(); }, default),
                    ("Stop all", Stop, Amber));
                panel.Section("03     SESSION");
                panel.Row((recorder.IsRecording ? "Save" : "Record", Record, recorder.IsRecording ? Amber : default),
                    (recorder.IsReplaying ? "End replay" : "Replay", Replay, recorder.IsReplaying ? Mint : default));
            }
            if (ToioMRSetup.OnHeadset && !adjustingMenu && (setup.IsAligned || placement != null))
                panel.Row(("Adjust menu", () => { adjustingMenu = true; BuildPanel(); }, default));
            nextStatus = 0;
        }

        void Connect()
        {
            recorder.StopReplay();
            manager.Connect();
        }

        void Record()
        {
            if (recorder.IsRecording) { recorder.StopRecording(); Notify(Path.GetFileName(recorder.FilePath)); }
            else recorder.StartRecording();
            BuildPanel();
        }

        void Replay()
        {
            if (recorder.IsReplaying) recorder.StopReplay();
            else if (recorder.IsRecording || File.Exists(recorder.FilePath)) recorder.Replay();
            else Notify("Record a session first.");
        }

        void ClearMarks()
        {
            foreach (var block in blocks) Destroy(block.gameObject);
            blocks.Clear();
            ink.Route(Array.Empty<Vector2>());
        }

        void RunPathOrCycle()
        {
            if (together)
            {
                group.formation = (ToioGroup.Formation)(((int)group.formation + 1) % 3);
                BuildPanel();
                return;
            }
            if (recorder.IsReplaying) return;
            if (TableMove && gesture.Selected.Count != 1)
            {
                Notify("Select one cube to run a path.");
                return;
            }
            ink.Route(route.points);
            if (!Actor.IsTracked) return;
            route.actor = Actor;
            route.Play();
        }

        void UpdateBoardVisibility()
        {
            wasAligned = setup.IsAligned;
            // Hide the old overlay in passthrough, but leave desktop simulation running.
            Board.gameObject.SetActive(wasAligned && (placement == null || !ToioMRSetup.OnHeadset));
        }

        void BeginPlacement()
        {
            corner = 0;
            setup.CancelPendingAlignment?.Invoke();
            setup.Status = "";
            placement = new MatPlacement(setup, manager.actors);
            UpdateBoardVisibility();
            BuildPanel();
        }

        void FinishPlacement(bool apply)
        {
            if (apply)
            {
                setup.ReleaseAnchor?.Invoke();
                setup.ApplyPose(placement.Preview);
                setup.Status = ToioMRSetup.OnHeadset
                    ? "Check the outline. Save to remember this position on the headset."
                    : "Check the outline, then choose Use this board.";
            }
            placement = null;
            UpdateBoardVisibility();
            BuildPanel();
        }

        void BeginManual()
        {
            setup.ReleaseAnchor?.Invoke();
            setup.Status = "";
            corner = 1;
            BuildPanel();
        }

        void TouchCorner(Vector3 tip)
        {
            if (corner == 1)
            {
                topLeft = tip;
                corner = 2;
                return;
            }
            if (Vector3.Distance(topLeft, tip) < Board.SizeMeters.x * .5f) return;
            setup.Align(topLeft, tip);
            setup.Status = "Check the outline at all four corners.";
            corner = 0;
            BuildPanel();
        }

        void Stop()
        {
            placement?.Release();
            gesture?.Cancel();
            if (drawing) EndStroke(false);
            picked = null;
            dragging = false;
            manager.StopAll();
        }

        void OnApplicationPause(bool paused) { if (paused && manager) Stop(); }

        void LateUpdate()
        {
            if (wasAligned != setup.IsAligned || wasReplaying != recorder.IsReplaying || wasRecording != recorder.IsRecording)
            {
                wasReplaying = recorder.IsReplaying;
                UpdateBoardVisibility();
                BuildPanel();
            }
            if (!ToioMRSetup.OnHeadset && Keyboard.current?.spaceKey.wasPressedThisFrame == true) Stop();
            panel.Place(setup, placement);
            ProcessPointer();
            ink.Destination(Actor, together, setup.IsAligned && placement == null, TableMove ? gesture : null);
            if (Time.unscaledTime >= nextStatus)
            {
                nextStatus = Time.unscaledTime + .1f;
                string status = recorder.IsReplaying ? "Playback   /   motors disconnected" : manager.Status;
                if (recorder.IsRecording) status = "Recording   /   " + status;
                panel.SetText(status, Hint());
            }
        }

        string Hint()
        {
            if (adjustingMenu) return "Tap or point and pinch. Done saves this layout relative to your mat.";
            if (placement != null)
            {
                if (placement.SettingCenter) return "Touch the mat center with your index fingertip, then pinch.";
                if (ToioMRSetup.OnHeadset && placement.HeldCorner >= 0)
                    return placement.Turning ? "Turn both hands around the white ring. Release either pinch to stop."
                        : "Keep pinching. Pinch the opposite gold ring with your other hand.";
                if (placement.CubePinned) return "The white ring stays fixed while you turn. Drag empty space to reset the pivot.";
                return ToioMRSetup.OnHeadset
                    ? "Pinch within 8 cm of the outline. Touch center sets the height. The arrow marks the top."
                    : "Hold the left mouse button to drag. The white ring marks the rotation center.";
            }
            if (setupPage)
            {
                if (corner > 0) return $"Touch the top {(corner == 1 ? "left" : "right")} corner with your index fingertip, then pinch.";
                if (!string.IsNullOrEmpty(setup.Status)) return setup.Status;
                return ToioMRSetup.OnHeadset ? "Tap a button or point and pinch to choose an alignment method."
                    : "Choose an alignment method for your Position ID mat.";
            }
            if (recorder.IsReplaying) return "Showing recorded poses. Connect again after replay.";
            if (TableMove && gesture.Active) return gesture.Dragging
                ? "Drag your fist. Open to move. A red target cancels the whole move."
                : "Keep pinching to trace a loop. Release to select the cubes inside.";
            if (feedbackUntil > Time.unscaledTime) return feedback;
            if (TableMove) return gesture.Selected.Count == 0
                ? "Pinch above the mat, trace around the cubes and release to select."
                : $"{gesture.Selected.Count} selected. Make a fist and drag. Open to move, or pinch to reselect.";
            if (tool == Tool.Block) return "Point at the mat to add a block. Select a block to remove it.";
            if (TableDrawing) return drawing ? "Lift your finger to finish and drive the route."
                : "Touch inside the gold line with your index finger. Write on the mat, then lift to drive.";
            if (tool == Tool.Draw) return "Hold and draw a route on the mat. Release to drive it.";
            if (together) return "Choose a formation, then point to its center on the mat.";
            if (!Actor.IsTracked) return "Place the selected cube on the mat. Press its button to claim a role.";
            return "Pick a cube or drag it to a target. Reach the green checkpoint.";
        }

        void ProcessPointer()
        {
            var ray = setup.Pointer;
            bool down = setup.Held && !wasHeld;
            bool up = !setup.Held && wasHeld;
            wasHeld = setup.Held;
            Vector3 hit = default;
            // A nearby grab takes priority even if the hand happens to point at a button.
            bool direct = ToioMRSetup.OnHeadset && !adjustingMenu && placement is { SettingCenter: false };
            if (direct && placement.Grab(setup, out hit))
            {
                ink.Pointer(setup, hit, true, true, placement);
                return;
            }
            if (TableMove && gesture.Update(setup, out hit))
            {
                if (!gesture.Active) SyncSingleSelection();
                ink.Pointer(setup, hit, gesture.Active, true, null, Board.transform.up);
                return;
            }
            Vector3 penHit = default;
            bool onPaper = TableDrawing && DrawOnTable(out penHit);
            if (!direct && (!setup.HasPointer || !setup.Held)) placement?.Release();
            bool overMenu = placement?.Dragging != true && !(onPaper && drawing) && panel.Point(setup, down, out hit);
            if (onPaper && !overMenu)
            {
                ink.Pointer(setup, penHit, true, true, null, Board.transform.up, drawing);
                return;
            }
            bool onBoard = false;
            bool measuring = !adjustingMenu && (placement?.SettingCenter == true || corner > 0);
            if (!overMenu && direct)
                onBoard = placement.Hover(setup, out hit);
            else if (!overMenu && measuring)
            {
                hit = setup.Tip;
                if (ToioMRSetup.OnHeadset)
                {
                    var contact = setup.LeftHand is { down: true } ? setup.LeftHand : setup.RightHand;
                    down = contact is { down: true };
                    if (down) hit = contact.Value.tip;
                }
                if (down && placement != null)
                {
                    placement.SetCenter(hit);
                    BuildPanel();
                }
                else if (down) TouchCorner(hit);
            }
            else if (!overMenu && !adjustingMenu && !TableDrawing && !TableMove && setup.HasPointer)
            {
                var plane = new Plane(Board.transform.up, Board.transform.position);
                if (placement != null) onBoard = placement.Point(ray, down, out hit);
                else if (setup.IsAligned && plane.Raycast(ray, out float d))
                {
                    hit = ray.GetPoint(d);
                    onBoard = Board.TryGetTarget(hit, out var dots);
                    if (!setupPage && onBoard && !recorder.IsReplaying)
                    {
                        if (down) Press(hit, dots);
                        if (setup.Held && picked)
                        {
                            // A tap should select the cube without interrupting its route.
                            if (!dragging && Vector3.Distance(destination.position, hit) > .009f)
                            {
                                dragging = true;
                                destination.position = hit;
                                picked.Follow(destination);
                            }
                            if (dragging) destination.position = hit;
                        }
                        if (setup.Held && drawing) AddPoint(dots);
                    }
                }
            }
            if (up)
            {
                if (drawing) EndStroke(true);
                if (dragging && picked) picked.MoveTo(destination.position).Forget();
                picked = null;
                dragging = false;
            }
            bool show = overMenu || onBoard || (setup.HasPointer && measuring);
            ink.Pointer(setup, hit, show, onBoard, placement, overMenu ? panel.TouchNormal : default);
        }

        bool HoverPen(ToioMRSetup.HandContact? hand, ref bool raised, out float height)
        {
            height = 0;
            if (!hand.HasValue)
            {
                raised = false;
                return false;
            }
            var tip = hand.Value.tip;
            height = Board.transform.InverseTransformPoint(tip).y;
            if (height >= LiftHeight) raised = true;
            if (height > .06f) return false;
            if (height < -.015f || !Board.TryGetTarget(tip, out _))
            {
                if (height <= TouchHeight) raised = false;
                return false;
            }
            return raised;
        }

        bool DrawOnTable(out Vector3 hit)
        {
            hit = default;
            if (!drawing)
            {
                // A hand resting on the mat when Draw is selected shouldn't start a stroke.
                bool left = HoverPen(setup.LeftHand, ref leftRaised, out float lh);
                bool right = HoverPen(setup.RightHand, ref rightRaised, out float rh);
                if (!left && !right) return false;
                penLeft = left && (!right || lh < rh);
            }

            // Follow the same fingertip even if the aiming ray goes away or changes hands.
            var hand = penLeft ? setup.LeftHand : setup.RightHand;
            if (!hand.HasValue)
            {
                EndStroke(false);
                return false;
            }
            var tip = hand.Value.tip;
            float height = Board.transform.InverseTransformPoint(tip).y;
            if (drawing && height >= LiftHeight)
            {
                AddPoint(lastContact);
                EndStroke(true);
                return false;
            }
            if (height < -.02f || !Board.TryGetTarget(tip, out var dots))
            {
                EndStroke(false);
                return false;
            }
            if (!drawing && height <= TouchHeight) BeginStroke(dots);
            if (drawing)
            {
                lastContact = dots;
                pen = Vector2.Lerp(pen, dots, 1 - Mathf.Exp(-40 * Time.unscaledDeltaTime));
                AddPoint(pen);
            }
            hit = Board.MatToWorld(drawing ? pen : dots);
            return true;
        }

        void BeginStroke(Vector2 dots)
        {
            drawing = true;
            pen = lastContact = dots;
            stroke.Clear();
            AddPoint(dots);
        }

        void AddPoint(Vector2 dots)
        {
            if (stroke.Count > 0 && Vector2.Distance(dots, stroke[^1]) < 2) return;
            ink.DrawPoint(stroke.Count, dots);
            stroke.Add(dots);
        }

        void EndStroke(bool commit)
        {
            drawing = leftRaised = rightRaised = false;
            // A tap or lost hand must not send the cube to a partial route.
            if (!commit || !stroke.Exists(p => Vector2.Distance(p, stroke[0]) >= 8))
            {
                ink.RestoreRoute();
                return;
            }
            // Keep the live ink fine, but don't make the rover stop at every fingertip sample.
            LineUtility.Simplify(stroke, 2.5f, waypoints);
            route.points = waypoints.ToArray();
            RunPathOrCycle();
        }

        void Press(Vector3 world, Vector2 dots)
        {
            if (tool == Tool.Block)
            {
                int existing = blocks.FindIndex(b => Vector3.Distance(world, b.transform.position) <= b.size.magnitude * .5f);
                if (existing >= 0)
                {
                    Destroy(blocks[existing].gameObject);
                    blocks.RemoveAt(existing);
                }
                else
                {
                    var block = Instantiate(blockPrefab, world, Board.transform.rotation, Board.transform);
                    block.manager = manager;
                    blocks.Add(block);
                }
                return;
            }
            if (tool == Tool.Draw)
            {
                BeginStroke(dots);
                return;
            }
            if (together) { group.MoveTo(world); return; }

            int index = Array.FindIndex(manager.actors, a => a.IsTracked && Vector2.Distance(a.MatPosition, dots) < 19);
            if (index >= 0)
            {
                Select(index);
                destination.position = world;
                picked = Actor;
            }
            else if (Actor.IsTracked) Actor.MoveTo(world).Forget();
        }
    }
}
