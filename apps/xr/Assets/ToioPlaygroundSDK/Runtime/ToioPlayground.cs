using System.Collections.Generic;
using System.IO;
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
        public ToioRecorder recorder;
        public ToioObstacle blockPrefab;
        public Material lineMaterial;
        [Tooltip("Story backend URL. Quest release builds require HTTPS.")]
        public string storyServer = "http://127.0.0.1:3000";
        [Tooltip("Override Story Server for Quest development builds on the same network as your computer.")]
        public string questDevelopmentServer;

        bool setupPage, editingBlocks, wasAligned, wasReplaying, wasRecording;
        int corner;
        Vector3 topLeft;
        readonly List<ToioObstacle> blocks = new();
        PlaygroundPanel panel;
        PlaygroundInk ink;
        MatPlacement placement;
        CubeGesture gesture;
        StoryPlayback manual;
        IStoryControls story;
        StoryControls human;
        DirectedStory directed;
        string feedback;
        float feedbackUntil, nextStatus;
        ToioBoard Board => manager.board;
        bool Playing => setup.IsAligned && !setupPage && !recorder.IsReplaying;

        void Start()
        {
            panel = new PlaygroundPanel(transform, manager.actors, Board);
            ink = new PlaygroundInk(transform, Board, lineMaterial);
            manual = new StoryPlayback(manager);
            gesture = new CubeGesture(Board, manager.actors, Notify, MoveSelection) { Route = new DragRoute() };
            var server = storyServer;
            if (ToioMRSetup.OnHeadset && Debug.isDebugBuild && !string.IsNullOrWhiteSpace(questDevelopmentServer))
            {
                server = questDevelopmentServer;
                Debug.Log($"Quest story server {server}");
            }
            story = human = new StoryControls(manager, server, panel, ink, BuildPanel, Notify);
            directed = new DirectedStory(manager, server, panel, ink, BuildPanel, Notify);
            setupPage = !setup.IsAligned;
            UpdateBoardVisibility();
            foreach (var actor in manager.actors)
            {
                ink.MarkActor(actor);
                actor.onDisconnected.AddListener(() =>
                {
                    if (gesture.Selected.Remove(actor)) gesture.Cancel();
                });
                actor.onLifted.AddListener(() => Notify(actor.role + " lifted"));
                actor.onArrived.AddListener(() => Notify(actor.role + " arrived"));
            }
            BuildPanel();
        }

        void MoveSelection(Vector2 _)
        {
            if (!manual.BeginDrag(gesture, out var error)) Notify(error);
        }

        void Notify(string message)
        {
            feedback = message;
            feedbackUntil = message == null ? 0 : Time.unscaledTime + 2;
        }

        void BuildPanel()
        {
            wasRecording = recorder.IsRecording;
            if (!Playing) editingBlocks = false;
            if (!Playing && story.Open) story.Close();
            if (!Playing || editingBlocks) gesture.Cancel();
            panel.Reset(directed.Open || human.Reading);
            if (placement is { SettingCenter: true })
            {
                panel.Section("01     PICK UP THE PIN");
                panel.Note("Reach for the gold handle in front of you. Pinch when it turns white.");
                panel.Section("02     PLACE THE TIP");
                panel.Note("Move the tip to the center of your mat. Release to set the position and height.");
                panel.Row(("Cancel pin", ToggleCenter, default));
            }
            else if (placement != null)
            {
                panel.Section("01     MOVE THE MAT");
                panel.Note(ToioMRSetup.OnHeadset
                    ? "Pinch a gold handle to slide. Make a loose claw over the mat and twist to turn."
                    : "Drag inside to move. Drag a gold corner to rotate. The arrow marks the top edge.");
                if (ToioMRSetup.OnHeadset)
                {
                    panel.Row(("Center pin", ToggleCenter, default),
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
                panel.Row(("Move mat", BeginPlacement, Mint));
                panel.Row(("Touch two corners", BeginManual, corner > 0 ? Amber : default));
                if (ToioMRSetup.OnHeadset)
                {
                    panel.Row(("Scan board QR", () => { corner = 0; setup.ScanQr?.Invoke(); }, default));
                    panel.Section("02     SAVED POSITION");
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
            else if (story.Open) story.Build();
            else
            {
                panel.Section("01     CUBES");
                panel.Row(("Connect", Connect, default), ("Deselect", gesture.Deselect, default));
                panel.Row(("Slower", () => ChangeSpeed(-ToioManager.SpeedStep), default),
                    ($"Speed {manager.DriveSpeed}", null, Mint),
                    ("Faster", () => ChangeSpeed(ToioManager.SpeedStep), default));
                panel.Section("02     BOARD");
                panel.Row((editingBlocks ? "Done editing" : "Edit blocks", () =>
                {
                    editingBlocks = !editingBlocks;
                    BuildPanel();
                }, editingBlocks ? Mint : default), ("Clear blocks", ClearBlocks, default));
                panel.Row(("Align board", () => { Stop(); setupPage = true; setup.Status = ""; BuildPanel(); }, default),
                    ("Stop all", Stop, Amber));
                panel.Section("03     STORY & SESSION");
                panel.Row(("Human-led", () => OpenStory(human), Mint), ("LLM-led", () => OpenStory(directed), Mint));
                panel.Row((recorder.IsRecording ? "Save" : "Record", Record, recorder.IsRecording ? Amber : default),
                    (recorder.IsReplaying ? "End replay" : "Replay", Replay, recorder.IsReplaying ? Mint : default));
            }
            nextStatus = 0;
        }

        void OpenStory(IStoryControls mode)
        {
            if (!Playing) { Notify("Finish replay before starting a story."); return; }
            if (mode == human && manager.actors.Length == 0) { Notify("Assign a cube to teach a movement."); return; }
            Stop();
            editingBlocks = false;
            feedbackUntil = 0;
            story = mode;
            story.Enter(gesture);
            gesture.Deselect();
        }

        void ChangeSpeed(int step)
        {
            int before = manager.DriveSpeed;
            // The last step is 110 to 115. Slower should return to 110.
            int remainder = before % ToioManager.SpeedStep;
            manager.DriveSpeed += step < 0 && remainder != 0 ? -remainder : step;
            if (manager.DriveSpeed != before) BuildPanel();
            else Notify(step < 0 ? "Already at minimum speed." : "Already at maximum speed.");
        }

        void ToggleCenter()
        {
            placement.ToggleCenter(setup.ViewCamera.transform);
            BuildPanel();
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

        void ClearBlocks()
        {
            foreach (var block in blocks) Destroy(block.gameObject);
            blocks.Clear();
        }

        void ToggleBlock(Vector3 world)
        {
            int existing = blocks.FindIndex(b => Vector3.Distance(world, b.transform.position) <= b.size.magnitude * .5f);
            if (existing >= 0)
            {
                Destroy(blocks[existing].gameObject);
                blocks.RemoveAt(existing);
                return;
            }
            var block = Instantiate(blockPrefab, world, Board.transform.rotation, Board.transform);
            block.manager = manager;
            blocks.Add(block);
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
            if (Vector3.ProjectOnPlane(tip - topLeft, Vector3.up).magnitude < Board.SizeMeters.x * .5f)
            {
                Notify("Too close together. Try the top right corner again.");
                return;
            }
            setup.Align(topLeft, tip);
            setup.Status = "Check the outline at all four corners.";
            corner = 0;
            BuildPanel();
        }

        void Stop()
        {
            manual?.Stop();
            placement?.Release();
            gesture?.Cancel();
            panel?.CancelInteraction();
            if (story?.Open == true)
            {
                story.Stop(story == directed ? "Stopped. Retry when ready." : "Stopped. Prepare again when ready.");
                BuildPanel();
            }
            manager.StopAll();
        }

        void OnApplicationPause(bool paused) { if (paused && manager) Stop(); }
        void OnApplicationFocus(bool focused) { if (!focused && (story?.Open == true || manual?.Active == true)) Stop(); }
        void OnEnable() { if (panel != null) BuildPanel(); }
        void OnDisable() { manual?.Stop(); if (story?.Open == true) story.Close(); }

        void LateUpdate()
        {
            if (wasAligned != setup.IsAligned || wasReplaying != recorder.IsReplaying || wasRecording != recorder.IsRecording)
            {
                wasReplaying = recorder.IsReplaying;
                UpdateBoardVisibility();
                BuildPanel();
            }
            if (!ToioMRSetup.OnHeadset && Keyboard.current?.spaceKey.wasPressedThisFrame == true) Stop();
            panel.Place(setup);
            if (story.Open) story.Tick();
            else if (manual.Active)
            {
                if (!Playing) manual.Stop();
                else if (manual.Tick(out string error)) manual.FinishDrag();
                else if (error != null) Notify(error);
            }
            ProcessPointer();
            setup.TeachingGestures = human.Selection is { LassoOnly: false };
            setup.SweepUsesLeftHand = story.Selection?.SweepUsesLeftHand;
            ink.Destination(story.Selection ?? gesture, Playing && (!story.Open || story.Selection != null),
                directed.Open ? directed.Playback : manual);
            if (Time.unscaledTime >= nextStatus)
            {
                nextStatus = Time.unscaledTime + .1f;
                string status = recorder.IsReplaying ? "Playback   /   motors disconnected" : manager.Status;
                if (human.Open) status = "Human-led   /   " + status;
                if (recorder.IsRecording) status = "Recording   /   " + status;
                panel.SetText(directed.Open ? directed.CueTitle : status, Hint(),
                    feedbackUntil > Time.unscaledTime ? feedback : null, Board);
            }
        }

        string Hint()
        {
            if (placement != null)
            {
                if (placement.SettingCenter) return placement.HoldingPin
                    ? "Place the pin tip at the mat center. Open your fingers to drop it."
                    : "Pinch the top of the pin and carry it to the center of the mat.";
                if (placement.Dialing) return "Twist around the white ring. Open your hand to finish.";
                if (ToioMRSetup.OnHeadset && placement.HeldCorner >= 0)
                {
                    if (!placement.Turning) return placement.CubePinned
                        ? "Pivot pinned. Pinch the opposite handle with your other hand to turn."
                        : "Slide to move. Pinch the opposite handle with your other hand to turn.";
                    return placement.CubePinned ? "Turn around the white ring. Release either pinch to finish."
                        : "Move or turn both hands. Release either pinch to finish.";
                }
                if (placement.CubePinned) return "Turn around the white ring. Drag empty space to reset the pivot.";
                return ToioMRSetup.OnHeadset
                    ? "Reach for a handle above the table. Pinch when it turns white."
                    : "Drag with the left mouse button. The white ring marks the rotation center.";
            }
            if (setupPage)
            {
                if (corner > 0)
                {
                    if (corner == 2 && feedbackUntil > Time.unscaledTime) return feedback;
                    string side = corner == 1 ? "left" : "right";
                    return ToioMRSetup.OnHeadset ? $"Touch the top {side} corner with your index fingertip, then pinch."
                        : $"Click the top {side} corner of the mat.";
                }
                if (!string.IsNullOrEmpty(setup.Status)) return setup.Status;
                return ToioMRSetup.OnHeadset ? "Tap or point and pinch to choose an alignment method."
                    : "Choose an alignment method for your Position ID mat.";
            }
            if (recorder.IsReplaying) return "Showing recorded poses. Connect again after replay.";
            if (story.Open) return !story.Capturing && feedbackUntil > Time.unscaledTime ? feedback : story.Hint();
            if (editingBlocks) return "Select a spot to add a block or an existing block to remove it.";
            if (gesture.Dragging && gesture.Blocked) return "No clear route for the selection. Aim for another spot.";
            if (gesture.Dragging && gesture.HasDrag && gesture.Route.Offset != gesture.Offset)
                return "Target adjusted to make room. Check the rings before releasing.";
            if (gesture.Dragging) return ToioMRSetup.OnHeadset
                ? "Open your hand to move. A red target cancels the whole move."
                : "Release to move. A red target cancels the whole move.";
            if (gesture.Active) return "Trace a loop. Release to select the highlighted cubes.";
            if (feedbackUntil > Time.unscaledTime) return feedback;
            if (!ToioMRSetup.OnHeadset) return "Left-drag a loop to select cubes. Right-drag to move the selection.";
            return gesture.Selected.Count == 0
                ? "Pinch above the mat and trace a loop. Release to select the cubes inside."
                : $"{gesture.Selected.Count} selected. Make a fist and drag. Open to move.";
        }

        void ProcessPointer()
        {
            // A gesture stays with its original target even if the ray crosses another surface.
            bool headset = ToioMRSetup.OnHeadset;
            Vector3 hit = default;
            if (!headset && !setup.Held) placement?.Release();
            // The free hand or a left click can stop a directed drag. Hovering
            // over the panel must not swallow the right mouse button release.
            bool allowMenu = !story.Capturing || directed.Capturing && (headset || setup.Pressed);
            bool overMenu = !gesture.Active && allowMenu && placement?.Dragging != true && placement?.HoldingPin != true &&
                panel.Point(setup, placement, out hit, directed.Selection?.ActiveLeftHand);
            bool usingMenu = overMenu && panel.Engaged;
            if (story.Open && !panel.Visible)
            {
                story.Close();
                BuildPanel();
            }
            // Let both hands arm above the mat. A resting hand must not steal a menu hover.
            bool pinch = setup.LeftHand?.down == true || setup.RightHand?.down == true;
            if (story.Open && !usingMenu && (!overMenu || headset) && story.Point(setup, out var storyHit)
                && (!overMenu || story.Capturing || pinch))
            {
                // Keep the free fingertip armed as it approaches the Stop button.
                if (overMenu && !directed.Capturing) panel.CancelInteraction();
                ink.Pointer(setup, storyHit, true, true, null, Board.transform.up, story.Capturing);
                return;
            }
            // An idle aiming ray can cross the menu while the other hand works on the mat.
            if (headset && !usingMenu)
            {
                if (placement is { SettingCenter: true } && placement.UpdatePin(setup, out var pin) &&
                    (!overMenu || placement.HoldingPin))
                {
                    if (overMenu) panel.CancelInteraction();
                    if (!placement.SettingCenter) BuildPanel();
                    ink.Pointer(setup, pin, true, true, placement, active: placement.HoldingPin);
                    return;
                }
                if (placement is { SettingCenter: false } &&
                    (placement.Grab(setup, out var grab) || placement.Hover(setup, out grab)) &&
                    (!overMenu || placement.Dragging))
                {
                    if (overMenu) panel.CancelInteraction();
                    ink.Pointer(setup, grab, true, true, placement, active: placement.Dragging);
                    return;
                }
                if (Playing && !story.Open && !editingBlocks && gesture.Update(setup, out var point))
                {
                    if (overMenu) panel.CancelInteraction();
                    ink.Pointer(setup, point, gesture.Active, true, null, Board.transform.up, gesture.Active);
                    return;
                }
            }
            if (corner > 0 && !usingMenu && (!overMenu || pinch))
            {
                Measure();
                return;
            }
            if (overMenu)
            {
                if (panel.Engaged)
                {
                    placement?.Release();
                    gesture.Cancel();
                    story.Selection?.Cancel();
                }
                if (!panel.Visible && editingBlocks)
                {
                    editingBlocks = false;
                    BuildPanel();
                }
                ink.Pointer(setup, hit, true, false, placement, panel.TouchNormal, panel.Engaged, panel.OtherAim);
                return;
            }

            if (placement != null)
            {
                bool overMat = !headset && setup.HasPointer && placement.Point(setup.Pointer, setup.Pressed, out hit);
                ink.Pointer(setup, hit, overMat, overMat, placement, active: placement.Dragging);
                return;
            }

            if (Playing && !story.Open && !editingBlocks)
            {
                if (headset)
                {
                    bool visible = gesture.Hover(setup, out hit);
                    ink.Pointer(setup, hit, visible, true, null, visible ? Board.transform.up : default);
                    return;
                }
                if (!setup.HasPointer) gesture.Cancel();
                else if (gesture.Active || gesture.NearMat(setup.Tip))
                {
                    var right = Mouse.current.rightButton;
                    if (gesture.Active || setup.Pressed || right.wasPressedThisFrame)
                        gesture.UpdateDesktop(setup.Tip, setup.Held, right.isPressed);
                    ink.Pointer(setup, setup.Tip, true, true, null, active: gesture.Active);
                    return;
                }
            }

            bool overBlockArea = false;
            if (Playing && editingBlocks && setup.HasPointer)
            {
                var plane = new Plane(Board.transform.up, Board.transform.position);
                if (plane.Raycast(setup.Pointer, out float distance))
                {
                    hit = setup.Pointer.GetPoint(distance);
                    overBlockArea = Board.TryGetTarget(hit, out _);
                    if (overBlockArea && setup.Pressed) ToggleBlock(hit);
                }
            }
            ink.Pointer(setup, hit, overBlockArea, true, null, active: setup.Held);
        }

        void Measure()
        {
            var hit = setup.Tip;
            bool down = setup.Pressed;
            if (ToioMRSetup.OnHeadset)
            {
                var hand = setup.PointerLeft ? setup.LeftHand : setup.RightHand;
                var other = setup.PointerLeft ? setup.RightHand : setup.LeftHand;
                if (!hand.HasValue || other is { down: true }) hand = other;
                if (!hand.HasValue)
                {
                    ink.Pointer(setup, default, false, false, placement);
                    return;
                }
                down = hand.Value.down;
                hit = hand.Value.tip;
            }
            if (down) TouchCorner(hit);
            ink.Pointer(setup, hit, ToioMRSetup.OnHeadset || setup.HasPointer, false, placement, Vector3.up, down);
        }
    }
}
