using System;
using System.Collections.Generic;
using UnityEngine;

namespace AIDesktopPetty.Editor.MotionRetarget
{
    internal enum MotionInput
    {
        Humanoid,
        SourceSkeleton,
        ExistingClip
    }

    internal enum OffsetSpace
    {
        Bone,
        Ground
    }

    [Serializable]
    internal sealed class BoneMapping
    {
        public string source;
        public string target;
    }

    [Serializable]
    internal sealed class BoneAdjustment
    {
        public string path;
        public OffsetSpace space;
        public Vector3 degrees;
        public Vector3 position;
    }

    public sealed class MotionRetargetProfile : ScriptableObject
    {
        [SerializeField] internal MotionInput input;
        [SerializeField] internal AnimationClip clip;
        [SerializeField] internal GameObject target;
        [SerializeField] internal GameObject source;
        [SerializeField, HideInInspector] internal string sourceVersion;
        [SerializeField] internal List<BoneMapping> mappings = new List<BoneMapping>();
        [SerializeField] internal List<BoneAdjustment> adjustments = new List<BoneAdjustment>();

        [SerializeField] internal Vector3 rootOffset;
        [SerializeField] internal float translationScale = 1;
        [SerializeField] internal float yaw;
        [SerializeField] internal Vector3 headDegrees;
        [SerializeField] internal Vector3 neckDegrees;
        [SerializeField] internal Vector3 chestDegrees;
        [SerializeField] internal float headReference;
        [SerializeField] internal float neckReference;
        [SerializeField] internal float headLiftCm;
        [SerializeField] internal float neckLiftShare = .5f;
        [SerializeField] internal float fingerStrength = 1;
        [SerializeField] internal float handSpacing = 1;

        [SerializeField] internal bool sourceFootPositions;
        [SerializeField] internal bool groundFeet;
        [SerializeField] internal bool lockFootContacts;
        [SerializeField] internal float groundHeight;
        [SerializeField] internal float ankleHeightCm = 8;
        [SerializeField] internal float contactHeightCm = 3;
        [SerializeField] internal float contactSpeedCm = 20;

        [SerializeField] internal int firstFrame;
        [SerializeField] internal int lastFrame = -1;
        [SerializeField] internal int frameStep = 1;
        [SerializeField] internal bool loopOutput;
        [SerializeField] internal string outputName = "";
    }
}
