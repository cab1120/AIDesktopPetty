using UnityEngine;

namespace AIDesktopPetty.Character.World
{
    [CreateAssetMenu(menuName = "AIDesktopPetty/Head and Neck Calibration")]
    public sealed class HeadNeckCalibrationProfile : ScriptableObject
    {
        [SerializeField] private bool applyCalibration = true;
        [SerializeField] private Vector3 neckDegrees;
        [SerializeField] private Vector3 headDegrees;

        public bool ApplyCalibration => applyCalibration;
        public Vector3 NeckDegrees => neckDegrees;
        public Vector3 HeadDegrees => headDegrees;
    }
}
