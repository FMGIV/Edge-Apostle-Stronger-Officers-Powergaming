using System;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace JungleStudyCore
{
    /// <summary>
    /// 暗角参数。JSON 写法三选一：
    ///   "vignette": 0                       -> 解除
    ///   "vignette": 0.6                     -> 只设强度，其余取默认
    ///   "vignette": {"strength":0.6,"radius":0.85,"softness":0.4,"color":[0,0,0]}
    /// </summary>
    internal sealed class VignetteSpec
    {
        public const float DefaultStrength = 0.6f;
        public const float DefaultRadius = 0.85f;
        public const float DefaultSoftness = 0.4f;

        public float Strength;
        public float Radius = DefaultRadius;
        public float Softness = DefaultSoftness;
        public Color Color = Color.black;

        public bool IsClear { get { return Strength <= 0.0001f; } }

        public static VignetteSpec Clear()
        {
            return new VignetteSpec { Strength = 0f, Radius = DefaultRadius, Softness = DefaultSoftness, Color = Color.black };
        }

        public static VignetteSpec Parse(JToken value, out string error)
        {
            error = null;
            if (value == null) { error = "null"; return null; }

            if (value.Type == JTokenType.Boolean)
            {
                return (bool)value ? Create(DefaultStrength) : Clear();
            }

            if (value.Type == JTokenType.Integer || value.Type == JTokenType.Float ||
                value.Type == JTokenType.String)
            {
                float s;
                if (!TryFloat(value, out s)) { error = "not a number"; return null; }
                return Create(s);
            }

            JObject obj = value as JObject;
            if (obj == null) { error = "expected number or object, got " + value.Type; return null; }

            VignetteSpec spec = new VignetteSpec
            {
                Strength = ReadFloat(obj, "strength", DefaultStrength),
                Radius = ReadFloat(obj, "radius", DefaultRadius),
                Softness = ReadFloat(obj, "softness", DefaultSoftness),
                Color = ReadColor(obj)
            };

            return spec.Sanitised();
        }

        private static VignetteSpec Create(float strength)
        {
            return new VignetteSpec
            {
                Strength = strength,
                Radius = DefaultRadius,
                Softness = DefaultSoftness,
                Color = Color.black
            }.Sanitised();
        }

        private static float ReadFloat(JObject obj, string name, float fallback)
        {
            JToken token;
            if (!TryGetProperty(obj, name, out token)) return fallback;

            float v;
            return TryFloat(token, out v) ? v : fallback;
        }

        private static Color ReadColor(JObject obj)
        {
            JToken token;
            if (!TryGetProperty(obj, "color", out token)) return Color.black;

            if (token.Type == JTokenType.String)
            {
                Color parsed;
                return TryHexColor((string)token, out parsed) ? parsed : Color.black;
            }

            JArray arr = token as JArray;
            if (arr == null || arr.Count < 3) return Color.black;

            float r, g, b;
            if (!TryFloat(arr[0], out r) || !TryFloat(arr[1], out g) || !TryFloat(arr[2], out b))
            {
                return Color.black;
            }

            // 允许 0~1 或 0~255 两种写法
            if (r > 1f || g > 1f || b > 1f)
            {
                r /= 255f; g /= 255f; b /= 255f;
            }

            return new Color(Mathf.Clamp01(r), Mathf.Clamp01(g), Mathf.Clamp01(b), 1f);
        }

        private static bool TryGetProperty(JObject obj, string name, out JToken token)
        {
            foreach (JProperty prop in obj.Properties())
            {
                if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    token = prop.Value;
                    return true;
                }
            }

            token = null;
            return false;
        }

        /// <summary>瑙ｆ瀽 "#RRGGBB" 鎴?"RRGGBB"锛堜篃鎺ュ彈 "#RGB" 缂╁啓锛変负涓嶉€忔槑棰滆壊銆?/summary>
        public static bool TryHexColor(string text, out Color color)
        {
            color = Color.black;
            if (string.IsNullOrEmpty(text)) return false;

            string s = text.Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length == 3) s = "" + s[0] + s[0] + s[1] + s[1] + s[2] + s[2];
            if (s.Length != 6) return false;

            int r, g, b;
            System.Globalization.NumberStyles style = System.Globalization.NumberStyles.HexNumber;
            System.IFormatProvider invariant = System.Globalization.CultureInfo.InvariantCulture;

            if (!int.TryParse(s.Substring(0, 2), style, invariant, out r)) return false;
            if (!int.TryParse(s.Substring(2, 2), style, invariant, out g)) return false;
            if (!int.TryParse(s.Substring(4, 2), style, invariant, out b)) return false;

            color = new Color(r / 255f, g / 255f, b / 255f, 1f);
            return true;
        }

        public static bool TryFloat(JToken token, out float value)
        {
            value = 0f;
            if (token == null) return false;

            switch (token.Type)
            {
                case JTokenType.Integer:
                    value = (float)(long)token;
                    return true;
                case JTokenType.Float:
                    value = (float)(double)token;
                    return true;
                case JTokenType.String:
                    return float.TryParse((string)token, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out value);
                default:
                    return false;
            }
        }

        public VignetteSpec Sanitised()
        {
            Strength = Mathf.Clamp01(Strength);
            Radius = Mathf.Clamp(Radius, 0.05f, 1.4f);
            Softness = Mathf.Clamp(Softness, 0.02f, 1f);
            Color = new Color(Mathf.Clamp01(Color.r), Mathf.Clamp01(Color.g), Mathf.Clamp01(Color.b), 1f);
            return this;
        }

        public string ShapeKey()
        {
            return Radius.ToString("0.###") + "|" + Softness.ToString("0.###") + "|" +
                   Color.r.ToString("0.###") + "|" + Color.g.ToString("0.###") + "|" + Color.b.ToString("0.###");
        }

        public override string ToString()
        {
            return "strength=" + Strength.ToString("0.##") +
                   " radius=" + Radius.ToString("0.##") +
                   " softness=" + Softness.ToString("0.##") +
                   " color=" + Color.r.ToString("0.##") + "," + Color.g.ToString("0.##") + "," + Color.b.ToString("0.##");
        }
    }
}
