using UnityEngine;
using Bone = OVRSkeleton.BoneId;

// No scene component references this optional assembly.
[assembly: UnityEngine.Scripting.AlwaysLinkAssembly]

namespace toio.Playground
{
    internal sealed class ToioQuest : MonoBehaviour
    {
        ToioMRSetup setup;
        OVRHand left, right;
        MaterialPropertyBlock fistTint;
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
            // BasicHandMaterial's nearly black UV map masks Meta/Lit's base color.
            quest.fistTint = new MaterialPropertyBlock();
            quest.fistTint.SetTexture("_BaseMap", Texture2D.whiteTexture);
            quest.fistTint.SetColor("_BaseColor", new Color32(35, 75, 65, 255));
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
            setup.SubmitPointer(pointer.ray, pointer.held, pointer.tip, useLeft);
        }

        (Ray ray, bool held, Vector3 tip)? ReadHand(OVRHand hand, ref ToioMRSetup.HandContact? contact)
        {
            bool wasFist = contact?.fist == true;
            contact = ReadContact(hand, contact);
            bool fist = contact?.fist == true;
            if (fist != wasFist && hand.TryGetComponent<SkinnedMeshRenderer>(out var mesh))
                mesh.SetPropertyBlock(fist ? fistTint : null);

            if (!contact.HasValue || !hand.IsPointerPoseValid) return null;
            var pose = hand.PointerPose;
            return (new Ray(pose.position, pose.forward), contact.Value.pinching, contact.Value.tip);
        }

        static ToioMRSetup.HandContact? ReadContact(OVRHand hand, ToioMRSetup.HandContact? previous)
        {
            if (!hand.IsTracked || !hand.IsDataValid || hand.IsSystemGestureInProgress) return null;

            var skeleton = hand.GetComponent<OVRSkeleton>();
            var type = skeleton.GetSkeletonType();
            bool openXR = type == OVRSkeleton.SkeletonType.XRHandLeft || type == OVRSkeleton.SkeletonType.XRHandRight;
            if (!skeleton.IsInitialized || !skeleton.IsDataValid ||
                skeleton.Bones.Count <= (int)(openXR ? Bone.XRHand_LittleTip : Bone.Hand_PinkyTip))
                return null;
            Vector3 Joint(Bone xr, Bone legacy) => skeleton.Bones[(int)(openXR ? xr : legacy)].Transform.position;
            var tip = Joint(Bone.XRHand_IndexTip, Bone.Hand_IndexTip);
            var thumbTip = Joint(Bone.XRHand_ThumbTip, Bone.Hand_ThumbTip);
            var wrist = Joint(Bone.XRHand_Wrist, Bone.Hand_WristRoot);
            var knuckle = Joint(Bone.XRHand_MiddleProximal, Bone.Hand_Middle1);
            float palmLength = Vector3.Distance(wrist, knuckle);
            if (palmLength < .001f) return null;

            var forward = (knuckle - wrist) / palmLength;
            var indexBase = Joint(Bone.XRHand_IndexProximal, Bone.Hand_Index1);
            var across = indexBase - Joint(Bone.XRHand_LittleProximal, Bone.Hand_Pinky1);
            var palmNormal = Vector3.Cross(forward, across).normalized;
            if (type == OVRSkeleton.SkeletonType.HandLeft || type == OVRSkeleton.SkeletonType.XRHandLeft)
                palmNormal = -palmNormal;

            // The middle phalanges point down in a palm-down claw and back toward
            // the wrist in a fist. The tips can disappear under a closed hand.
            bool wasFist = previous?.fist == true;
            bool wasClaw = previous?.claw == true;
            int bent = 0, curled = 0;
            void CountFinger(Vector3 middle, Vector3 distal)
            {
                var direction = (distal - middle).normalized;
                if (Vector3.Dot(direction, palmNormal) > (wasClaw ? .35f : .6f)) bent++;
                if (Vector3.Dot(direction, forward) < (wasFist ? .1f : -.2f)) curled++;
            }
            CountFinger(Joint(Bone.XRHand_IndexIntermediate, Bone.Hand_Index2),
                Joint(Bone.XRHand_IndexDistal, Bone.Hand_Index3));
            bool indexCurled = curled > 0;
            CountFinger(Joint(Bone.XRHand_MiddleIntermediate, Bone.Hand_Middle2),
                Joint(Bone.XRHand_MiddleDistal, Bone.Hand_Middle3));
            CountFinger(Joint(Bone.XRHand_RingIntermediate, Bone.Hand_Ring2),
                Joint(Bone.XRHand_RingDistal, Bone.Hand_Ring3));
            CountFinger(Joint(Bone.XRHand_LittleIntermediate, Bone.Hand_Pinky2),
                Joint(Bone.XRHand_LittleDistal, Bone.Hand_Pinky3));

            // OVR can report a pinch inside a fist. A lasso pinch reaches beyond the knuckles.
            float thumbGap = Vector3.Distance(tip, thumbTip);
            bool pinch = hand.GetFingerIsPinching(OVRHand.HandFinger.Index) ||
                thumbGap < (previous?.pinching == true ? .035f : .022f);
            float reach = Vector3.Dot(tip - indexBase, forward) / palmLength;
            bool lassoPinch = pinch && (!indexCurled || reach >= (wasFist ? .3f : .22f));
            bool fist = !lassoPinch && (wasFist ? curled >= 2 && reach < .65f : curled >= 3 && reach < .4f);
            bool pinching = !fist && pinch;

            // A dial grip faces down, with the thumb apart and the outer fingers
            // spread wider than their knuckles. Relax the grip thresholds while turning.
            var littleTip = Joint(Bone.XRHand_LittleTip, Bone.Hand_PinkyTip);
            float span = Vector3.Dot(tip - littleTip, across.normalized);
            bool claw = !pinch && !fist && bent >= (wasClaw ? 2 : 3)
                && Vector3.Dot(palmNormal, Vector3.down) > (wasClaw ? .5f : .65f)
                && thumbGap > palmLength * (wasClaw ? .4f : .55f)
                && span > across.magnitude * (wasClaw ? 1f : 1.15f);
            return new ToioMRSetup.HandContact
            {
                point = (tip + thumbTip) * .5f,
                tip = tip,
                palm = (wrist + knuckle) * .5f,
                palmForward = forward,
                claw = claw,
                fingersBent = bent >= 2 || curled >= 2,
                fist = fist,
                pinching = pinching,
                down = pinching && previous is { pinching: false, fist: false }
            };
        }
    }
}
