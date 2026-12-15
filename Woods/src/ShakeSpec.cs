using System;

namespace JungleStudyCore
{
    /// <summary>
    /// 一次抖动效果的参数。数值来自配方 JSON 的 "playshake" 键。
    /// 形态约定：
    ///   true              -> [8, 8, 0, 0.6]
    ///   [x, y]            -> 位移 x/y，z = 0，时长 0.6
    ///   [x, y, z]         -> 位移 x/y，缩放脉冲 z，时长 0.6
    ///   [x, y, z, p]      -> 同上，时长 p 秒
    /// </summary>
    internal sealed class ShakeSpec
    {
        public const float DefaultDuration = 0.6f;
        public const float MinDuration = 0.05f;
        public const float MaxDuration = 10f;
        public const float MaxTranslation = 400f;
        public const float MaxScale = 0.5f;

        public float X;
        public float Y;
        public float Z;
        public float Duration;
        public string SourceFile = "";

        public static ShakeSpec Default()
        {
            return new ShakeSpec { X = 8f, Y = 8f, Z = 0f, Duration = DefaultDuration };
        }

        public static float ClampDuration(float seconds)
        {
            if (float.IsNaN(seconds)) return DefaultDuration;
            if (seconds < MinDuration) return MinDuration;
            if (seconds > MaxDuration) return MaxDuration;
            return seconds;
        }

        public override string ToString()
        {
            return string.Format("x={0} y={1} z={2} dur={3}s", X, Y, Z, Duration);
        }
    }
}
