using System;
using UnityEngine;

namespace JungleStudyCore
{
    /// <summary>
    /// 瞬态泛色层：白色径向贴图 + GUI.color 染色，触发后按 duration 线性衰减到 0。
    /// 与常驻暗角（VignetteState）完全独立：后者持久化、前者不外传。
    /// </summary>
    internal static class PulseState
    {
        private const int TextureSize = 256;
        private const float Radius = 0.45f;    // 更贴边，避免整屏泛红挡住卡面
        private const float Softness = 0.5f;

        private static Texture2D _texture;
        private static Color _color = PulseSpec.DefaultColor;
        private static float _alpha;
        private static float _peak;
        private static float _duration = PulseSpec.DefaultDuration;

        public static bool HasEffect { get { return _alpha > 0.002f; } }
        public static Texture2D Texture { get { return _texture; } }
        public static Color Color { get { return _color; } }
        public static float Alpha { get { return _alpha; } }

        public static void Trigger(PulseSpec spec)
        {
            if (spec == null) return;

            EnsureTexture();

            _color = spec.Color;
            _peak = Mathf.Max(spec.Strength, 0.001f);
            _duration = Mathf.Max(spec.Duration, 0.05f);
            _alpha = Mathf.Max(_alpha, spec.Strength); // 叠加取较大值，连发时越来越浓
        }

        public static void Tick(float deltaTime)
        {
            if (_alpha <= 0f || deltaTime <= 0f) return;

            float rate = _peak / _duration;
            _alpha = Mathf.Max(0f, _alpha - rate * deltaTime);
        }

        public static void Reset()
        {
            _alpha = 0f;
        }

        private static void EnsureTexture()
        {
            if (_texture != null) return;

            try
            {
                Color32[] pixels = new Color32[TextureSize * TextureSize];
                float invDiag = 1f / Mathf.Sqrt(0.5f * 0.5f + 0.5f * 0.5f);

                for (int y = 0; y < TextureSize; y++)
                {
                    for (int x = 0; x < TextureSize; x++)
                    {
                        float u = (x + 0.5f) / TextureSize - 0.5f;
                        float v = (y + 0.5f) / TextureSize - 0.5f;
                        float d = Mathf.Sqrt(u * u + v * v) * invDiag;

                        float t = Mathf.InverseLerp(Radius, Radius + Softness, d);
                        float shaped = t * t * (3f - 2f * t);

                        pixels[y * TextureSize + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(shaped) * 255f));
                    }
                }

                _texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    name = "WoodsPulse"
                };
                _texture.SetPixels32(pixels);
                _texture.Apply(false, false);

                Log.Info("pulse: texture built");
            }
            catch (Exception e)
            {
                Log.Error("pulse: texture build failed", e);
            }
        }
    }
}
