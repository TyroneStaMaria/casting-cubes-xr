using UnityEngine;

namespace toio.Playground
{
    // Edit a level, life-size outline independently of the live board and its spatial anchor.
    internal sealed class MatPlacement
    {
        public const float CornerRadius = .020f;
        public const float CubeRadius = .024f;
        const float GrabReach = .06f;

        readonly ToioBoard board;
        readonly ToioActor[] actors;
        Pose start;
        Vector3 grab;
        bool turning, grabbedLeft;

        public Pose Preview { get; private set; }
        public bool Dragging { get; private set; }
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

        public void Release() => Dragging = false;

        public bool Grab(ToioMRSetup setup, out Vector3 hit)
        {
            hit = default;
            if (Dragging)
            {
                var hand = grabbedLeft ? setup.LeftHand : setup.RightHand;
                if (hand?.pinching != true)
                {
                    Release();
                    return false;
                }
                return Contact(hand.Value.point, true, out hit);
            }

            if (setup.LeftHand is { down: true } left && Contact(left.point, true, out hit))
            {
                grabbedLeft = true;
                return true;
            }
            if (setup.RightHand is { down: true } right && Contact(right.point, true, out hit))
            {
                grabbedLeft = false;
                return true;
            }
            return false;
        }

        public bool Hover(ToioMRSetup setup, out Vector3 hit)
        {
            hit = default;
            return (setup.LeftHand is { pinching: false } left && Contact(left.point, false, out hit))
                || (setup.RightHand is { pinching: false } right && Contact(right.point, false, out hit));
        }

        bool Contact(Vector3 point, bool down, out Vector3 hit)
        {
            // Only the initial grab needs to be close. Lifting the fingers shouldn't change height.
            hit = point;
            hit.y = Preview.position.y;
            if (!Dragging && Mathf.Abs(point.y - hit.y) > GrabReach) return false;
            return Drag(hit, down);
        }

        public bool Point(Ray ray, bool down, out Vector3 hit)
        {
            hit = default;
            var plane = new Plane(Vector3.up, Preview.position);
            if (!plane.Raycast(ray, out float distance) || distance > 3f) return false;
            hit = ray.GetPoint(distance);
            return Drag(hit, down);
        }

        bool Drag(Vector3 hit, bool down)
        {
            if (!Dragging)
            {
                var local = Quaternion.Inverse(Preview.rotation) * (hit - Preview.position);
                var edge = new Vector2(Mathf.Abs(local.x), Mathf.Abs(local.z)) - board.SizeMeters * .5f;
                bool corner = edge.magnitude <= CornerRadius + .009f;
                if (!corner && (edge.x > 0 || edge.y > 0)) return false;
                if (!down) return true;
                Dragging = true;
                turning = corner;
                start = Preview;
                grab = hit;
                if (!turning) PickPivot(local);
            }

            if (turning)
            {
                var fixedPoint = start.position + start.rotation * Pivot;
                var from = grab - fixedPoint;
                var to = hit - fixedPoint;
                if (from.sqrMagnitude < .0009f || to.sqrMagnitude < .0009f) return true;
                var angle = Vector3.SignedAngle(from, to, Vector3.up);
                var rotation = Quaternion.AngleAxis(angle, Vector3.up) * start.rotation;
                Preview = new Pose(fixedPoint - rotation * Pivot, rotation);
            }
            else
                Preview = new Pose(start.position + (hit - grab), start.rotation);
            return true;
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
