using System;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace JungleStudyCore
{
    /// <summary>
    /// 全局暗角状态（运行时）。持久化不在本类：随存档走，由 <see cref="SaveScopedStore"/> 负责。
    /// </summary>
    internal static class VignetteState
    {
        private const int TextureSize = 256;
        private const float SmoothingSeconds = 0.12f;

        private static VignetteSpec _current = VignetteSpec.Clear();
        private static float _displayStrength;
        private static float _targetStrength;

        private static Texture2D _texture;
        private static string _shapeKey = "";

        public static VignetteSpec Current { get { return _current; } }
        public static Texture2D Texture { get { return _texture; } }
        public static float DisplayStrength { get { return _displayStrength; } }
        public static bool HasEffect { get { return _displayStrength > 0.002f; } }

        public static void Apply(VignetteSpec spec)
        {
            if (spec == null) return;

            _current = spec;
            _targetStrength = spec.Strength;
            EnsureTexture();

            Log.Info("vignette: set -> " + spec);
        }

        public static JObject Snapshot()
        {
            if (_current == null || _current.IsClear) return null;

            return new JObject
            {
                { "strength", _current.Strength },
                { "radius", _current.Radius },
                { "softness", _current.Softness },
                { "color", new JArray(_current.Color.r, _current.Color.g, _current.Color.b) }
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
            VignetteSpec spec = VignetteSpec.Parse(token, out error);

            if (spec == null)
            {
                Log.Warn("vignette: restore failed (" + error + ")");
                Reset();
                return;
            }

            _current = spec;
            _targetStrength = spec.Strength;
            _displayStrength = spec.Strength;
            EnsureTexture();

            Log.Info("vignette: restored from save -> " + spec);
        }

        public static void Reset()
        {
            _current = VignetteSpec.Clear();
            _targetStrength = 0f;
            _displayStrength = 0f;
        }

        public static void Tick(float deltaTime)
        {
            if (Mathf.Approximately(_displayStrength, _targetStrength)) return;

            float k = 1f - Mathf.Exp(-Mathf.Max(deltaTime, 0.0001f) / SmoothingSeconds);
            _displayStrength = Mathf.Lerp(_displayStrength, _targetStrength, k);

            if (Mathf.Abs(_displayStrength - _targetStrength) < 0.001f)
            {
                _displayStrength = _targetStrength;
            }
        }

        private static void EnsureTexture()
        {
            string key = _current.ShapeKey();
            if (_texture != null && _shapeKey == key) return;

            try
            {
                if (_texture != null)
                {
                    UnityEngine.Object.Destroy(_texture);
                    _texture = null;
                }

                float radius = _current.Radius;
                float softness = _current.Softness;
                Color color = _current.Color;

                Color32[] pixels = new Color32[TextureSize * TextureSize];
                float invDiag = 1f / Mathf.Sqrt(0.5f * 0.5f + 0.5f * 0.5f);

                for (int y = 0; y < TextureSize; y++)
                {
                    for (int x = 0; x < TextureSize; x++)
                    {
                        float u = (x + 0.5f) / TextureSize - 0.5f;
                        float v = (y + 0.5f) / TextureSize - 0.5f;
                        float d = Mathf.Sqrt(u * u + v * v) * invDiag;

                        float t = Mathf.InverseLerp(radius, radius + softness, d);
                        float shaped = t * t * (3f - 2f * t);

                        pixels[y * TextureSize + x] = new Color32(
                            (byte)(color.r * 255f),
                            (byte)(color.g * 255f),
                            (byte)(color.b * 255f),
                            (byte)(Mathf.Clamp01(shaped) * 255f));
                    }
                }

                _texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    name = "WoodsVignette"
                };
                _texture.SetPixels32(pixels);
                _texture.Apply(false, false);

                _shapeKey = key;
                Log.Info("vignette: texture rebuilt (" + key + ")");
            }
            catch (Exception e)
            {
                Log.Error("vignette: texture build failed", e);
            }
        }
    }
}
