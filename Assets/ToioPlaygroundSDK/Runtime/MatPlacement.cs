using UnityEngine;

namespace toio.Playground
{
    // Edit a level, life-size outline independently of the live board and its spatial anchor.
    internal sealed class MatPlacement
    {
        public const float CornerRadius = .045f;
        public const float CubeRadius = .032f;
        const float GrabReach = .08f;

        readonly ToioBoard board;
        readonly ToioActor[] actors;
        Pose start;
        Vector3 grab;
        bool grabbedLeft;
        float turnAngle;

        public Pose Preview { get; private set; }
        public bool Dragging { get; private set; }
        public int HeldCorner { get; private set; } = -1;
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
            HeldCorner = -1;
        }

        public bool Grab(ToioMRSetup setup, out Vector3 hit)
        {
            hit = default;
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
            if (HeldCorner < 0)
            {
                var target = start.position + (hit - grab);
                if (Vector3.Distance(target, Preview.position) > .001f)
                {
                    var position = Vector3.Lerp(Preview.position, target, 1 - Mathf.Exp(-25 * Time.unscaledDeltaTime));
                    Preview = new Pose(position, start.rotation);
                }
                return true;
            }

            // Holding one corner reserves it without moving the outline or changing the pivot.
            if (!Turning)
            {
                if (other is not { down: true } second || !Near(second.point) ||
                    Corner(Local(second.point)) != OppositeCorner || Corner(Local(hit)) != HeldCorner)
                    return true;
                grab = Project(second.point) - hit;
                turnAngle = 0;
                Turning = true;
            }

            var diagonal = Project(other.Value.point) - hit;
            if (diagonal.sqrMagnitude < grab.sqrMagnitude * .25f)
            {
                Release();
                return false;
            }
            float angle = Vector3.SignedAngle(grab, diagonal, Vector3.up);
            float change = Mathf.DeltaAngle(turnAngle, angle);
            if (Mathf.Abs(change) > .3f)
            {
                turnAngle += change * (1 - Mathf.Exp(-16 * Time.unscaledDeltaTime));
                Turn(turnAngle);
            }
            return true;
        }

        Vector3 Project(Vector3 point) => new Vector3(point.x, Preview.position.y, point.z);
        bool Near(Vector3 point) => Mathf.Abs(point.y - Preview.position.y) <= GrabReach;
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
            if (!Near(point)) return false;
            grab = Project(point);
            var local = Local(grab);
            HeldCorner = Corner(local);
            if (HeldCorner < 0 && !Inside(local)) return false;
            if (HeldCorner < 0) PickPivot(local);
            start = Preview;
            Dragging = true;
            return true;
        }

        public bool Hover(ToioMRSetup setup, out Vector3 hit)
        {
            hit = default;
            if (setup.LeftHand is { pinching: false } left && CanGrab(left.point))
                hit = Project(left.point);
            else if (setup.RightHand is { pinching: false } right && CanGrab(right.point))
                hit = Project(right.point);
            else return false;
            return true;
        }

        bool CanGrab(Vector3 point) => Near(point) && (Inside(Local(point)) || Corner(Local(point)) >= 0);

        // Desktop uses a single mouse for both gestures.
        public bool Point(Ray ray, bool down, out Vector3 hit)
        {
            hit = default;
            var plane = new Plane(Vector3.up, Preview.position);
            if (!plane.Raycast(ray, out float distance) || distance > 3f) return false;
            hit = ray.GetPoint(distance);
            if (!Dragging)
            {
                if (!down) return CanGrab(hit);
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
