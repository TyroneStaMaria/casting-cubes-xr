using UnityEngine;

// No scene component references this optional assembly.
[assembly: UnityEngine.Scripting.AlwaysLinkAssembly]

namespace toio.Playground
{
    internal sealed class ToioQuest : MonoBehaviour
    {
        ToioMRSetup setup;
        OVRHand left, right;
        bool useLeft;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (Application.platform != RuntimePlatform.Android) return;
            var setup = FindFirstObjectByType<ToioMRSetup>();
            if (!setup || !setup.isActiveAndEnabled) return;
            if (!setup.cameraRigPrefab || !setup.handPrefab || !setup.board)
            {
                setup.Status = "Assign the board, OVRCameraRig and OVRHandPrefab.";
                return;
            }

            var root = new GameObject("Toio Quest");
            root.SetActive(false);
            var quest = root.AddComponent<ToioQuest>();
            quest.setup = setup;
            var cameraRig = Instantiate(setup.cameraRigPrefab, root.transform);
            var rig = cameraRig.GetComponent<OVRCameraRig>();
            var manager = cameraRig.GetComponent<OVRManager>();
            manager.trackingOriginType = OVRManager.TrackingOrigin.FloorLevel;
            manager.isInsightPassthroughEnabled = true;
            cameraRig.AddComponent<OVRPassthroughLayer>(); // v210 uses an underlay.
            quest.left = quest.CreateHand(OVRHand.Hand.HandLeft);
            quest.right = quest.CreateHand(OVRHand.Hand.HandRight);
            root.SetActive(true);

            quest.left.transform.SetParent(rig.leftHandAnchor, false);
            quest.right.transform.SetParent(rig.rightHandAnchor, false);
            quest.left.PointerPose.SetParent(rig.trackingSpace, false);
            quest.right.PointerPose.SetParent(rig.trackingSpace, false);
            setup.ViewCamera = rig.centerEyeAnchor.GetComponent<Camera>();
            setup.ViewCamera.clearFlags = CameraClearFlags.SolidColor;
            setup.ViewCamera.backgroundColor = Color.clear;
            root.AddComponent<QuestAlignment>().Initialize(setup);
        }

        OVRHand CreateHand(OVRHand.Hand side)
        {
            var hand = Instantiate(setup.handPrefab, transform).GetComponent<OVRHand>();
            // v210 exposes HandType only through serialization. Sync mesh and skeleton before Awake.
            JsonUtility.FromJsonOverwrite("{\"HandType\":" + (int)side + "}", hand);
            hand.OnValidate();
            return hand;
        }

        void LateUpdate()
        {
            var r = ReadHand(right, ref setup.RightHand);
            var l = ReadHand(left, ref setup.LeftHand);
            if (!l.HasValue && !r.HasValue)
            {
                setup.ClearPointer();
                return;
            }

            // Keep hovering with the last active hand when both are open.
            if (!r.HasValue || !l.HasValue) useLeft = l.HasValue;
            else if (l.Value.held != r.Value.held) useLeft = l.Value.held;
            var pointer = (useLeft ? l : r).Value;
            setup.SubmitPointer(pointer.ray, pointer.held, pointer.tip);
        }

        static (Ray ray, bool held, Vector3 tip)? ReadHand(OVRHand hand, ref ToioMRSetup.HandContact? contact)
        {
            bool wasPinching = contact?.pinching == true;
            contact = null;
            if (!hand.IsTracked || !hand.IsDataValid || hand.IsSystemGestureInProgress) return null;

            var skeleton = hand.GetComponent<OVRSkeleton>();
            var type = skeleton.GetSkeletonType();
            bool openXR = type == OVRSkeleton.SkeletonType.XRHandLeft || type == OVRSkeleton.SkeletonType.XRHandRight;
            int index = (int)(openXR ? OVRSkeleton.BoneId.XRHand_IndexTip : OVRSkeleton.BoneId.Hand_IndexTip);
            int thumb = (int)(openXR ? OVRSkeleton.BoneId.XRHand_ThumbTip : OVRSkeleton.BoneId.Hand_ThumbTip);
            if (!skeleton.IsDataValid || skeleton.Bones.Count <= index) return null;
            var tip = skeleton.Bones[index].Transform.position;
            var thumbTip = skeleton.Bones[thumb].Transform.position;
            bool held = hand.GetFingerIsPinching(OVRHand.HandFinger.Index);
            // A wider release threshold keeps a close grab stable when the aim pose drops out.
            bool pinching = held || Vector3.Distance(tip, thumbTip) < (wasPinching ? .035f : .022f);
            contact = new ToioMRSetup.HandContact
            {
                point = (tip + thumbTip) * .5f,
                tip = tip,
                pinching = pinching,
                down = pinching && !wasPinching
            };

            if (!hand.IsPointerPoseValid) return null;
            var pose = hand.PointerPose;
            return (new Ray(pose.position, pose.forward), held, tip);
        }
    }
}
