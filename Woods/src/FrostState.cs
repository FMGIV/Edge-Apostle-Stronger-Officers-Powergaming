using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace JungleStudyCore
{
    /// <summary>
    /// 玻璃结霜状态（常驻、随存档）。素材优先级：
    ///   1. images\snowflake.png —— 单朵雪花，随机缩放/旋转/摆位拼贴成整屏霜花（每次启动游戏随机一次）
    ///   2. images\frost.png     —— 现成整张霜图
    ///   3. 程序生成的霜晶纹理
    /// 参数（count/size/edgeBias/coverage/softness）变化时重建贴图；颜色与透明度在绘制时染色。
    /// </summary>
    internal static class FrostState
    {
        private const int ProcSize = 512;
        private const int CollageSize = 1024;
        private const float SmoothingSeconds = 0.25f;

        private static FrostSpec _current = FrostSpec.Clear();
        private static float _display;
        private static float _target;

        private static Texture2D _texture;          // 上层：雪花拼贴 / 程序生成
        private static string _textureKey = "";

        private static Texture2D _backgroundTexture; // 底层：images\frost.png
        private static string _backgroundKey = "";
        private static bool _backgroundFailed;

        private static string _frostImagePath;
        private static string _snowflakePath;
        private static Texture2D _snowflake;
        private static bool _snowflakeResolved;
        private static bool _frostImageFailed;

        private static int _sessionSeed = 1;

        private static float _time;
        private static Vector2 _uvOffset;

        public static bool HasEffect { get { return _display > 0.002f; } }
        public static Texture2D Texture { get { return _texture; } }
        public static Texture2D BackgroundTexture { get { return _backgroundTexture; } }
        public static Color Color { get { return _current.Color; } }
        public static float Alpha { get { return Mathf.Clamp01(_display); } }
        public static Vector2 UvOffset { get { return _uvOffset; } }
        public static FrostSpec Current { get { return _current; } }

        public static float Breath
        {
            get
            {
                float creep = _current.Creep;
                if (creep <= 0.0001f) return 1f;
                return 1f - 0.15f * creep * (0.5f + 0.5f * Mathf.Sin(_time * 0.9f));
            }
        }

        public static void Init(string modRoot)
        {
            try
            {
                _sessionSeed = Environment.TickCount ^ Guid.NewGuid().GetHashCode();

                if (string.IsNullOrEmpty(modRoot)) return;

                string images = Path.Combine(modRoot, "images");

                string frost = Path.Combine(images, "frost.png");
                if (File.Exists(frost)) _frostImagePath = frost;

                string flake = Path.Combine(images, "snowflake.png");
                if (File.Exists(flake)) _snowflakePath = flake;

                Log.Info("frost: snowflake=" + (_snowflakePath != null ? Path.GetFileName(_snowflakePath) : "none") +
                         ", full image=" + (_frostImagePath != null ? Path.GetFileName(_frostImagePath) : "none") +
                         ", seed=" + _sessionSeed);
            }
            catch (Exception e)
            {
                Log.Warn("frost: init failed :: " + e.Message);
            }
        }

        public static void Apply(FrostSpec spec)
        {
            if (spec == null) return;

            _current = spec;
            _target = spec.Strength;
            EnsureTexture();

            Log.Info("frost: set -> " + spec);
        }

        public static JObject Snapshot()
        {
            if (_current == null || _current.IsClear) return null;

            return new JObject
            {
                { "strength", _current.Strength },
                { "coverage", _current.Coverage },
                { "softness", _current.Softness },
                { "creep", _current.Creep },
                { "background", _current.Background },
                { "count", _current.Count },
                { "size", new JArray(_current.SizeMin, _current.SizeMax) },
                { "edgeBias", _current.EdgeBias },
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
            FrostSpec spec = FrostSpec.Parse(token, out error);

            if (spec == null)
            {
                Log.Warn("frost: restore failed (" + error + ")");
                Reset();
                return;
            }

            _current = spec;
            _target = spec.Strength;
            _display = spec.Strength;
            EnsureTexture();

            Log.Info("frost: restored from save -> " + spec);
        }

        public static void Reset()
        {
            _current = FrostSpec.Clear();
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

            float creep = _current.Creep;
            if (creep <= 0.0001f) return;

            _time += deltaTime;
            _uvOffset = new Vector2(
                Mathf.Sin(_time * 0.11f) * 0.004f * creep,
                Mathf.Cos(_time * 0.09f) * 0.004f * creep);
        }

        // ---------------------------------------------------------------- textures

        private static void EnsureTexture()
        {
            EnsureBackground();

            if (TryCollage()) return;
            if (_backgroundTexture != null) return;

            BuildProcedural();
        }

        /// <summary>
        /// 底层大图与雪花拼贴可以同时存在：大图铺底，拼贴叠在上面。
        /// </summary>
        private static void EnsureBackground()
        {
            if (_frostImagePath == null || _backgroundFailed) return;

            string key = "bg|" + _frostImagePath;
            if (_backgroundTexture != null && _backgroundKey == key) return;

            try
            {
                byte[] bytes = File.ReadAllBytes(_frostImagePath);
                Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                texture.wrapMode = TextureWrapMode.Clamp;
                texture.filterMode = FilterMode.Bilinear;
                texture.name = "WoodsFrostBackground";

                if (!texture.LoadImage(bytes))
                {
                    Log.Warn("frost: background image could not be decoded, ignored");
                    UnityEngine.Object.Destroy(texture);
                    _backgroundFailed = true;
                    return;
                }

                if (_backgroundTexture != null) UnityEngine.Object.Destroy(_backgroundTexture);

                _backgroundTexture = texture;
                _backgroundKey = key;
                Log.Info("frost: background image loaded (" + texture.width + "x" + texture.height + ")");
            }
            catch (Exception e)
            {
                Log.Warn("frost: background load failed (" + e.Message + ")");
                _backgroundFailed = true;
            }
        }

        // 1) 单朵雪花拼贴
        private static bool TryCollage()
        {
            if (_snowflakePath == null) return false;
            if (!EnsureSnowflake()) return false;

            float aspect = Screen.width / (float)Mathf.Max(Screen.height, 1);
            string key = "collage|" + aspect.ToString("0.##") + "|" + _current.ShapeKey();
            if (_texture != null && _textureKey == key) return true;

            BuildCollage(key);
            return true;
        }

        private static bool EnsureSnowflake()
        {
            if (_snowflakeResolved) return _snowflake != null;
            _snowflakeResolved = true;

            try
            {
                byte[] bytes = File.ReadAllBytes(_snowflakePath);
                Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                texture.name = "WoodsSnowflake";

                if (!texture.LoadImage(bytes))
                {
                    Log.Warn("frost: snowflake image could not be decoded, falling back");
                    UnityEngine.Object.Destroy(texture);
                    _snowflakePath = null;
                    return false;
                }

                _snowflake = texture;
                Log.Info("frost: snowflake loaded (" + texture.width + "x" + texture.height + ")");
                return true;
            }
            catch (Exception e)
            {
                Log.Warn("frost: snowflake load failed (" + e.Message + "), falling back");
                _snowflakePath = null;
                return false;
            }
        }

        private static void BuildCollage(string key)
        {
            try
            {
                // 画布必须与屏幕同宽高比，否则铺满时雪花会被横向拉扁
                float aspect = Screen.width / (float)Mathf.Max(Screen.height, 1);
                aspect = Mathf.Clamp(aspect, 1f, 2.6f);

                int width = CollageSize;
                int height = Mathf.Max(64, Mathf.RoundToInt(width / aspect));

                Color32[] src = _snowflake.GetPixels32();
                int sw = _snowflake.width;
                int sh = _snowflake.height;

                if (sw <= 0 || sh <= 0 || src == null || src.Length < sw * sh) return;

                Color32[] dst = new Color32[width * height];
                System.Random rng = new System.Random(_sessionSeed ^ StableHash(key));

                int count = Mathf.Clamp(_current.Count, 10, 400);
                float edgeBias = Mathf.Clamp01(_current.EdgeBias);

                for (int i = 0; i < count; i++)
                {
                    // 位置：始终落在画面内，只把分布往边缘偏，不丢弃任何一朵
                    float u = BiasToEdge((float)rng.NextDouble(), edgeBias);
                    float v = BiasToEdge((float)rng.NextDouble(), edgeBias);

                    float centerX = u * width;
                    float centerY = v * height;

                    // 边缘越近，雪花越实（中心更淡）
                    float edgeDist = Mathf.Max(Mathf.Abs(u - 0.5f), Mathf.Abs(v - 0.5f)) * 2f;
                    edgeDist = Mathf.Clamp01(edgeDist);

                    float heightNorm = Mathf.Lerp(_current.SizeMin, _current.SizeMax, (float)rng.NextDouble());
                    float targetH = Mathf.Max(2f, heightNorm * height);
                    float targetW = Mathf.Max(2f, targetH * sw / (float)sh);

                    float rotation = (float)rng.NextDouble() * Mathf.PI * 2f;
                    float cos = Mathf.Cos(rotation);
                    float sin = Mathf.Sin(rotation);

                    float flakeAlpha = (0.5f + 0.5f * (float)rng.NextDouble()) * (0.55f + 0.45f * edgeDist);

                    int halfW = Mathf.CeilToInt(targetW * 0.75f);
                    int halfH = Mathf.CeilToInt(targetH * 0.75f);

                    int cx = Mathf.RoundToInt(centerX);
                    int cy = Mathf.RoundToInt(centerY);

                    for (int y = cy - halfH; y <= cy + halfH; y++)
                    {
                        if (y < 0 || y >= height) continue;

                        for (int x = cx - halfW; x <= cx + halfW; x++)
                        {
                            if (x < 0 || x >= width) continue;

                            float dx = x - centerX;
                            float dy = y - centerY;

                            // 反向旋转到雪花本地坐标
                            float lx = (dx * cos + dy * sin) / targetW + 0.5f;
                            float ly = (-dx * sin + dy * cos) / targetH + 0.5f;

                            if (lx < 0f || lx > 1f || ly < 0f || ly > 1f) continue;

                            int sx = Mathf.Clamp(Mathf.RoundToInt(lx * (sw - 1)), 0, sw - 1);
                            int sy = Mathf.Clamp(Mathf.RoundToInt((1f - ly) * (sh - 1)), 0, sh - 1);

                            Color32 s = src[sy * sw + sx];
                            if (s.a == 0) continue;

                            float a = (s.a / 255f) * flakeAlpha;
                            if (a <= 0.002f) continue;

                            int di = y * width + x;
                            Color32 d = dst[di];
                            float da = d.a / 255f;
                            float outA = a + da * (1f - a);

                            float sr = s.r / 255f, sg = s.g / 255f, sb = s.b / 255f;
                            float dr = d.r / 255f, dg = d.g / 255f, db = d.b / 255f;

                            float denom = Mathf.Max(outA, 0.0001f);
                            float orr = (sr * a + dr * da * (1f - a)) / denom;
                            float og = (sg * a + dg * da * (1f - a)) / denom;
                            float ob = (sb * a + db * da * (1f - a)) / denom;

                            dst[di] = new Color32(
                                (byte)(Mathf.Clamp01(orr) * 255f),
                                (byte)(Mathf.Clamp01(og) * 255f),
                                (byte)(Mathf.Clamp01(ob) * 255f),
                                (byte)(Mathf.Clamp01(outA) * 255f));
                        }
                    }
                }

                // 边缘遮罩：中心只做轻微压制（保底 0.3），不要整片擦掉
                float coverage = _current.Coverage;
                float invDiag = 1f / Mathf.Sqrt(0.5f * 0.5f + 0.5f * 0.5f);

                for (int y = 0; y < height; y++)
                {
                    float v = (y + 0.5f) / height - 0.5f;

                    for (int x = 0; x < width; x++)
                    {
                        int i = y * width + x;
                        if (dst[i].a == 0) continue;

                        float u = (x + 0.5f) / width - 0.5f;
                        float d = Mathf.Sqrt(u * u + v * v) * invDiag;

                        float mask = Mathf.InverseLerp(coverage * 0.85f, coverage + 0.55f, d);
                        mask = mask * mask * (3f - 2f * mask);
                        mask = 0.3f + 0.7f * mask;

                        dst[i] = new Color32(dst[i].r, dst[i].g, dst[i].b, (byte)(dst[i].a * mask));
                    }
                }

                ReplaceTexture(dst, width, height, "WoodsFrostCollage", key);
                Log.Info("frost: snowflake collage built (" + count + " flakes, " + width + "x" + height + ", " + key + ")");
            }
            catch (Exception e)
            {
                Log.Error("frost: collage build failed", e);
                _snowflakePath = null;
            }
        }

        /// <summary>把 [0,1] 的随机数向 0/1 两端推，bias=0 为均匀，bias=1 极度贴边。</summary>
        private static float BiasToEdge(float t, float bias)
        {
            float half = 0.5f;
            float dist = t < half ? t : 1f - t;      // 0 中心 .. 0.5 边缘
            float normalised = dist / half;          // 0..1
            float pushed = Mathf.Pow(normalised, 1f + 2f * bias);
            float newDist = pushed * half;
            return t < half ? newDist : 1f - newDist;
        }
        // 3) 程序生成
        private static void BuildProcedural()
        {
            string key = "proc|" + _current.ShapeKey();
            if (_texture != null && _textureKey == key) return;

            try
            {
                float coverage = _current.Coverage;
                float softness = _current.Softness;

                Color32[] pixels = new Color32[ProcSize * ProcSize];
                float invDiag = 1f / Mathf.Sqrt(0.5f * 0.5f + 0.5f * 0.5f);

                for (int y = 0; y < ProcSize; y++)
                {
                    for (int x = 0; x < ProcSize; x++)
                    {
                        float u = (x + 0.5f) / ProcSize;
                        float v = (y + 0.5f) / ProcSize;

                        float du = u - 0.5f;
                        float dv = v - 0.5f;
                        float d = Mathf.Sqrt(du * du + dv * dv) * invDiag;

                        float edge = Mathf.InverseLerp(coverage * 0.85f, coverage + 0.55f, d);
                        edge = edge * edge * (3f - 2f * edge);

                        if (edge <= 0.001f)
                        {
                            pixels[y * ProcSize + x] = new Color32(255, 255, 255, 0);
                            continue;
                        }

                        float n = 0f;
                        float amp = 1f;
                        float freq = 6f;
                        float total = 0f;

                        for (int octave = 0; octave < 4; octave++)
                        {
                            n += amp * Mathf.PerlinNoise(u * freq + octave * 13.7f, v * freq + octave * 7.3f);
                            total += amp;
                            amp *= 0.5f;
                            freq *= 2f;
                        }

                        n /= Mathf.Max(total, 0.0001f);

                        float crystal = Mathf.InverseLerp(0.42f, 0.78f, n);
                        crystal = crystal * crystal * (3f - 2f * crystal);

                        float alpha = edge * (0.45f + 0.55f * crystal) * (1.1f - 0.35f * softness);
                        pixels[y * ProcSize + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha) * 255f));
                    }
                }

                ReplaceTexture(pixels, ProcSize, "WoodsFrost", key);
                Log.Info("frost: crystal texture rebuilt (" + key + ")");
            }
            catch (Exception e)
            {
                Log.Error("frost: texture build failed", e);
            }
        }

        private static void ReplaceTexture(Color32[] pixels, int size, string name, string key)
        {
            ReplaceTexture(pixels, size, size, name, key);
        }

        private static void ReplaceTexture(Color32[] pixels, int width, int height, string name, string key)
        {
            if (_texture != null)
            {
                UnityEngine.Object.Destroy(_texture);
                _texture = null;
            }

            Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = name
            };

            texture.SetPixels32(pixels);
            texture.Apply(false, false);

            _texture = texture;
            _textureKey = key;
        }

        private static int StableHash(string text)
        {
            unchecked
            {
                int hash = 17;
                foreach (char c in text)
                {
                    hash = hash * 31 + c;
                }
                return hash;
            }
        }
    }
}
