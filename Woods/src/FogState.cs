using System;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace JungleStudyCore
{
    /// <summary>
    /// 全局雾气状态（运行时）。持久化不在本类：随存档走，由 <see cref="SaveScopedStore"/> 负责。
    /// </summary>
    internal static class FogState
    {
        private const int TextureSize = 256;
        private const float SmoothingSeconds = 0.25f;

        private static readonly float[] LayerSpeeds = { 1f, 0.55f, 0.3f, 0.18f };
        private static readonly float[] LayerWeights = { 0.55f, 0.3f, 0.15f, 0.1f };
        private static readonly Vector2[] Directions =
        {
            new Vector2(1f, 0.18f),
            new Vector2(-0.85f, 0.32f),
            new Vector2(0.65f, -0.28f),
            new Vector2(-0.5f, -0.2f)
        };

        private static readonly Vector2[] Offsets = new Vector2[4];

        private static FogSpec _current = FogSpec.Clear();
        private static float _displayStrength;
        private static float _targetStrength;

        // 风向：写了 direction 时所有层同向；否则沿用各层交叉的旧行为
        private static bool _useDirection;
        private static float _resolvedAngle;

        private static Texture2D _texture;

        public static FogSpec Current { get { return _current; } }
        public static Texture2D Texture { get { return _texture; } }
        public static float DisplayStrength { get { return _displayStrength; } }
        public static bool HasEffect { get { return _displayStrength > 0.002f && _current.Layers > 0; } }

        public static bool UseDirection { get { return _useDirection; } }
        public static float ResolvedAngle { get { return _resolvedAngle; } }
        public static float Stretch { get { return Mathf.Clamp(_current.Stretch, 1f, 20f); } }

        public static int LayerCount { get { return Mathf.Clamp(_current.Layers, 1, 4); } }
        public static float LayerWeight(int index) { return LayerWeights[Mathf.Clamp(index, 0, 3)]; }
        public static Vector2 LayerOffset(int index) { return Offsets[Mathf.Clamp(index, 0, 3)]; }
        public static float LayerScale(int index) { return _current.Scale * (1f + index * 0.35f); }

        public static void Apply(FogSpec spec)
        {
            if (spec == null) return;

            _current = spec;
            _targetStrength = spec.Strength;
            ResolveDirection();
            EnsureTexture();

            Log.Info("fog: set -> " + spec +
                     (_useDirection ? " (resolved direction " + _resolvedAngle.ToString("0.##") + "deg)" : ""));
        }

        /// <summary>
        /// 风向随机只在「每次设置/载入」时发生一次，之后该阵风方向固定。
        /// </summary>
        private static void ResolveDirection()
        {
            _useDirection = _current.HasDirection;
            _resolvedAngle = _useDirection ? _current.PickAngle() : 0f;
        }

        public static JObject Snapshot()
        {
            if (_current == null || _current.IsClear) return null;

            return new JObject
            {
                { "strength", _current.Strength },
                { "color", new JArray(_current.Color.r, _current.Color.g, _current.Color.b) },
                { "layers", _current.Layers },
                { "speed", _current.Speed },
                { "scale", _current.Scale },
                { "stretch", _current.Stretch },
                { "direction", _current.HasDirection
                    ? (JToken)new JArray(_current.DirectionMin, _current.DirectionMax)
                    : (JToken)JValue.CreateNull() }
            };
        }

        public static void Restore(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null)
            {
                Reset();
                return;
            }

            string error;
            FogSpec spec = FogSpec.Parse(token, out error);

            if (spec == null)
            {
                Log.Warn("fog: restore failed (" + error + ")");
                Reset();
                return;
            }

            _current = spec;
            _targetStrength = spec.Strength;
            _displayStrength = spec.Strength;
            ResolveDirection();
            EnsureTexture();

            Log.Info("fog: restored from save -> " + spec +
                     (_useDirection ? " (resolved direction " + _resolvedAngle.ToString("0.##") + "deg)" : ""));
        }

        public static void Reset()
        {
            _current = FogSpec.Clear();
            _targetStrength = 0f;
            _displayStrength = 0f;
        }

        public static void Tick(float deltaTime)
        {
            if (deltaTime <= 0f) return;

            if (!Mathf.Approximately(_displayStrength, _targetStrength))
            {
                float k = 1f - Mathf.Exp(-deltaTime / SmoothingSeconds);
                _displayStrength = Mathf.Lerp(_displayStrength, _targetStrength, k);

                if (Mathf.Abs(_displayStrength - _targetStrength) < 0.001f)
                {
                    _displayStrength = _targetStrength;
                }
            }

            if (_displayStrength <= 0.002f) return;

            float speed = _current.Speed;
            if (speed <= 0f) return;

            if (_useDirection)
            {
                // 统一风向：所有层沿旋转后的 X 轴推进，绘制端按 _resolvedAngle 旋转
                for (int i = 0; i < 4; i++)
                {
                    Offsets[i] += new Vector2(LayerSpeeds[i] * speed * deltaTime * 0.02f, 0f);
                }
            }
            else
            {
                for (int i = 0; i < 4; i++)
                {
                    Offsets[i] += Directions[i] * (LayerSpeeds[i] * speed * deltaTime * 0.02f);
                }
            }
        }

        private static void EnsureTexture()
        {
            if (_texture != null) return;

            try
            {
                Color32[] pixels = new Color32[TextureSize * TextureSize];
                const float frequency = 4f;

                for (int y = 0; y < TextureSize; y++)
                {
                    for (int x = 0; x < TextureSize; x++)
                    {
                        float nx = (float)x / TextureSize;
                        float ny = (float)y / TextureSize;

                        // 四角混合做可平铺噪声，避免平铺接缝
                        float n1 = Mathf.PerlinNoise(nx * frequency, ny * frequency);
                        float n2 = Mathf.PerlinNoise((nx - 1f) * frequency, ny * frequency);
                        float n3 = Mathf.PerlinNoise(nx * frequency, (ny - 1f) * frequency);
                        float n4 = Mathf.PerlinNoise((nx - 1f) * frequency, (ny - 1f) * frequency);

                        float noise = Mathf.Lerp(
                            Mathf.Lerp(n1, n2, nx),
                            Mathf.Lerp(n3, n4, nx),
                            ny);

                        float shaped = Mathf.Clamp01((noise - 0.25f) / 0.7f);
                        shaped = shaped * shaped * (3f - 2f * shaped);

                        pixels[y * TextureSize + x] = new Color32(255, 255, 255, (byte)(shaped * 255f));
                    }
                }

                _texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Repeat,
                    filterMode = FilterMode.Bilinear,
                    name = "WoodsFog"
                };
                _texture.SetPixels32(pixels);
                _texture.Apply(false, false);

                Log.Info("fog: noise texture built");
            }
            catch (Exception e)
            {
                Log.Error("fog: texture build failed", e);
            }
        }
    }
}
