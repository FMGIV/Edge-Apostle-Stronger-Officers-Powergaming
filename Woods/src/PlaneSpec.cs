using System;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace JungleStudyCore
{
    /// <summary>
    /// 飞机影子演出参数。
    ///   "planes": true                      // 默认 5 架
    ///   "planes": {"count":5,"duration":6,"size":0.35,"speed":5,"angle":180,"spread":25,"opacity":0.45}
    /// 可写在配方级（独立触发）或 playsound 的 planes 字段（随该音效一起演出）。
    /// </summary>
    internal sealed class PlaneSpec
    {
        public const int DefaultCount = 5;
        public const float DefaultDuration = 6f;
        public const float DefaultSize = 0.35f;
        public const float DefaultSpeed = 5f;
        public const float DefaultSpread = 25f;
        public const float DefaultOpacity = 0.45f;
        public const float DefaultIntervalMin = 0.2f;
        public const float DefaultIntervalMax = 1.2f;

        public static readonly Color DefaultColor = new Color(0.14f, 0.14f, 0.16f, 1f);

        public string Image = "plane.png";
        public int Count = DefaultCount;
        public float Duration = DefaultDuration;
        public float Size = DefaultSize;
        public float Speed = DefaultSpeed;
        public bool AngleSet;
        public float Angle;
        public float Spread = DefaultSpread;
        public float Opacity = DefaultOpacity;
        public float IntervalMin = DefaultIntervalMin;
        public float IntervalMax = DefaultIntervalMax;
        public Color Color = DefaultColor;

        public bool IsOff { get { return Count <= 0; } }

        public static PlaneSpec Parse(JToken token, out string error)
        {
            error = null;
            if (token == null) { error = "null"; return null; }

            if (token.Type == JTokenType.Boolean)
            {
                return (bool)token ? new PlaneSpec() : null;
            }

            JObject obj = token as JObject;
            if (obj == null) { error = "expected bool or object, got " + token.Type; return null; }

            PlaneSpec spec = new PlaneSpec();

            foreach (JProperty prop in obj.Properties())
            {
                string name = prop.Name;
                float v;

                if (string.Equals(name, "image", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "file", StringComparison.OrdinalIgnoreCase))
                {
                    string s = prop.Value.Type == JTokenType.String ? (string)prop.Value : null;
                    if (!string.IsNullOrEmpty(s)) spec.Image = s;
                }
                else if (string.Equals(name, "count", StringComparison.OrdinalIgnoreCase))
                {
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Count = Mathf.RoundToInt(v);
                }
                else if (string.Equals(name, "duration", StringComparison.OrdinalIgnoreCase))
                {
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Duration = v;
                }
                else if (string.Equals(name, "size", StringComparison.OrdinalIgnoreCase))
                {
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Size = v;
                }
                else if (string.Equals(name, "speed", StringComparison.OrdinalIgnoreCase))
                {
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Speed = v;
                }
                else if (string.Equals(name, "angle", StringComparison.OrdinalIgnoreCase))
                {
                    if (VignetteSpec.TryFloat(prop.Value, out v)) { spec.Angle = v; spec.AngleSet = true; }
                }
                else if (string.Equals(name, "spread", StringComparison.OrdinalIgnoreCase))
                {
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Spread = v;
                }
                else if (string.Equals(name, "opacity", StringComparison.OrdinalIgnoreCase))
                {
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Opacity = v;
                }
                else if (string.Equals(name, "interval", StringComparison.OrdinalIgnoreCase))
                {
                    float lo, hi;
                    if (TryRange(prop.Value, out lo, out hi)) { spec.IntervalMin = lo; spec.IntervalMax = hi; }
                }
                else if (string.Equals(name, "color", StringComparison.OrdinalIgnoreCase))
                {
                    Color c;
                    if (TryColor(prop.Value, out c)) spec.Color = c;
                }
            }

            return spec.Sanitised();
        }

        private static bool TryRange(JToken token, out float min, out float max)
        {
            min = 0f; max = 0f;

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
                !VignetteSpec.TryFloat(array[2], out b)) return false;

            if (r > 1f || g > 1f || b > 1f) { r /= 255f; g /= 255f; b /= 255f; }

            color = new Color(Mathf.Clamp01(r), Mathf.Clamp01(g), Mathf.Clamp01(b), 1f);
            return true;
        }

        public PlaneSpec Sanitised()
        {
            Count = Mathf.Clamp(Count, 0, 60);
            Duration = Mathf.Clamp(Duration, 0.05f, 120f);
            Size = Mathf.Clamp(Size, 0.02f, 3f);
            Speed = Mathf.Clamp(Speed, 0.3f, 60f);
            Spread = Mathf.Clamp(Spread, 0f, 180f);
            Opacity = Mathf.Clamp01(Opacity);
            IntervalMin = Mathf.Clamp(IntervalMin, 0.02f, 20f);
            IntervalMax = Mathf.Clamp(IntervalMax, 0.02f, 20f);
            if (IntervalMin > IntervalMax) { float t = IntervalMin; IntervalMin = IntervalMax; IntervalMax = t; }
            Color = new Color(Mathf.Clamp01(Color.r), Mathf.Clamp01(Color.g), Mathf.Clamp01(Color.b), 1f);
            return this;
        }

        public override string ToString()
        {
            return "image=" + Image + " count=" + Count + " duration=" + Duration.ToString("0.##") +
                   " size=" + Size.ToString("0.##") + " speed=" + Speed.ToString("0.##") +
                   (AngleSet ? " angle=" + Angle.ToString("0.#") : " angle=random") +
                   " spread=" + Spread.ToString("0.#") + " opacity=" + Opacity.ToString("0.##");
        }
    }
}
