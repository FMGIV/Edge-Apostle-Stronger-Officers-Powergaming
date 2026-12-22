using System;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace JungleStudyCore
{
    /// <summary>
    /// 玻璃结霜参数。
    ///   "frost": 0.7
    ///   "frost": 0
    ///   "frost": {"strength":0.7,"coverage":0.45,"color":[0.85,0.93,1.0],"softness":0.5,"creep":0.3}
    /// </summary>
    internal sealed class FrostSpec
    {
        public const float DefaultStrength = 0.7f;
        public const float DefaultCoverage = 0.45f;
        public const float DefaultSoftness = 0.5f;
        public const float DefaultCreep = 0.3f;
        public const float DefaultBackground = 0.5f;
        public const int DefaultCount = 140;
        public const float DefaultSizeMin = 0.02f;
        public const float DefaultSizeMax = 0.07f;
        public const float DefaultEdgeBias = 0.65f;

        public static readonly Color DefaultColor = new Color(0.85f, 0.93f, 1.0f, 1f);

        public float Strength;
        public float Coverage = DefaultCoverage;
        public float Softness = DefaultSoftness;
        public float Creep = DefaultCreep;

        /// <summary>底层大图（images\frost.png）的不透明度倍率。</summary>
        public float Background = DefaultBackground;
        public Color Color = DefaultColor;

        // 雪花拼贴参数（需要 images\snowflake.png）
        public int Count = DefaultCount;
        public float SizeMin = DefaultSizeMin;
        public float SizeMax = DefaultSizeMax;
        public float EdgeBias = DefaultEdgeBias;

        public bool IsClear { get { return Strength <= 0.0001f; } }

        public static FrostSpec Clear()
        {
            return new FrostSpec
            {
                Strength = 0f,
                Coverage = DefaultCoverage,
                Softness = DefaultSoftness,
                Creep = DefaultCreep,
                Background = DefaultBackground,
                Color = DefaultColor,
                Count = DefaultCount,
                SizeMin = DefaultSizeMin,
                SizeMax = DefaultSizeMax,
                EdgeBias = DefaultEdgeBias
            };
        }

        public static FrostSpec Parse(JToken token, out string error)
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

            FrostSpec spec = new FrostSpec
            {
                Strength = DefaultStrength,
                Coverage = DefaultCoverage,
                Softness = DefaultSoftness,
                Creep = DefaultCreep,
                Background = DefaultBackground,
                Count = DefaultCount,
                SizeMin = DefaultSizeMin,
                SizeMax = DefaultSizeMax,
                EdgeBias = DefaultEdgeBias
            };

            foreach (JProperty prop in obj.Properties())
            {
                string name = prop.Name;

                if (string.Equals(name, "strength", StringComparison.OrdinalIgnoreCase))
                {
                    float v;
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Strength = v;
                }
                else if (string.Equals(name, "coverage", StringComparison.OrdinalIgnoreCase))
                {
                    float v;
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Coverage = v;
                }
                else if (string.Equals(name, "softness", StringComparison.OrdinalIgnoreCase))
                {
                    float v;
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Softness = v;
                }
                else if (string.Equals(name, "background", StringComparison.OrdinalIgnoreCase))
                {
                    float v;
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Background = v;
                }
                else if (string.Equals(name, "creep", StringComparison.OrdinalIgnoreCase))
                {
                    float v;
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Creep = v;
                }
                else if (string.Equals(name, "count", StringComparison.OrdinalIgnoreCase))
                {
                    float v;
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Count = Mathf.RoundToInt(v);
                }
                else if (string.Equals(name, "size", StringComparison.OrdinalIgnoreCase))
                {
                    JArray sizeArray = prop.Value as JArray;
                    if (sizeArray != null && sizeArray.Count >= 2)
                    {
                        float a, b;
                        if (VignetteSpec.TryFloat(sizeArray[0], out a) && VignetteSpec.TryFloat(sizeArray[1], out b))
                        {
                            spec.SizeMin = a;
                            spec.SizeMax = b;
                        }
                    }
                    else
                    {
                        float v;
                        if (VignetteSpec.TryFloat(prop.Value, out v))
                        {
                            spec.SizeMin = v;
                            spec.SizeMax = v;
                        }
                    }
                }
                else if (string.Equals(name, "edgeBias", StringComparison.OrdinalIgnoreCase))
                {
                    float v;
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.EdgeBias = v;
                }
                else if (string.Equals(name, "color", StringComparison.OrdinalIgnoreCase))
                {
                    Color parsed;
                    if (TryColor(prop.Value, out parsed)) spec.Color = parsed;
                }
            }

            return spec.Sanitised();
        }

        private static FrostSpec Create(float strength)
        {
            return new FrostSpec { Strength = strength }.Sanitised();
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

        public FrostSpec Sanitised()
        {
            Strength = Mathf.Clamp01(Strength);
            Coverage = Mathf.Clamp(Coverage, 0.05f, 1.2f);
            Softness = Mathf.Clamp(Softness, 0.05f, 1f);
            Creep = Mathf.Clamp01(Creep);
            Background = Mathf.Clamp01(Background);
            Count = Mathf.Clamp(Count, 10, 400);
            SizeMin = Mathf.Clamp(SizeMin, 0.005f, 0.4f);
            SizeMax = Mathf.Clamp(SizeMax, 0.005f, 0.4f);
            if (SizeMin > SizeMax) { float ts = SizeMin; SizeMin = SizeMax; SizeMax = ts; }
            EdgeBias = Mathf.Clamp01(EdgeBias);
            Color = new Color(Mathf.Clamp01(Color.r), Mathf.Clamp01(Color.g), Mathf.Clamp01(Color.b), 1f);
            return this;
        }

        public string ShapeKey()
        {
            return Coverage.ToString("0.###") + "|" + Softness.ToString("0.###") + "|" +
                   Count + "|" + SizeMin.ToString("0.###") + "|" + SizeMax.ToString("0.###") + "|" +
                   EdgeBias.ToString("0.###");
        }

        public override string ToString()
        {
            return "strength=" + Strength.ToString("0.##") +
                   " coverage=" + Coverage.ToString("0.##") +
                   " softness=" + Softness.ToString("0.##") +
                   " creep=" + Creep.ToString("0.##") +
                   " background=" + Background.ToString("0.##") +
                   " color=" + Color.r.ToString("0.##") + "," + Color.g.ToString("0.##") + "," + Color.b.ToString("0.##") +
                   " count=" + Count +
                   " size=" + SizeMin.ToString("0.##") + "~" + SizeMax.ToString("0.##") +
                   " edgeBias=" + EdgeBias.ToString("0.##");
        }
    }
}
