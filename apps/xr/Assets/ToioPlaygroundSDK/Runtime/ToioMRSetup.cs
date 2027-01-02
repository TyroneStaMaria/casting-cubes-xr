using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace toio.Playground
{
    /// <summary>Board setup and input from tracked hands or the desktop simulator.</summary>
    [AddComponentMenu("toio/MR Setup")]
    public sealed class ToioMRSetup : MonoBehaviour
    {
        public ToioBoard board;
        public Camera desktopCamera;
        [Header("Quest prefabs")]
        public GameObject cameraRigPrefab;
        public GameObject handPrefab;

        [NonSerialized] public Camera ViewCamera;
        [NonSerialized] public string Status;
        public Action SaveAnchor, LoadAnchor, ScanQr, ClearAnchor, ReleaseAnchor, CancelPendingAlignment;
        public bool IsAligned { get; private set; }
        public bool HasPointer { get; private set; }
        public bool PointerLeft { get; private set; }
        public bool Held { get; private set; }
        public bool Pressed { get; private set; }
        public Ray Pointer { get; private set; }
        public Vector3 Tip { get; private set; }
        public bool TeachingGestures { get; internal set; }
        public bool? SweepUsesLeftHand { get; internal set; }
        internal Ray? LeftRay { get; private set; }
        internal Ray? RightRay { get; private set; }

        // Direct contact stays available even when Quest has no valid aiming ray.
        public struct HandContact
        {
            public Vector3 point, tip, palm, palmForward;
            public bool pinching, down, fist, claw, clawDown, fingersExtended;
        }
        [NonSerialized] public HandContact? LeftHand, RightHand;

#if UNITY_ANDROID && !UNITY_EDITOR && TOIO_META_MRUK
        public static bool OnHeadset => true;
#else
        public static bool OnHeadset => false;
#endif

        void Awake()
        {
            if (desktopCamera) desktopCamera.gameObject.SetActive(!OnHeadset);
            if (!OnHeadset)
            {
                ViewCamera = desktopCamera;
                IsAligned = true;
            }
        }

        void Update()
        {
            if (OnHeadset) return;
            if (!ViewCamera || Mouse.current == null)
            {
                ClearPointer();
                return;
            }
            var ray = ViewCamera.ScreenPointToRay(Mouse.current.position.ReadValue());
            var plane = new Plane(board.transform.up, board.transform.position);
            if (!plane.Raycast(ray, out float distance))
            {
                ClearPointer();
                return;
            }
            SubmitPointer(ray, Mouse.current.leftButton.isPressed, ray.GetPoint(distance));
        }

        public void SubmitHandRays(Ray? left, Ray? right)
        {
            if (!left.HasValue && !right.HasValue)
            {
                ClearPointer();
                return;
            }

            // Default for the mat and beam. The panel can pick either ray after hit testing.
            LeftRay = left;
            RightRay = right;
            bool useLeft = PointerLeft;
            if (!left.HasValue || !right.HasValue) useLeft = left.HasValue;
            else if (LeftHand.Value.down != RightHand.Value.down) useLeft = LeftHand.Value.down;
            else if (LeftHand.Value.pinching != RightHand.Value.pinching) useLeft = LeftHand.Value.pinching;
            SelectRay(useLeft);
        }

        internal void SelectRay(bool left)
        {
            var hand = (left ? LeftHand : RightHand).Value;
            SubmitPointer((left ? LeftRay : RightRay).Value, hand.pinching, hand.tip, left);
        }

        public void SubmitPointer(Ray ray, bool held, Vector3 tip, bool left = false)
        {
            Pressed = OnHeadset ? (left ? LeftHand : RightHand)?.down == true : held && !Held;
            PointerLeft = left;
            Pointer = ray;
            Tip = tip;
            Held = held;
            HasPointer = true;
        }

        public void ClearPointer()
        {
            LeftRay = RightRay = null;
            HasPointer = false;
            Held = Pressed = false;
        }

        public void ApplyPose(Pose pose)
        {
            board.transform.SetPositionAndRotation(pose.position, pose.rotation);
            IsAligned = true;
        }

        public void Align(Vector3 left, Vector3 right)
        {
            ReleaseAnchor?.Invoke();
            board.AlignTopEdge(left, right);
            IsAligned = true;
        }
    }
}
