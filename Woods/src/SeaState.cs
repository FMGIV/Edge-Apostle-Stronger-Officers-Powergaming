using System;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace JungleStudyCore
{
    /// <summary>
    /// 深海/洪水状态（常驻、随存档）。五张程序贴图：
    /// 水纹（可平铺噪声）、浑浊（低频噪声）、光柱（斜向柔带）、颗粒（白噪点）、深度遮罩（边缘+底部压暗）。
    /// </summary>
    internal static class SeaState
    {
        private const int TexSize = 256;
        private const float SmoothingSeconds = 0.4f;

        private static SeaSpec _current = SeaSpec.Clear();
        private static float _display;
        private static float _target;

        private static Texture2D _ripple;
        private static Texture2D _murk;
        private static Texture2D _ray;
        private static Texture2D _grain;
        private static Texture2D _depthMask;
        private static bool _built;

        private static float _time;
        private static Vector2 _rippleA;
        private static Vector2 _rippleB;
        private static Vector2 _murkOffset;
        private static float _wobblePhase;

        public static bool HasEffect { get { return _display > 0.002f; } }
        public static SeaSpec Current { get { return _current; } }
        public static float Alpha { get { return Mathf.Clamp01(_display); } }

        public static Texture2D Ripple { get { return _ripple; } }
        public static Texture2D Murk { get { return _murk; } }
        public static Texture2D Ray { get { return _ray; } }
        public static Texture2D Grain { get { return _grain; } }
        public static Texture2D DepthMask { get { return _depthMask; } }

        public static Vector2 RippleOffsetA { get { return _rippleA; } }
        public static Vector2 RippleOffsetB { get { return _rippleB; } }
        public static Vector2 MurkOffset { get { return _murkOffset; } }

        /// <summary>整屏微晃（0..1 归一化），由 wobble 驱动。</summary>
        public static Vector2 WobbleOffset
        {
            get
            {
                float amp = _current.Wobble * 0.004f;
                if (amp <= 0.00001f) return Vector2.zero;

                return new Vector2(
                    Mathf.Sin(_time * 0.7f) * amp,
                    Mathf.Cos(_time * 0.53f) * amp);
            }
        }

        public static void Apply(SeaSpec spec)
        {
            if (spec == null) return;

            _current = spec;
            _target = spec.Strength;
            EnsureTextures();

            Log.Info("sea: set -> " + spec);
        }

        public static JObject Snapshot()
        {
            if (_current == null || _current.IsClear) return null;

            return new JObject
            {
                { "strength", _current.Strength },
                { "color", new JArray(_current.Color.r, _current.Color.g, _current.Color.b) },
                { "ripples", _current.Ripples },
                { "speed", _current.Speed },
                { "murky", _current.Murky },
                { "rays", _current.Rays },
                { "rayAngle", _current.RayAngle },
                { "depth", _current.Depth },
                { "wobble", _current.Wobble },
                { "grain", _current.Grain }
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
            SeaSpec spec = SeaSpec.Parse(token, out error);

            if (spec == null)
            {
                Log.Warn("sea: restore failed (" + error + ")");
                Reset();
                return;
            }

            _current = spec;
            _target = spec.Strength;
            _display = spec.Strength;
            EnsureTextures();

            Log.Info("sea: restored from save -> " + spec);
        }

        public static void Reset()
        {
            _current = SeaSpec.Clear();
            _target = 0f;
            _display = 0f;
        }

        public static void Tick(float deltaTime)
        {
            if (deltaTime <= 0f) return;

            if (!Mathf.Approximately(_display, _target))
            {
                float k = 1f - Mathf.Exp(-deltaTime / SmoothingSeconds);
                _display = Mathf.Lerp(_display, _target, k);

                if (Mathf.Abs(_display - _target) < 0.001f) _display = _target;
            }

            if (_display <= 0.002f) return;

            _time += deltaTime;

            float speed = _current.Speed;
            float wobble = _current.Wobble;

            // 水纹：两层不同速度/方向，叠出水面的层次
            _rippleA += new Vector2(0.011f, 0.004f) * (speed * deltaTime);
            _rippleB += new Vector2(-0.007f, 0.009f) * (speed * deltaTime);

            // 浑浊层缓慢平移
            _murkOffset += new Vector2(0.004f, 0.002f) * (speed * deltaTime);

            if (wobble > 0.0001f) _wobblePhase += deltaTime;
        }

        private static void EnsureTextures()
        {
            if (_built) return;

            try
            {
                _ripple = BuildNoise("SeaRipple", 4f, 3);
                _murk = BuildNoise("SeaMurk", 1.5f, 2);
                _ray = BuildRays("SeaRays");
                _grain = BuildGrain("SeaGrain");
                _depthMask = BuildDepthMask("SeaDepth");

                _built = true;
                Log.Info("sea: textures built");
            }
            catch (Exception e)
            {
                Log.Error("sea: texture build failed", e);
            }
        }

        /// <summary>可平铺噪声（四角混合），用于水纹与浑浊。</summary>
        private static Texture2D BuildNoise(string name, float frequency, int octaves)
        {
            Color32[] pixels = new Color32[TexSize * TexSize];

            for (int y = 0; y < TexSize; y++)
            {
                for (int x = 0; x < TexSize; x++)
                {
                    float nx = (float)x / TexSize;
                    float ny = (float)y / TexSize;

                    float value = 0f;
                    float amp = 1f;
                    float total = 0f;
                    float freq = frequency;

                    for (int o = 0; o < octaves; o++)
                    {
                        float n1 = Mathf.PerlinNoise(nx * freq, ny * freq);
                        float n2 = Mathf.PerlinNoise((nx - 1f) * freq, ny * freq);
                        float n3 = Mathf.PerlinNoise(nx * freq, (ny - 1f) * freq);
                        float n4 = Mathf.PerlinNoise((nx - 1f) * freq, (ny - 1f) * freq);

                        float n = Mathf.Lerp(Mathf.Lerp(n1, n2, nx), Mathf.Lerp(n3, n4, nx), ny);

                        value += n * amp;
                        total += amp;
                        amp *= 0.5f;
                        freq *= 2f;
                    }

                    value /= Mathf.Max(total, 0.0001f);

                    // 取波纹带：把噪声映射成细密的亮带
                    float shaped = Mathf.Clamp01((value - 0.45f) / 0.35f);
                    shaped = shaped * shaped * (3f - 2f * shaped);

                    pixels[y * TexSize + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(shaped) * 255f));
                }
            }

            return Wrap(pixels, TexSize, TexSize, name);
        }

        /// <summary>几道斜向柔带，用于侧向光柱（在绘制时按 rayAngle 旋转）。</summary>
        private static Texture2D BuildRays(string name)
        {
            const int w = 128;
            const int h = 256;

            Color32[] pixels = new Color32[w * h];
            float[] centers = { 0.18f, 0.42f, 0.68f, 0.86f };
            float[] widths = { 0.05f, 0.075f, 0.045f, 0.06f };

            for (int y = 0; y < h; y++)
            {
                // 上亮下暗：光线从上方射入
                float vertical = Mathf.Pow(1f - (float)y / (h - 1), 1.3f);

                for (int x = 0; x < w; x++)
                {
                    float t = (float)x / (w - 1);
                    float a = 0f;

                    for (int i = 0; i < centers.Length; i++)
                    {
                        float d = Mathf.Abs(t - centers[i]);
                        a = Mathf.Max(a, Mathf.Clamp01(1f - d / widths[i]));
                    }

                    a = a * a * vertical;

                    pixels[y * w + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
                }
            }

            return Wrap(pixels, w, h, name);
        }

        /// <summary>水下颗粒：稀疏白噪点，可平铺。</summary>
        private static Texture2D BuildGrain(string name)
        {
            Color32[] pixels = new Color32[TexSize * TexSize];
            System.Random rng = new System.Random(20261213);

            for (int i = 0; i < pixels.Length; i++)
            {
                float v = (float)rng.NextDouble();
                float a = v > 0.82f ? Mathf.Pow((v - 0.82f) / 0.18f, 2f) : 0f;

                pixels[i] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
            }

            return Wrap(pixels, TexSize, TexSize, name);
        }

        /// <summary>深度遮罩：四周与底部更暗，制造压抑感。</summary>
        private static Texture2D BuildDepthMask(string name)
        {
            Color32[] pixels = new Color32[TexSize * TexSize];
            float invDiag = 1f / Mathf.Sqrt(0.5f * 0.5f + 0.5f * 0.5f);

            for (int y = 0; y < TexSize; y++)
            {
                float v = (y + 0.5f) / TexSize - 0.5f;

                for (int x = 0; x < TexSize; x++)
                {
                    float u = (x + 0.5f) / TexSize - 0.5f;

                    float radial = Mathf.Clamp01(Mathf.Sqrt(u * u + v * v) * invDiag);
                    float edge = Mathf.Pow(radial, 1.6f);

                    // v>0 是画面下半部分（GUI 坐标向下），底部更压
                    float bottom = Mathf.Clamp01(v * 2f) * 0.45f;

                    float a = Mathf.Clamp01(edge * 0.75f + bottom);

                    pixels[y * TexSize + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }

            return Wrap(pixels, TexSize, TexSize, name);
        }

        private static Texture2D Wrap(Color32[] pixels, int width, int height, string name)
        {
            Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                name = name
            };

            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            return texture;
        }
    }
}
