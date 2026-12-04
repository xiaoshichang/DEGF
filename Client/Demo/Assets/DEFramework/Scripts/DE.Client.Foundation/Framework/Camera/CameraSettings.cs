using System;
using UnityEngine;

namespace Assets.Scripts.DE.Client.Framework
{
    /// <summary>通用透视跟随镜头参数；玩法选择初始值，CameraRig 统一约束旋转和缩放范围。</summary>
    [Serializable]
    public struct CameraSettings
    {
        public float Yaw;
        public float Pitch;
        public float MinPitch;
        public float MaxPitch;
        public float Distance;
        public float MinDistance;
        public float MaxDistance;
        public float FieldOfView;
        public Vector3 TargetOffset;
        public Vector3 PositionDamping;
        public Vector2 RotationDamping;

        public static CameraSettings Default => new CameraSettings
        {
            Pitch = 30,
            MinPitch = -20,
            MaxPitch = 80,
            Distance = 8,
            MinDistance = 2,
            MaxDistance = 30,
            FieldOfView = 60,
            TargetOffset = new Vector3(0, 1.5f, 0),
            PositionDamping = new Vector3(0.2f, 0.2f, 0.2f),
            RotationDamping = new Vector2(0.2f, 0.2f),
        };

        internal void Validate()
        {
            if (!IsFinite(Yaw) || !IsFinite(Pitch) || !IsFinite(MinPitch) || !IsFinite(MaxPitch)
                || MinPitch <= -90 || MaxPitch >= 90 || MinPitch > MaxPitch
                || !IsFinite(Distance) || !IsFinite(MinDistance) || !IsFinite(MaxDistance)
                || MinDistance <= 0 || MinDistance > MaxDistance || !IsFinite(FieldOfView) || FieldOfView < 1 || FieldOfView > 179
                || !IsFinite(TargetOffset.x) || !IsFinite(TargetOffset.y) || !IsFinite(TargetOffset.z)
                || !IsFinite(PositionDamping.x) || !IsFinite(PositionDamping.y) || !IsFinite(PositionDamping.z)
                || PositionDamping.x < 0 || PositionDamping.y < 0 || PositionDamping.z < 0
                || !IsFinite(RotationDamping.x) || !IsFinite(RotationDamping.y) || RotationDamping.x < 0 || RotationDamping.y < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(CameraSettings),
                    "Camera settings require finite values and valid lens, orbit and damping ranges.");
            }
        }

        internal static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
