using System;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace JungleStudyCore
{
    /// <summary>
    /// 镜头光晕状态（常驻、随存档）。全部贴图程序生成：
    /// 光核 / 柔和光晕 / 水平拉丝 / 六边形光斑 / 彩虹环。
    /// softness 变化时重建贴图；颜色与亮度在绘制时调制。
    /// </summary>
    internal static class FlareState
    {
        private const int TexSize = 256;
        private const float SmoothingSeconds = 0.3f;

        private static FlareSpec _current = FlareSpec.Clear();
        private static float _display;
        private static float _target;

        private static Texture2D _core;
        private static Texture2D _halo;
        private static Texture2D _streak;
        private static Texture2D _hex;
        private static Texture2D _ring;
        private static string _textureKey = "";

        private static float _time;

        public static bool HasEffect { get { return _display > 0.002f; } }
        public static FlareSpec Current { get { return _current; } }
        public static float Alpha { get { return Mathf.Clamp01(_display); } }

        public static Texture2D Core { get { return _core; } }
        public static Texture2D Halo { get { return _halo; } }
        public static Texture2D Streak { get { return _streak; } }
        public static Texture2D Hex { get { return _hex; } }
        public static Texture2D Ring { get { return _ring; } }

        /// <summary>呼吸：flicker 越大，亮度起伏越明显（±15% 以内）。</summary>
        public static float Breath
        {
            get
            {
                float f = _current.Flicker;
                if (f <= 0.0001f) return 1f;
                return 1f + 0.15f * f * Mathf.Sin(_time * 2.3f);
            }
        }

        public static void Apply(FlareSpec spec)
        {
            if (spec == null) return;

            _current = spec;
            _target = spec.Brightness;
            EnsureTextures();

            Log.Info("flare: set -> " + spec);
        }

        public static JObject Snapshot()
        {
            if (_current == null || _current.IsClear) return null;

            return new JObject
            {
                { "position", new JArray(_current.Position.x, _current.Position.y) },
                { "color", new JArray(_current.Color.r, _current.Color.g, _current.Color.b) },
                { "brightness", _current.Brightness },
                { "size", _current.Size },
                { "streak", _current.Streak },
                { "ghosts", _current.Ghosts },
                { "softness", _current.Softness },
                { "flicker", _current.Flicker },
                { "rainbow", _current.Rainbow },
                { "hexagon", _current.Hexagon }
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
            FlareSpec spec = FlareSpec.Parse(token, out error);

            if (spec == null)
            {
                Log.Warn("flare: restore failed (" + error + ")");
                Reset();
                return;
            }

            _current = spec;
            _target = spec.Brightness;
            _display = spec.Brightness;
            EnsureTextures();

            Log.Info("flare: restored from save -> " + spec);
        }

        public static void Reset()
        {
            _current = FlareSpec.Clear();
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
        }

        private static void EnsureTextures()
        {
            string key = _current.TextureKey();
            if (_core != null && _textureKey == key) return;

            try
            {
                DestroyAll();

                float softness = _current.Softness;

                _core = BuildRadial("WoodsFlareCore", 2.6f, 1f);
                _halo = BuildRadial("WoodsFlareHalo", 1.4f, 0.55f);
                _streak = BuildStreak("WoodsFlareStreak");
                _hex = BuildHex("WoodsFlareHex", softness);
                _ring = BuildRing("WoodsFlareRing", softness);

                _textureKey = key;
                Log.Info("flare: textures rebuilt (softness=" + key + ")");
            }
            catch (Exception e)
            {
                Log.Error("flare: texture build failed", e);
            }
        }

        private static Texture2D BuildRadial(string name, float falloffPower, float maxAlpha)
        {
            Color32[] pixels = new Color32[TexSize * TexSize];

            // 关键：按「内切圆」归一化（半径 0.5 处即到 0），
            // 而不是按对角线归一化 —— 否则四边中点仍有残余 alpha，
            // 被方形贴图边界切断就会在画面上出现正方形的分割线。
            const float invHalf = 2f;

            for (int y = 0; y < TexSize; y++)
            {
                for (int x = 0; x < TexSize; x++)
                {
                    float u = (x + 0.5f) / TexSize - 0.5f;
                    float v = (y + 0.5f) / TexSize - 0.5f;

                    float d = Mathf.Clamp01(Mathf.Sqrt(u * u + v * v) * invHalf);
                    float a = Mathf.Pow(1f - d, falloffPower) * maxAlpha;

                    // 兜底：贴图四边一律归零
                    float ax = Mathf.Abs(u);
                    float ay = Mathf.Abs(v);
                    a *= Mathf.Clamp01((0.495f - Mathf.Max(ax, ay)) / 0.025f);

                    pixels[y * TexSize + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
                }
            }

            return Wrap(pixels, TexSize, TexSize, name);
        }

        private static Texture2D BuildStreak(string name)
        {
            const int w = 256;
            const int h = 16;

            Color32[] pixels = new Color32[w * h];

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    // 用 (n-1) 归一化：首尾像素正好是 1，
                    // 否则像素中心永远采不到边，边缘会残留 alpha 被硬切成矩形
                    float tx = Mathf.Abs(x / (float)(w - 1) - 0.5f) * 2f;
                    float ty = Mathf.Abs(y / (float)(h - 1) - 0.5f) * 2f;

                    float a = Mathf.Pow(Mathf.Clamp01(1f - tx), 3.2f);
                    a *= Mathf.Pow(Mathf.Clamp01(1f - ty), 0.9f);

                    // 兜底：四边一律归零
                    float borderX = Mathf.Clamp01((0.5f - Mathf.Abs(x / (float)(w - 1) - 0.5f)) / 0.02f);
                    float borderY = Mathf.Clamp01((0.5f - Mathf.Abs(y / (float)(h - 1) - 0.5f)) / 0.06f);
                    a *= borderX * borderY;

                    pixels[y * w + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
                }
            }

            return Wrap(pixels, w, h, name);
        }

        private static Texture2D BuildHex(string name, float softness)
        {
            Color32[] pixels = new Color32[TexSize * TexSize];
            float edge = 0.06f + softness * 0.22f;

            for (int y = 0; y < TexSize; y++)
            {
                for (int x = 0; x < TexSize; x++)
                {
                    float u = (x + 0.5f) / TexSize * 2f - 1f;
                    float v = (y + 0.5f) / TexSize * 2f - 1f;

                    float ax = Mathf.Abs(u);
                    float ay = Mathf.Abs(v);

                    // 平顶六边形的距离近似，并整体缩小（六边形只占贴图中央一部分）
                    float hexDist = Mathf.Max(ax * 0.8660254f + ay * 0.5f, ay) * 1.18f;

                    float a = Mathf.Clamp01((1f - hexDist) / edge);

                    // 关键：强制贴图四边 alpha 归零，否则六边形会被方形贴图边界硬切，
                    // 在画面上呈现为一块「长方形色块」
                    float border = Mathf.Clamp01((0.92f - Mathf.Max(ax, ay)) / 0.06f);
                    a *= border;

                    pixels[y * TexSize + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
                }
            }

            return Wrap(pixels, TexSize, TexSize, name);
        }

        private static Texture2D BuildRing(string name, float softness)
        {
            Color32[] pixels = new Color32[TexSize * TexSize];

            // 同样按「内切圆」归一化：半径 0.5 处 d=1。
            // 环的外沿 radius+width 必须 < 1，否则会被方形贴图边界切断出方框。
            const float invHalf = 2f;
            float radius = 0.62f;
            float width = 0.05f + softness * 0.12f;

            if (radius + width > 0.96f)
            {
                width = Mathf.Max(0.02f, 0.96f - radius);
            }

            for (int y = 0; y < TexSize; y++)
            {
                for (int x = 0; x < TexSize; x++)
                {
                    float u = (x + 0.5f) / TexSize - 0.5f;
                    float v = (y + 0.5f) / TexSize - 0.5f;

                    float d = Mathf.Sqrt(u * u + v * v) * invHalf;
                    float a = Mathf.Clamp01(1f - Mathf.Abs(d - radius) / width);

                    // 兜底：贴图四边一律归零
                    float ax = Mathf.Abs(u);
                    float ay = Mathf.Abs(v);
                    a *= Mathf.Clamp01((0.495f - Mathf.Max(ax, ay)) / 0.025f);

                    pixels[y * TexSize + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
                }
            }

            return Wrap(pixels, TexSize, TexSize, name);
        }

        private static Texture2D Wrap(Color32[] pixels, int width, int height, string name)
        {
            Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = name
            };

            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            return texture;
        }

        private static void DestroyAll()
        {
            DestroyOne(ref _core);
            DestroyOne(ref _halo);
            DestroyOne(ref _streak);
            DestroyOne(ref _hex);
            DestroyOne(ref _ring);
        }

        private static void DestroyOne(ref Texture2D texture)
        {
            if (texture == null) return;
            UnityEngine.Object.Destroy(texture);
            texture = null;
        }
    }
}
