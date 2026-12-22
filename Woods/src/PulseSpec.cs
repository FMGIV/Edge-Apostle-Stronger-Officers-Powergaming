using System;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace JungleStudyCore
{
    /// <summary>
    /// 瞬态泛色参数：音效每响一下，画面四周泛一次色然后自动淡出。
    ///   "pulse": true / "red" / "black"
    ///   "pulse": { "color":[r,g,b], "strength":0.85, "duration":0.4 }
    /// </summary>
    internal sealed class PulseSpec
    {
        public const float DefaultStrength = 0.85f;
        public const float DefaultDuration = 0.4f;

        public static readonly Color DefaultColor = new Color(0.55f, 0.05f, 0.05f, 1f);

        public Color Color = DefaultColor;
        public float Strength = DefaultStrength;
        public float Duration = DefaultDuration;

        public static PulseSpec Parse(JToken token, out string error)
        {
            error = null;
            if (token == null) { error = "null"; return null; }

            if (token.Type == JTokenType.Boolean)
            {
                return (bool)token ? new PulseSpec() : null;
            }

            if (token.Type == JTokenType.String)
            {
                string text = (string)token;

                if (string.Equals(text, "red", StringComparison.OrdinalIgnoreCase)) return new PulseSpec();
                if (string.Equals(text, "black", StringComparison.OrdinalIgnoreCase))
                {
                    return new PulseSpec { Color = Color.black };
                }

                error = "unknown colour '" + text + "' (use true, \"red\", \"black\" or an object)";
                return null;
            }

            JObject obj = token as JObject;
            if (obj == null) { error = "expected bool, string or object, got " + token.Type; return null; }

            PulseSpec spec = new PulseSpec();

            foreach (JProperty prop in obj.Properties())
            {
                if (string.Equals(prop.Name, "color", StringComparison.OrdinalIgnoreCase))
                {
                    Color parsed;
                    if (TryColor(prop.Value, out parsed)) spec.Color = parsed;
                }
                else if (string.Equals(prop.Name, "strength", StringComparison.OrdinalIgnoreCase))
                {
                    float v;
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Strength = v;
                }
                else if (string.Equals(prop.Name, "duration", StringComparison.OrdinalIgnoreCase))
                {
                    float v;
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Duration = v;
                }
            }

            return spec.Sanitised();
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

        public PulseSpec Sanitised()
        {
            Strength = Mathf.Clamp01(Strength);
            Duration = Mathf.Clamp(Duration, 0.05f, 3f);
            return this;
        }

        public override string ToString()
        {
            return "color=" + Color.r.ToString("0.##") + "," + Color.g.ToString("0.##") + "," + Color.b.ToString("0.##") +
                   " strength=" + Strength.ToString("0.##") +
                   " duration=" + Duration.ToString("0.##");
        }
    }
}
