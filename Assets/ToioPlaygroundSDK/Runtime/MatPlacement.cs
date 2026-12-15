using UnityEngine;

namespace toio.Playground
{
    // Edit a level, life-size outline independently of the live board and its spatial anchor.
    internal sealed class MatPlacement
    {
        public const float CornerRadius = .045f;
        public const float CubeRadius = .032f;
        const float GrabReach = .08f;
        const float CornerReach = .30f;

        readonly ToioBoard board;
        readonly ToioActor[] actors;
        Pose start;
        Vector3 grab, initialDiagonal, translation;
        bool grabbedLeft;
        float turnAngle;

        public Pose Preview { get; private set; }
        public bool Dragging { get; private set; }
        public int HeldCorner { get; private set; } = -1;
        public int HoveredCorner { get; private set; } = -1;
        public int OppositeCorner => (HeldCorner + 2) % 4;
        public bool Turning { get; private set; }
        public bool SettingCenter { get; set; }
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

        static Quaternion LevelRotation(Transform basis)
        {
            var forward = Vector3.ProjectOnPlane(basis.forward, Vector3.up);
            if (forward.sqrMagnitude < .001f) forward = Vector3.Cross(basis.right, Vector3.up);
            return Quaternion.LookRotation(forward);
        }

        public void BringHere(Transform eye)
        {
            var rotation = LevelRotation(eye);
            Preview = new Pose(eye.position + rotation * new Vector3(0, -.42f, .48f), rotation);
            SettingCenter = CubePinned = false;
            Pivot = Vector3.zero;
        }

        public void SetCenter(Vector3 point)
        {
            Preview = new Pose(point, Preview.rotation);
            SettingCenter = CubePinned = false;
            Pivot = Vector3.zero;
        }

        public void AdjustHeight(float meters)
        {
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
            Dragging = Turning = false;
            HeldCorner = HoveredCorner = -1;
        }

        public bool Grab(ToioMRSetup setup, out Vector3 hit)
        {
            hit = default;
            HoveredCorner = -1;
            if (!Dragging)
            {
                if (setup.LeftHand is { down: true } left && BeginGrab(left.point))
                    grabbedLeft = true;
                else if (setup.RightHand is { down: true } right && BeginGrab(right.point))
                    grabbedLeft = false;
                else return false;
            }

            var hand = grabbedLeft ? setup.LeftHand : setup.RightHand;
            var other = grabbedLeft ? setup.RightHand : setup.LeftHand;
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
                    if (second.down)
                    {
                        // Rebase at the displayed pose, including any lag from smoothing.
                        initialDiagonal = Project(second.point) - hit;
                        if (initialDiagonal.sqrMagnitude < .01f) return true;
                        start = Preview;
                        grab = hit + initialDiagonal * .5f;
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
            if (diagonal.sqrMagnitude < initialDiagonal.sqrMagnitude * .25f)
            {
                Release();
                return false;
            }
            float blend = 1 - Mathf.Exp(-16 * Time.unscaledDeltaTime);
            float angle = Vector3.SignedAngle(initialDiagonal, diagonal, Vector3.up);
            float change = Mathf.DeltaAngle(turnAngle, angle);
            if (Mathf.Abs(change) > .3f) turnAngle += change * blend;
            if (CubePinned)
                Turn(turnAngle);
            else
            {
                // Follow the midpoint and heading only. Hand spacing never scales the mat.
                var offset = hit + diagonal * .5f - grab;
                if (Vector3.Distance(offset, translation) > .001f)
                    translation = Vector3.Lerp(translation, offset, blend);
                var yaw = Quaternion.AngleAxis(turnAngle, Vector3.up);
                Preview = new Pose(grab + translation + yaw * (start.position - grab), yaw * start.rotation);
            }
            return true;
        }

        Vector3 Project(Vector3 point) => new Vector3(point.x, Preview.position.y, point.z);
        Vector3 Local(Vector3 point) => Quaternion.Inverse(Preview.rotation) * (point - Preview.position);

        // Match the clockwise outline indices, starting at the bottom left.
        int Corner(Vector3 local)
        {
            var edge = new Vector2(Mathf.Abs(local.x), Mathf.Abs(local.z)) - board.SizeMeters * .5f;
            if (edge.magnitude > CornerRadius + .01f) return -1;
            return local.x < 0 ? (local.z < 0 ? 0 : 1) : (local.z > 0 ? 2 : 3);
        }

        bool Inside(Vector3 local)
        {
            var half = board.SizeMeters * .5f;
            return Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.z) <= half.y;
        }

        bool BeginGrab(Vector3 point)
        {
            if (!CanGrab(point, out int corner)) return false;
            grab = Project(point);
            HeldCorner = corner;
            if (HeldCorner < 0) PickPivot(Local(grab));
            start = Preview;
            Dragging = true;
            return true;
        }

        public bool Hover(ToioMRSetup setup, out Vector3 hit)
        {
            hit = default;
            HoveredCorner = -1;
            bool found = false;
            if (setup.LeftHand is { pinching: false, fist: false } left && CanGrab(left.point, out int leftCorner))
            {
                hit = Project(left.point);
                HoveredCorner = leftCorner;
                found = true;
            }
            if (HoveredCorner < 0 && setup.RightHand is { pinching: false, fist: false } right && CanGrab(right.point, out int rightCorner))
            {
                hit = Project(right.point);
                HoveredCorner = rightCorner;
                found = true;
            }
            return found;
        }

        bool CanGrab(Vector3 point, out int corner)
        {
            var local = Local(point);
            corner = Corner(local);
            if (local.y < -GrabReach) return false;
            return corner >= 0 ? local.y <= CornerReach : local.y <= GrabReach && Inside(local);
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
                if (!down) return CanGrab(hit, out _);
                if (!BeginGrab(hit)) return false;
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
