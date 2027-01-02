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
        MaterialPropertyBlock fistTint, clawTint, leftTint, rightTint;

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
            quest.fistTint = HandTint(new Color32(35, 75, 65, 255));
            quest.clawTint = HandTint(new Color32(98, 67, 32, 255));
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

        static MaterialPropertyBlock HandTint(Color32 color)
        {
            // BasicHandMaterial's nearly black UV map masks Meta/Lit's base color.
            var tint = new MaterialPropertyBlock();
            tint.SetTexture("_BaseMap", Texture2D.whiteTexture);
            tint.SetColor("_BaseColor", color);
            return tint;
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
            setup.SubmitHandRays(ReadHand(left, ref setup.LeftHand, ref leftTint),
                ReadHand(right, ref setup.RightHand, ref rightTint));
        }

        Ray? ReadHand(OVRHand hand, ref ToioMRSetup.HandContact? contact, ref MaterialPropertyBlock applied)
        {
            contact = ReadContact(hand, contact, setup.TeachingGestures);
            // Keep the captured hand amber until teaching accepts the release.
            bool sweeping = setup.SweepUsesLeftHand == (hand == left);
            var tint = sweeping || contact?.claw == true ? clawTint : contact?.fist == true ? fistTint : null;
            if (tint != applied && hand.TryGetComponent<SkinnedMeshRenderer>(out var mesh))
            {
                mesh.SetPropertyBlock(tint);
                applied = tint;
            }

            if (sweeping || contact is not { fist: false, claw: false } || !hand.IsPointerPoseValid) return null;
            var pose = hand.PointerPose;
            return new Ray(pose.position, pose.forward);
        }

        static ToioMRSetup.HandContact? ReadContact(OVRHand hand, ToioMRSetup.HandContact? previous, bool teaching)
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
            int bent = 0, curled = 0, extended = 0;
            void CountFinger(Vector3 middle, Vector3 distal)
            {
                var direction = (distal - middle).normalized;
                float down = Vector3.Dot(direction, palmNormal);
                float along = Vector3.Dot(direction, forward);
                if (down > (wasClaw ? .35f : .6f)) bent++;
                if (along < (wasFist ? .1f : -.2f)) curled++;
                if (along > .75f && down < .35f) extended++;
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
            var littleTip = Joint(Bone.XRHand_LittleTip, Bone.Hand_PinkyTip);
            float span = Vector3.Dot(tip - littleTip, across.normalized);
            bool spread = thumbGap > palmLength * .55f && span > across.magnitude * 1.15f;
            // A closing fist can lose a tracked curl under the palm. Only relax
            // entry for teaching, when the fingertips tuck in and lose their spread.
            bool tucked = teaching && !spread && reach < .22f && curled >= 2;
            bool fist = !lassoPinch && (tucked || (wasFist ? curled >= 2 && reach < .65f : curled >= 3 && reach < .4f));
            bool pinching = !fist && pinch;

            // Enter with a spread, palm-down grip. Keep it through changes in
            // finger spacing as the wrist turns, until the fingers open.
            float palmDown = Vector3.Dot(palmNormal, Vector3.down);
            bool claw = !pinch && !fist && (wasClaw ? bent >= 2 || curled >= 2
                : bent >= 3 && palmDown > .65f && spread);
            bool wasOpen = previous is { pinching: false, fist: false, claw: false };
            return new ToioMRSetup.HandContact
            {
                point = (tip + thumbTip) * .5f,
                tip = tip,
                palm = (wrist + knuckle) * .5f,
                // An edge-on palm gives an unreliable dial angle.
                palmForward = wasClaw && palmDown < .35f ? previous.Value.palmForward : forward,
                claw = claw,
                clawDown = claw && wasOpen,
                fingersExtended = extended >= 3,
                fist = fist,
                pinching = pinching,
                down = pinching && wasOpen
            };
        }
    }
}
