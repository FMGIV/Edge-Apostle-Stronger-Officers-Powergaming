using System;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace JungleStudyCore
{
    /// <summary>
    /// 镜头光晕（AE Optical Flares 风格）参数。
    ///   "flare": 1.0            -> 只用亮度，其余取默认
    ///   "flare": 0              -> 解除
    ///   "flare": {"position":[0.72,0.28], "color":[1,0.88,0.62], "brightness":1.0,
    ///             "size":0.5, "streak":0.5, "ghosts":4, "softness":0.5,
    ///             "flicker":0.25, "rainbow":true, "hexagon":true}
    /// position 为屏幕归一化坐标，原点左上。
    /// </summary>
    internal sealed class FlareSpec
    {
        public const float DefaultBrightness = 1.0f;
        public const float DefaultSize = 0.5f;
        public const float DefaultStreak = 0.5f;
        public const float DefaultSoftness = 0.5f;
        public const float DefaultFlicker = 0.25f;
        public const int DefaultGhosts = 4;

        public static readonly Color DefaultColor = new Color(1.0f, 0.88f, 0.62f, 1f);
        public static readonly Vector2 DefaultPosition = new Vector2(0.72f, 0.28f);

        public Vector2 Position = DefaultPosition;
        public Color Color = DefaultColor;
        public float Brightness;
        public float Size = DefaultSize;
        public float Streak = DefaultStreak;
        public int Ghosts = DefaultGhosts;
        public float Softness = DefaultSoftness;
        public float Flicker = DefaultFlicker;
        public bool Rainbow = true;
        public bool Hexagon = true;

        public bool IsClear { get { return Brightness <= 0.0001f; } }

        public static FlareSpec Clear()
        {
            return new FlareSpec
            {
                Position = DefaultPosition,
                Color = DefaultColor,
                Brightness = 0f,
                Size = DefaultSize,
                Streak = DefaultStreak,
                Ghosts = DefaultGhosts,
                Softness = DefaultSoftness,
                Flicker = DefaultFlicker,
                Rainbow = true,
                Hexagon = true
            };
        }

        public static FlareSpec Parse(JToken token, out string error)
        {
            error = null;
            if (token == null) { error = "null"; return null; }

            if (token.Type == JTokenType.Boolean)
            {
                return (bool)token ? Create(DefaultBrightness) : Clear();
            }

            if (token.Type == JTokenType.Integer || token.Type == JTokenType.Float ||
                token.Type == JTokenType.String)
            {
                float b;
                if (!VignetteSpec.TryFloat(token, out b)) { error = "not a number"; return null; }
                return Create(b);
            }

            JObject obj = token as JObject;
            if (obj == null) { error = "expected number or object, got " + token.Type; return null; }

            FlareSpec spec = new FlareSpec
            {
                Brightness = DefaultBrightness,
                Position = DefaultPosition,
                Color = DefaultColor,
                Size = DefaultSize,
                Streak = DefaultStreak,
                Ghosts = DefaultGhosts,
                Softness = DefaultSoftness,
                Flicker = DefaultFlicker,
                Rainbow = true,
                Hexagon = true
            };

            foreach (JProperty prop in obj.Properties())
            {
                string name = prop.Name;

                if (string.Equals(name, "position", StringComparison.OrdinalIgnoreCase))
                {
                    Vector2 p;
                    if (TryVector2(prop.Value, out p)) spec.Position = p;
                }
                else if (string.Equals(name, "color", StringComparison.OrdinalIgnoreCase))
                {
                    Color c;
                    if (TryColor(prop.Value, out c)) spec.Color = c;
                }
                else if (string.Equals(name, "brightness", StringComparison.OrdinalIgnoreCase))
                {
                    float v;
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Brightness = v;
                }
                else if (string.Equals(name, "size", StringComparison.OrdinalIgnoreCase))
                {
                    float v;
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Size = v;
                }
                else if (string.Equals(name, "streak", StringComparison.OrdinalIgnoreCase))
                {
                    float v;
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Streak = v;
                }
                else if (string.Equals(name, "ghosts", StringComparison.OrdinalIgnoreCase))
                {
                    float v;
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Ghosts = Mathf.RoundToInt(v);
                }
                else if (string.Equals(name, "softness", StringComparison.OrdinalIgnoreCase))
                {
                    float v;
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Softness = v;
                }
                else if (string.Equals(name, "flicker", StringComparison.OrdinalIgnoreCase))
                {
                    float v;
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Flicker = v;
                }
                else if (string.Equals(name, "rainbow", StringComparison.OrdinalIgnoreCase))
                {
                    if (prop.Value.Type == JTokenType.Boolean) spec.Rainbow = (bool)prop.Value;
                }
                else if (string.Equals(name, "hexagon", StringComparison.OrdinalIgnoreCase))
                {
                    if (prop.Value.Type == JTokenType.Boolean) spec.Hexagon = (bool)prop.Value;
                }
            }

            return spec.Sanitised();
        }

        private static FlareSpec Create(float brightness)
        {
            return new FlareSpec { Brightness = brightness }.Sanitised();
        }

        private static bool TryVector2(JToken token, out Vector2 value)
        {
            value = DefaultPosition;

            JArray array = token as JArray;
            if (array == null || array.Count < 2) return false;

            float x, y;
            if (!VignetteSpec.TryFloat(array[0], out x) || !VignetteSpec.TryFloat(array[1], out y)) return false;

            value = new Vector2(x, y);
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

        public FlareSpec Sanitised()
        {
            Brightness = Mathf.Clamp(Brightness, 0f, 3f);
            Position = new Vector2(Mathf.Clamp01(Position.x), Mathf.Clamp01(Position.y));
            Size = Mathf.Clamp(Size, 0.05f, 2f);
            Streak = Mathf.Clamp01(Streak);
            Ghosts = Mathf.Clamp(Ghosts, 0, 8);
            Softness = Mathf.Clamp(Softness, 0.05f, 1f);
            Flicker = Mathf.Clamp01(Flicker);
            Color = new Color(Mathf.Clamp01(Color.r), Mathf.Clamp01(Color.g), Mathf.Clamp01(Color.b), 1f);
            return this;
        }

        public string TextureKey()
        {
            return Softness.ToString("0.###");
        }

        public override string ToString()
        {
            return "pos=" + Position.x.ToString("0.##") + "," + Position.y.ToString("0.##") +
                   " color=" + Color.r.ToString("0.##") + "," + Color.g.ToString("0.##") + "," + Color.b.ToString("0.##") +
                   " brightness=" + Brightness.ToString("0.##") +
                   " size=" + Size.ToString("0.##") +
                   " streak=" + Streak.ToString("0.##") +
                   " ghosts=" + Ghosts +
                   " softness=" + Softness.ToString("0.##") +
                   " flicker=" + Flicker.ToString("0.##") +
                   " rainbow=" + Rainbow +
                   " hexagon=" + Hexagon;
        }
    }
}
