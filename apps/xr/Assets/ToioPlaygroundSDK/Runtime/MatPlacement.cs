using UnityEngine;

namespace toio.Playground
{
    // Edit a level, life-size outline independently of the live board and its spatial anchor.
    internal sealed class MatPlacement
    {
        public const float CornerRadius = .045f;
        public const float CubeRadius = .032f;
        const float GrabReach = .08f;
        public const float HandleHeight = .145f;
        const float HandleReach = .105f;
        const float PinReach = .085f;
        const float PinchMargin = .035f;

        struct PinchWindow
        {
            public int corner;
            public float until;
        }

        PinchWindow leftWindow, rightWindow;
        int lastGrabFrame;

        readonly ToioBoard board;
        readonly ToioActor[] actors;
        Pose start;
        Vector3 grab, turnAxis, translation, pinOrigin;
        bool grabbedLeft;
        float turnAngle;
        float pinOpenSince;

        public Pose Preview { get; private set; }
        public bool Dragging { get; private set; }
        public int HeldCorner { get; private set; } = -1;
        public int HoveredCorner { get; private set; } = -1;
        int secondHover = -1;
        public bool IsHovered(int corner) => corner == HoveredCorner || corner == secondHover;
        public int OppositeCorner => (HeldCorner + 2) % 4;
        public bool Turning { get; private set; }
        public bool Dialing => Turning && HeldCorner < 0;
        public bool SettingCenter { get; private set; }
        public bool HoldingPin { get; private set; }
        public Vector3 PinTip { get; private set; }
        Vector3 PinGrip => PinTip + Vector3.up * HandleHeight;
        public Vector3 Pivot { get; private set; }
        public bool CubePinned { get; private set; }

        public MatPlacement(ToioMRSetup setup, ToioActor[] actors)
        {
            board = setup.board;
            this.actors = actors;
            if (setup.IsAligned)
                Preview = new Pose(board.transform.position, LevelRotation(board.transform));
            else
                BringHere(setup.ViewCamera.transform);
        }

        internal static Quaternion LevelRotation(Transform basis)
        {
            var forward = Vector3.ProjectOnPlane(basis.forward, Vector3.up);
            if (forward.sqrMagnitude < .001f) forward = Vector3.Cross(basis.right, Vector3.up);
            return Quaternion.LookRotation(forward);
        }

        public void BringHere(Transform eye)
        {
            Release();
            var rotation = LevelRotation(eye);
            Preview = new Pose(eye.position + rotation * new Vector3(0, -.42f, .48f), rotation);
            SettingCenter = CubePinned = false;
            Pivot = Vector3.zero;
        }

        public void ToggleCenter(Transform eye)
        {
            Release();
            SettingCenter = !SettingCenter;
            if (!SettingCenter) return;

            // Stage the grip within reach even when the last alignment is across the room.
            var grip = eye.position + LevelRotation(eye) * new Vector3(0, -.18f, .42f);
            PinTip = pinOrigin = grip - Vector3.up * HandleHeight;
        }

        public bool PinNear(ToioMRSetup.HandContact? hand) =>
            SettingCenter && hand is { fist: false } contact &&
            Vector3.Distance(contact.point, PinGrip) <= PinReach;

        public bool UpdatePin(ToioMRSetup setup, out Vector3 hit)
        {
            hit = default;
            if (!SettingCenter) return false;
            if (!HoldingPin)
            {
                hit = PinGrip;
                bool left = PinNear(setup.LeftHand);
                bool right = PinNear(setup.RightHand);
                grabbedLeft = left && setup.LeftHand is { down: true };
                bool grabbedRight = right && setup.RightHand is { down: true };
                if (!grabbedLeft && !grabbedRight)
                    return (left && setup.LeftHand is { pinching: false }) ||
                           (right && setup.RightHand is { pinching: false });

                grab = (grabbedLeft ? setup.LeftHand : setup.RightHand).Value.point;
                pinOpenSince = -1f;
                HoldingPin = true;
                return true;
            }

            if ((grabbedLeft ? setup.LeftHand : setup.RightHand) is not { fist: false } hand)
            {
                Release();
                return false;
            }
            if (hand.pinching)
            {
                pinOpenSince = -1f;
                PinTip = pinOrigin + (hand.point - grab);
            }
            else if (pinOpenSince < 0) pinOpenSince = Time.unscaledTime;
            hit = PinGrip;
            if (hand.pinching || Time.unscaledTime - pinOpenSince < .05f) return true;

            // Opening the fingers shifts their midpoint. Drop at the last displayed tip.
            hit = PinTip;
            Preview = new Pose(PinTip, Preview.rotation);
            HoldingPin = SettingCenter = CubePinned = false;
            Pivot = Vector3.zero;
            return true;
        }

        public void AdjustHeight(float meters)
        {
            Release();
            SettingCenter = false;
            Preview = new Pose(Preview.position + Vector3.up * meters, Preview.rotation);
        }

        public bool TryCubePoint(ToioActor actor, out Vector3 local)
        {
            local = default;
            if (!actor.IsConnected || !actor.IsTracked) return false;
            local = board.MatToLocal(actor.MatPosition);
            var half = board.SizeMeters * .5f;
            return Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.z) <= half.y;
        }

        public void Release()
        {
            if (HoldingPin) PinTip = pinOrigin;
            HoldingPin = false;
            leftWindow = rightWindow = default;
            Dragging = Turning = false;
            HeldCorner = HoveredCorner = secondHover = -1;
        }

        // A hand reaching for a handle can also cast an aiming ray through the menu.
        public bool NearHandle(ToioMRSetup.HandContact? contact) =>
            !SettingCenter && contact is { fist: false } hand &&
            Corner(Local(hand.point), hand.down ? PinchMargin : 0) >= 0;

        // Quest reports down only after a tracked open hand. Allow a near miss to
        // settle into that same handle, never a held pinch arriving from elsewhere.
        bool TryPinch(ToioMRSetup.HandContact? contact, ref PinchWindow window, out int corner)
        {
            corner = -1;
            if (contact is not { pinching: true } hand)
            {
                window = default;
                return false;
            }
            if (hand.down)
            {
                window = default;
                if (CanGrab(hand.point, out corner)) return true;
                int nearby = Corner(Local(hand.point), PinchMargin);
                if (nearby >= 0)
                    window = new PinchWindow { corner = nearby, until = Time.unscaledTime + .15f };
                return false;
            }
            if (window.until <= Time.unscaledTime || !CanGrab(hand.point, out corner) || corner != window.corner)
                return false;
            window = default;
            return true;
        }

        bool StartsDial(ToioMRSetup.HandContact? contact)
        {
            if (contact is not { clawDown: true } hand) return false;
            var local = Local(hand.palm);
            return local.y >= -.025f && local.y <= .18f && Inside(local);
        }

        public bool Grab(ToioMRSetup setup, out Vector3 hit)
        {
            hit = default;
            if (SettingCenter) return false;
            HoveredCorner = secondHover = -1;
            // Menu interaction and pin placement can skip Grab entirely.
            if (lastGrabFrame != Time.frameCount - 1) leftWindow = rightWindow = default;
            lastGrabFrame = Time.frameCount;
            bool left = TryPinch(setup.LeftHand, ref leftWindow, out int leftCorner);
            bool right = TryPinch(setup.RightHand, ref rightWindow, out int rightCorner);
            if (!Dragging && !left && !right)
            {
                grabbedLeft = StartsDial(setup.LeftHand);
                if (!grabbedLeft && !StartsDial(setup.RightHand)) return false;
                start = Preview;
                turnAxis = Vector3.ProjectOnPlane((grabbedLeft ? setup.LeftHand : setup.RightHand).Value.palmForward, Vector3.up);
                turnAngle = 0;
                Dragging = Turning = true;
            }
            else if (!Dragging)
            {
                grabbedLeft = left && (leftCorner >= 0 || !right || rightCorner < 0);
                BeginGrab((grabbedLeft ? setup.LeftHand : setup.RightHand).Value.point,
                          grabbedLeft ? leftCorner : rightCorner);
            }

            var hand = grabbedLeft ? setup.LeftHand : setup.RightHand;
            var other = grabbedLeft ? setup.RightHand : setup.LeftHand;
            if (Dialing)
            {
                if (hand is not { claw: true } grip)
                {
                    Release();
                    return false;
                }
                hit = Project(grip.palm);
                // Translation of the wrist must not shift the center or the pinned cube.
                FollowTurn(Vector3.ProjectOnPlane(grip.palmForward, Vector3.up));
                Turn(turnAngle);
                return true;
            }
            if (hand?.pinching != true || (Turning && other?.pinching != true))
            {
                Release();
                return false;
            }

            hit = Project(hand.Value.point);
            if (!Turning)
            {
                if (HeldCorner >= 0 && other is { } second && CanGrab(second.point, out int corner)
                    && corner == OppositeCorner)
                {
                    if (!second.pinching && !second.fist) HoveredCorner = corner;
                    if (grabbedLeft ? right : left)
                    {
                        // Rebase at the displayed pose, including any lag from smoothing.
                        turnAxis = Project(second.point) - hit;
                        if (turnAxis.sqrMagnitude < .01f) return true;
                        start = Preview;
                        grab = hit + turnAxis * .5f;
                        translation = Vector3.zero;
                        turnAngle = 0;
                        Turning = true;
                        return true;
                    }
                }

                // Reaching for the opposite corner must not slide a pinned cube out of alignment.
                if (CubePinned && HeldCorner >= 0) return true;
                var target = start.position + (hit - grab);
                if (Vector3.Distance(target, Preview.position) > .001f)
                {
                    var position = Vector3.Lerp(Preview.position, target, 1 - Mathf.Exp(-25 * Time.unscaledDeltaTime));
                    Preview = new Pose(position, start.rotation);
                }
                return true;
            }

            var diagonal = Project(other.Value.point) - hit;
            if (diagonal.sqrMagnitude < turnAxis.sqrMagnitude * .25f)
            {
                Release();
                return false;
            }
            FollowTurn(diagonal);
            if (CubePinned)
                Turn(turnAngle);
            else
            {
                // Follow the midpoint and heading only. Hand spacing never scales the mat.
                var offset = hit + diagonal * .5f - grab;
                if (Vector3.Distance(offset, translation) > .001f)
                    translation = Vector3.Lerp(translation, offset, TurnBlend);
                var yaw = Quaternion.AngleAxis(turnAngle, Vector3.up);
                Preview = new Pose(grab + translation + yaw * (start.position - grab), yaw * start.rotation);
            }
            return true;
        }

        static float TurnBlend => 1 - Mathf.Exp(-16 * Time.unscaledDeltaTime);

        void FollowTurn(Vector3 axis)
        {
            float angle = Vector3.SignedAngle(turnAxis, axis, Vector3.up);
            float change = Mathf.DeltaAngle(turnAngle, angle);
            if (Mathf.Abs(change) > .3f) turnAngle += change * TurnBlend;
        }

        Vector3 Project(Vector3 point) => new Vector3(point.x, Preview.position.y, point.z);
        Vector3 Local(Vector3 point) => Quaternion.Inverse(Preview.rotation) * (point - Preview.position);

        // Match the clockwise outline indices, starting at the bottom left.
        int Corner(Vector3 local, float margin = 0)
        {
            var half = board.SizeMeters * .5f;
            var edge = new Vector2(Mathf.Abs(local.x), Mathf.Abs(local.z)) - half;
            if (ToioMRSetup.OnHeadset && local.y > GrabReach)
            {
                // Leave a gap between adjacent handles, including on narrow mats.
                float shortHalf = Mathf.Min(half.x, half.y);
                float radius = Mathf.Min(HandleReach, shortHalf * .8f);
                float reach = Mathf.Min(radius + margin, shortHalf * .95f);
                float dy = Mathf.Max(0, local.y - HandleHeight - .055f);
                if (edge.sqrMagnitude + dy * dy > reach * reach) return -1;
            }
            // Keep the footprint small at cube height so the guide rings remain grabbable.
            else if (Mathf.Abs(local.y) > GrabReach || edge.magnitude > CornerRadius + .01f) return -1;
            return local.x < 0 ? (local.z < 0 ? 0 : 1) : (local.z > 0 ? 2 : 3);
        }

        bool Inside(Vector3 local)
        {
            var half = board.SizeMeters * .5f;
            return Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.z) <= half.y;
        }

        void BeginGrab(Vector3 point, int corner)
        {
            grab = Project(point);
            HeldCorner = corner;
            if (HeldCorner < 0) PickPivot(Local(grab));
            start = Preview;
            Dragging = true;
        }

        public bool Hover(ToioMRSetup setup, out Vector3 hit)
        {
            hit = default;
            if (SettingCenter) return false;
            HoveredCorner = secondHover = -1;
            bool found = false;
            if (setup.LeftHand is { pinching: false, fist: false } left && CanGrab(left.point, out int leftCorner))
            {
                hit = Project(left.point);
                HoveredCorner = leftCorner;
                found = true;
            }
            if (setup.RightHand is { pinching: false, fist: false } right && CanGrab(right.point, out int rightCorner))
            {
                if (HoveredCorner >= 0)
                    secondHover = rightCorner;
                else
                {
                    hit = Project(right.point);
                    HoveredCorner = rightCorner;
                }
                found = true;
            }
            return found;
        }

        bool CanGrab(Vector3 point, out int corner)
        {
            var local = Local(point);
            corner = Corner(local);
            return corner >= 0 || (Mathf.Abs(local.y) <= GrabReach && Inside(local));
        }

        // Desktop uses a single mouse for both gestures.
        public bool Point(Ray ray, bool down, out Vector3 hit)
        {
            hit = default;
            var plane = new Plane(Vector3.up, Preview.position);
            if (!plane.Raycast(ray, out float distance) || distance > 3f) return false;
            hit = ray.GetPoint(distance);
            if (!Dragging)
            {
                if (!CanGrab(hit, out int corner)) return false;
                if (!down) return true;
                BeginGrab(hit, corner);
                Turning = HeldCorner >= 0;
            }

            if (Turning)
            {
                var fixedPoint = start.position + start.rotation * Pivot;
                var from = grab - fixedPoint;
                var to = hit - fixedPoint;
                if (from.sqrMagnitude < .0009f || to.sqrMagnitude < .0009f) return true;
                Turn(Vector3.SignedAngle(from, to, Vector3.up));
            }
            else
                Preview = new Pose(start.position + (hit - grab), start.rotation);
            return true;
        }

        void Turn(float angle)
        {
            var fixedPoint = start.position + start.rotation * Pivot;
            var rotation = Quaternion.AngleAxis(angle, Vector3.up) * start.rotation;
            Preview = new Pose(fixedPoint - rotation * Pivot, rotation);
        }

        void PickPivot(Vector3 local)
        {
            // Remember the measured mat point so the same cube can be moved to a second spot.
            Pivot = Vector3.zero;
            CubePinned = false;
            float nearest = CubeRadius + .006f;
            foreach (var actor in actors)
            {
                if (!TryCubePoint(actor, out var point)) continue;
                float distance = Vector3.Distance(local, point);
                if (distance > nearest) continue;
                Pivot = point;
                CubePinned = true;
                nearest = distance;
            }
        }
    }
}
