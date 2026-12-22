using System;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace JungleStudyCore
{
    /// <summary>
    /// 隔玻璃观看参数（镜头前的一层玻璃，不含窗框）。
    ///   "glass": 0.6
    ///   "glass": 0
    ///   "glass": {"strength":0.6,"color":[0.74,0.86,0.82],"reflection":0.4,"dirt":0.35,"refraction":0.25}
    /// </summary>
    internal sealed class GlassSpec
    {
        public const float DefaultStrength = 0.6f;
        public const float DefaultReflection = 0.4f;
        public const float DefaultDirt = 0.35f;
        public const float DefaultRefraction = 0.25f;
        public const float DefaultBlocks = 0.45f;
        public const float DefaultParallax = 0.02f;   // 每 1 个世界单位位移对应的屏幕比例
        public const int DefaultBlockCount = 14;
        public const float DefaultBlockAngle = 0f;
        public const float DefaultBlockWidthMin = 0.05f;
        public const float DefaultBlockWidthMax = 0.21f;
        public const float DefaultBlockHeightMin = 0.04f;
        public const float DefaultBlockHeightMax = 0.14f;

        public static readonly Color DefaultColor = new Color(0.74f, 0.86f, 0.82f, 1f);

        public float Strength;
        public Color Color = DefaultColor;
        public float Reflection = DefaultReflection;
        public float Dirt = DefaultDirt;
        public float Refraction = DefaultRefraction;

        /// <summary>白色块状反光强度（模拟映出的窗框/墙亮部，遮挡内部场景）。</summary>
        public float Blocks = DefaultBlocks;

        /// <summary>
        /// 视差灵敏度：相机每移动 1 个世界单位，反光块偏移多少「屏幕比例」。
        /// 0 = 完全不动；0.005 = 极轻微；0.02 = 默认；0.05 以上 = 很敏感。
        /// </summary>
        public float Parallax = DefaultParallax;

        // 反光块几何
        public int BlockCount = DefaultBlockCount;
        public float BlockAngle = DefaultBlockAngle;
        public float BlockWidthMin = DefaultBlockWidthMin;
        public float BlockWidthMax = DefaultBlockWidthMax;
        public float BlockHeightMin = DefaultBlockHeightMin;
        public float BlockHeightMax = DefaultBlockHeightMax;
        public bool BlockRound;      // true = 圆角/椭圆感，false = 硬边矩形

        public bool IsClear { get { return Strength <= 0.0001f; } }

        public static GlassSpec Clear()
        {
            return new GlassSpec
            {
                Strength = 0f,
                Color = DefaultColor,
                Reflection = DefaultReflection,
                Dirt = DefaultDirt,
                Refraction = DefaultRefraction,
                Blocks = DefaultBlocks,
                Parallax = DefaultParallax,
                BlockCount = DefaultBlockCount,
                BlockAngle = DefaultBlockAngle,
                BlockWidthMin = DefaultBlockWidthMin,
                BlockWidthMax = DefaultBlockWidthMax,
                BlockHeightMin = DefaultBlockHeightMin,
                BlockHeightMax = DefaultBlockHeightMax
            };
        }

        public static GlassSpec Parse(JToken token, out string error)
        {
            error = null;
            if (token == null) { error = "null"; return null; }

            if (token.Type == JTokenType.Boolean)
            {
                return (bool)token ? Create(DefaultStrength) : Clear();
            }

            if (token.Type == JTokenType.Integer || token.Type == JTokenType.Float ||
                token.Type == JTokenType.String)
            {
                float s;
                if (!VignetteSpec.TryFloat(token, out s)) { error = "not a number"; return null; }
                return Create(s);
            }

            JObject obj = token as JObject;
            if (obj == null) { error = "expected number or object, got " + token.Type; return null; }

            GlassSpec spec = new GlassSpec { Strength = DefaultStrength, Color = DefaultColor };

            foreach (JProperty prop in obj.Properties())
            {
                string name = prop.Name;
                float v;

                if (string.Equals(name, "color", StringComparison.OrdinalIgnoreCase))
                {
                    Color c;
                    if (TryColor(prop.Value, out c)) spec.Color = c;
                }
                else if (string.Equals(name, "strength", StringComparison.OrdinalIgnoreCase))
                {
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Strength = v;
                }
                else if (string.Equals(name, "reflection", StringComparison.OrdinalIgnoreCase))
                {
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Reflection = v;
                }
                else if (string.Equals(name, "dirt", StringComparison.OrdinalIgnoreCase))
                {
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Dirt = v;
                }
                else if (string.Equals(name, "refraction", StringComparison.OrdinalIgnoreCase))
                {
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Refraction = v;
                }
                else if (string.Equals(name, "blocks", StringComparison.OrdinalIgnoreCase))
                {
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Blocks = v;
                }
                else if (string.Equals(name, "parallax", StringComparison.OrdinalIgnoreCase))
                {
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Parallax = v;
                }
                else if (string.Equals(name, "blockCount", StringComparison.OrdinalIgnoreCase))
                {
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.BlockCount = Mathf.RoundToInt(v);
                }
                else if (string.Equals(name, "blockAngle", StringComparison.OrdinalIgnoreCase))
                {
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.BlockAngle = v;
                }
                else if (string.Equals(name, "blockWidth", StringComparison.OrdinalIgnoreCase))
                {
                    float lo, hi;
                    if (TryRange(prop.Value, out lo, out hi)) { spec.BlockWidthMin = lo; spec.BlockWidthMax = hi; }
                }
                else if (string.Equals(name, "blockHeight", StringComparison.OrdinalIgnoreCase))
                {
                    float lo, hi;
                    if (TryRange(prop.Value, out lo, out hi)) { spec.BlockHeightMin = lo; spec.BlockHeightMax = hi; }
                }
                else if (string.Equals(name, "blockShape", StringComparison.OrdinalIgnoreCase))
                {
                    string shape = prop.Value.Type == JTokenType.String ? (string)prop.Value : "";
                    spec.BlockRound = string.Equals(shape, "round", StringComparison.OrdinalIgnoreCase) ||
                                      string.Equals(shape, "blob", StringComparison.OrdinalIgnoreCase);
                }
            }

            return spec.Sanitised();
        }

        private static GlassSpec Create(float strength)
        {
            return new GlassSpec { Strength = strength }.Sanitised();
        }

        /// <summary>接受单个数字或 [min,max] 数组。</summary>
        private static bool TryRange(JToken token, out float min, out float max)
        {
            min = 0f;
            max = 0f;

            JArray array = token as JArray;

            if (array != null)
            {
                if (array.Count < 2) return false;

                float lo, hi;
                if (!VignetteSpec.TryFloat(array[0], out lo) || !VignetteSpec.TryFloat(array[1], out hi)) return false;

                min = Mathf.Min(lo, hi);
                max = Mathf.Max(lo, hi);
                return true;
            }

            float single;
            if (!VignetteSpec.TryFloat(token, out single)) return false;

            min = single;
            max = single;
            return true;
        }

        private static bool TryColor(JToken token, out Color color)
        {
            color = DefaultColor;

            if (token.Type == JTokenType.String)
            {
                return VignetteSpec.TryHexColor((string)token, out color);
            }
            JArray array = token as JArray;
            if (array == null || array.Count < 3) return false;

            float r, g, b;
            if (!VignetteSpec.TryFloat(array[0], out r) ||
                !VignetteSpec.TryFloat(array[1], out g) ||
                !VignetteSpec.TryFloat(array[2], out b))
            {
                return false;
            }

            if (r > 1f || g > 1f || b > 1f)
            {
                r /= 255f; g /= 255f; b /= 255f;
            }

            color = new Color(Mathf.Clamp01(r), Mathf.Clamp01(g), Mathf.Clamp01(b), 1f);
            return true;
        }

        public GlassSpec Sanitised()
        {
            Strength = Mathf.Clamp01(Strength);
            Reflection = Mathf.Clamp01(Reflection);
            Dirt = Mathf.Clamp01(Dirt);
            Refraction = Mathf.Clamp01(Refraction);
            Blocks = Mathf.Clamp01(Blocks);
            Parallax = Mathf.Clamp(Parallax, 0f, 0.5f);
            BlockCount = Mathf.Clamp(BlockCount, 0, 80);
            BlockAngle = Mathf.Clamp(BlockAngle, -90f, 90f);
            BlockWidthMin = Mathf.Clamp(BlockWidthMin, 0.005f, 1f);
            BlockWidthMax = Mathf.Clamp(BlockWidthMax, 0.005f, 1f);
            BlockHeightMin = Mathf.Clamp(BlockHeightMin, 0.005f, 1f);
            BlockHeightMax = Mathf.Clamp(BlockHeightMax, 0.005f, 1f);

            if (BlockWidthMin > BlockWidthMax) { float tmp = BlockWidthMin; BlockWidthMin = BlockWidthMax; BlockWidthMax = tmp; }
            if (BlockHeightMin > BlockHeightMax) { float tmp = BlockHeightMin; BlockHeightMin = BlockHeightMax; BlockHeightMax = tmp; }
            Color = new Color(Mathf.Clamp01(Color.r), Mathf.Clamp01(Color.g), Mathf.Clamp01(Color.b), 1f);
            return this;
        }

        public override string ToString()
        {
            return "strength=" + Strength.ToString("0.##") +
                   " color=" + Color.r.ToString("0.##") + "," + Color.g.ToString("0.##") + "," + Color.b.ToString("0.##") +
                   " reflection=" + Reflection.ToString("0.##") +
                   " dirt=" + Dirt.ToString("0.##") +
                   " refraction=" + Refraction.ToString("0.##") +
                   " blocks=" + Blocks.ToString("0.##") +
                   " parallax=" + Parallax.ToString("0.##");
        }
    }
}
