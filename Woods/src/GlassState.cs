using System;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace JungleStudyCore
{
    /// <summary>
    /// 隔玻璃状态（常驻、随存档）。三张程序贴图：
    /// 边缘反光（斜向柔带）、灰尘污渍（稀疏斑点 + 大块污迹）、边缘厚度遮罩。
    /// </summary>
    internal static class GlassState
    {
        private const int TexSize = 256;
        private const float SmoothingSeconds = 0.35f;

        private static GlassSpec _current = GlassSpec.Clear();
        private static float _display;
        private static float _target;

        private static Texture2D _sheen;
        private static Texture2D _dirt;
        private static Texture2D _edgeMask;
        private static Texture2D _blocks;
        private static bool _built;

        private static bool _hasBaseline;
        private static Vector3 _cameraBaseline;

        private static float _time;
        private static Vector2 _dirtOffset;

        public static bool HasEffect { get { return _display > 0.002f; } }
        public static GlassSpec Current { get { return _current; } }
        public static float Alpha { get { return Mathf.Clamp01(_display); } }

        public static Texture2D Sheen { get { return _sheen; } }
        public static Texture2D Dirt { get { return _dirt; } }
        public static Texture2D EdgeMask { get { return _edgeMask; } }
        public static Texture2D Blocks { get { return _blocks; } }

        /// <summary>白色块状反光的 UV 位移：完全由相机位置变化驱动（相机不动则不动）。</summary>
        public static Vector2 BlocksOffset
        {
            get
            {
                Camera camera = Camera.main;
                if (camera == null) return Vector2.zero;

                if (!_hasBaseline)
                {
                    _cameraBaseline = camera.transform.position;
                    _hasBaseline = true;
                    return Vector2.zero;
                }

                Vector3 delta = camera.transform.position - _cameraBaseline;

                // Parallax 直接就是「每单位位移对应的屏幕比例」，低端刻度更细腻
                return new Vector2(delta.x * _current.Parallax, delta.y * _current.Parallax);
            }
        }
        public static Vector2 DirtOffset { get { return _dirtOffset; } }

        public static void Apply(GlassSpec spec)
        {
            if (spec == null) return;

            _current = spec;
            _target = spec.Strength;
            _hasBaseline = false;
            EnsureTextures();
            EnsureBlocks();

            Log.Info("glass: set -> " + spec);
        }

        public static JObject Snapshot()
        {
            if (_current == null || _current.IsClear) return null;

            return new JObject
            {
                { "strength", _current.Strength },
                { "color", new JArray(_current.Color.r, _current.Color.g, _current.Color.b) },
                { "reflection", _current.Reflection },
                { "dirt", _current.Dirt },
                { "refraction", _current.Refraction },
                { "blocks", _current.Blocks },
                { "parallax", _current.Parallax },
                { "blockCount", _current.BlockCount },
                { "blockAngle", _current.BlockAngle },
                { "blockWidth", new JArray(_current.BlockWidthMin, _current.BlockWidthMax) },
                { "blockHeight", new JArray(_current.BlockHeightMin, _current.BlockHeightMax) },
                { "blockShape", _current.BlockRound ? "round" : "rect" }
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
            GlassSpec spec = GlassSpec.Parse(token, out error);

            if (spec == null)
            {
                Log.Warn("glass: restore failed (" + error + ")");
                Reset();
                return;
            }

            _current = spec;
            _target = spec.Strength;
            _display = spec.Strength;
            EnsureTextures();
            EnsureBlocks();

            Log.Info("glass: restored from save -> " + spec);
        }

        public static void Reset()
        {
            _current = GlassSpec.Clear();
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

            // 污渍极缓慢漂移，模拟视线/玻璃的细微变化
            float drift = _current.Refraction * 0.002f;
            _dirtOffset = new Vector2(
                Mathf.Sin(_time * 0.07f) * drift,
                Mathf.Cos(_time * 0.05f) * drift);
        }

        private static void EnsureTextures()
        {
            if (_built) return;

            try
            {
                _sheen = BuildSheen();
                _dirt = BuildDirt();
                _edgeMask = BuildEdgeMask();

                _built = true;
                Log.Info("glass: textures built");
            }
            catch (Exception e)
            {
                Log.Error("glass: texture build failed", e);
            }
        }

        /// <summary>边缘反光：自左上到右下的柔光带，中间基本透明。</summary>
        private static Texture2D BuildSheen()
        {
            Color32[] pixels = new Color32[TexSize * TexSize];

            for (int y = 0; y < TexSize; y++)
            {
                for (int x = 0; x < TexSize; x++)
                {
                    float u = (float)x / (TexSize - 1);
                    float v = (float)y / (TexSize - 1);

                    // 一条斜向宽带
                    float band = Mathf.Abs((u * 0.65f + v * 0.35f) - 0.28f);
                    float a = Mathf.Clamp01(1f - band / 0.16f);
                    a = a * a * 0.55f;

                    // 只让靠近边缘的部分有反光
                    float edge = Mathf.Max(Mathf.Abs(u - 0.5f) * 2f, Mathf.Abs(v - 0.5f) * 2f);
                    a *= Mathf.Pow(Mathf.Clamp01(edge), 1.6f);

                    pixels[y * TexSize + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
                }
            }

            return Wrap(pixels, TexSize, TexSize, "GlassSheen", TextureWrapMode.Clamp);
        }

        /// <summary>灰尘与污渍：稀疏亮点 + 大块低频污迹。</summary>
        private static Texture2D BuildDirt()
        {
            Color32[] pixels = new Color32[TexSize * TexSize];
            System.Random rng = new System.Random(20261213);

            for (int y = 0; y < TexSize; y++)
            {
                float v = (float)y / (TexSize - 1);

                for (int x = 0; x < TexSize; x++)
                {
                    float u = (float)x / (TexSize - 1);

                    // 大块污迹：低频噪声
                    float n = Mathf.PerlinNoise(u * 4f, v * 4f);
                    float smudge = Mathf.Clamp01((n - 0.55f) / 0.45f) * 0.5f;

                    // 细碎灰尘点
                    float speck = (float)rng.NextDouble() > 0.985f ? 0.5f : 0f;

                    float a = Mathf.Clamp01(smudge + speck);

                    pixels[y * TexSize + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }

            return Wrap(pixels, TexSize, TexSize, "GlassDirt", TextureWrapMode.Repeat);
        }

        /// <summary>边缘厚度遮罩：越靠边越厚，制造玻璃边缘的折射/发白感。</summary>
        private static Texture2D BuildEdgeMask()
        {
            Color32[] pixels = new Color32[TexSize * TexSize];

            for (int y = 0; y < TexSize; y++)
            {
                for (int x = 0; x < TexSize; x++)
                {
                    float u = (float)x / (TexSize - 1);
                    float v = (float)y / (TexSize - 1);

                    float edge = Mathf.Max(Mathf.Abs(u - 0.5f) * 2f, Mathf.Abs(v - 0.5f) * 2f);
                    float a = Mathf.Pow(Mathf.Clamp01(edge), 3f);

                    pixels[y * TexSize + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
                }
            }

            return Wrap(pixels, TexSize, TexSize, "GlassEdge", TextureWrapMode.Clamp);
        }

        /// <summary>块状反光的生成键：参数变化时才重建贴图。</summary>
        private static string BlocksKey(GlassSpec spec)
        {
            return spec.BlockCount + "|" + spec.BlockAngle.ToString("0.##") + "|" +
                   spec.BlockWidthMin.ToString("0.###") + "|" + spec.BlockWidthMax.ToString("0.###") + "|" +
                   spec.BlockHeightMin.ToString("0.###") + "|" + spec.BlockHeightMax.ToString("0.###") + "|" +
                   spec.BlockRound;
        }

        private static string _blocksKey;

        private static void EnsureBlocks()
        {
            GlassSpec spec = _current;
            string key = BlocksKey(spec);

            if (_blocks != null && _blocksKey == key) return;

            try
            {
                if (_blocks != null) UnityEngine.Object.Destroy(_blocks);

                _blocks = BuildBlocks(spec);
                _blocksKey = key;

                Log.Info("glass: blocks rebuilt (" + spec.BlockCount + " blocks, angle=" +
                         spec.BlockAngle.ToString("0.#") + ", w=" +
                         spec.BlockWidthMin.ToString("0.##") + "~" + spec.BlockWidthMax.ToString("0.##") + ", h=" +
                         spec.BlockHeightMin.ToString("0.##") + "~" + spec.BlockHeightMax.ToString("0.##") + ")");
            }
            catch (Exception e)
            {
                Log.Warn("glass: blocks rebuild failed :: " + e.Message);
            }
        }

        /// <summary>
        /// 白色块状反光：按参数生成不规则白色方块（可旋转），柔边、可平铺。
        /// 位置按环绕距离计算，因此贴图左右上下无缝。
        /// </summary>
        private static Texture2D BuildBlocks(GlassSpec spec)
        {
            int count = Mathf.Max(spec.BlockCount, 0);
            if (count == 0) return null;

            float[] cx = new float[count];
            float[] cy = new float[count];
            float[] halfW = new float[count];
            float[] halfH = new float[count];
            float[] strength = new float[count];

            System.Random rng = new System.Random(20261214);

            for (int i = 0; i < count; i++)
            {
                cx[i] = (float)rng.NextDouble();
                cy[i] = (float)rng.NextDouble();
                halfW[i] = Mathf.Lerp(spec.BlockWidthMin, spec.BlockWidthMax, (float)rng.NextDouble()) * 0.5f;
                halfH[i] = Mathf.Lerp(spec.BlockHeightMin, spec.BlockHeightMax, (float)rng.NextDouble()) * 0.5f;
                strength[i] = 0.55f + (float)rng.NextDouble() * 0.45f;
            }

            // blockAngle 是「屏幕上的真实角度」；在 UV 空间旋转需要按宽高比换算，
            // 否则 16:9 画面上 45 度看起来只有约 29 度。
            float screenAspect = Screen.height > 0 ? Screen.width / (float)Screen.height : 16f / 9f;
            float angleRad = Mathf.Atan(Mathf.Tan(spec.BlockAngle * Mathf.Deg2Rad) * screenAspect);
            float cos = Mathf.Cos(angleRad);
            float sin = Mathf.Sin(angleRad);

            float softness = spec.BlockRound ? 0.06f : 0.015f;

            Color32[] pixels = new Color32[TexSize * TexSize];

            for (int y = 0; y < TexSize; y++)
            {
                float v = (float)y / (TexSize - 1);

                for (int x = 0; x < TexSize; x++)
                {
                    float u = (float)x / (TexSize - 1);
                    float best = 0f;

                    for (int i = 0; i < count; i++)
                    {
                        // 环绕距离：保证平铺时边界连续
                        float dx = u - cx[i];
                        dx -= Mathf.Round(dx);
                        float dy = v - cy[i];
                        dy -= Mathf.Round(dy);

                        // 旋转到方块本地坐标
                        float lx = dx * cos + dy * sin;
                        float ly = -dx * sin + dy * cos;

                        float coverX, coverY;

                        if (spec.BlockRound)
                        {
                            // 椭圆/圆角：用径向距离
                            float nx = lx / Mathf.Max(halfW[i], 0.0001f);
                            float ny = ly / Mathf.Max(halfH[i], 0.0001f);
                            float r = Mathf.Sqrt(nx * nx + ny * ny);
                            coverX = Mathf.Clamp01((1f - r) / softness);
                            coverY = 1f;
                        }
                        else
                        {
                            coverX = Mathf.Clamp01((halfW[i] - Mathf.Abs(lx)) / softness);
                            coverY = Mathf.Clamp01((halfH[i] - Mathf.Abs(ly)) / softness);
                        }

                        float cover = coverX * coverY * strength[i];
                        if (cover > best) best = cover;
                    }

                    pixels[y * TexSize + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(best) * 255f));
                }
            }

            return Wrap(pixels, TexSize, TexSize, "GlassBlocks", TextureWrapMode.Repeat);
        }

        private static Texture2D Wrap(Color32[] pixels, int width, int height, string name, TextureWrapMode wrapMode)
        {
            Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                wrapMode = wrapMode,
                filterMode = FilterMode.Bilinear,
                name = name
            };

            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            return texture;
        }
    }
}
