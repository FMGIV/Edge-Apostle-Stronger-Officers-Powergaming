using System;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace JungleStudyCore
{
    /// <summary>
    /// 雾气参数。JSON 写法三选一：
    ///   "fog": 0                                 -> 解除
    ///   "fog": 0.6                               -> 只设浓度，其余取默认
    ///   "fog": {"strength":0.6,"color":[0.8,0.85,0.9],"layers":3,"speed":1,"scale":1.5}
    /// 立体感来自多层共用一张可平铺噪声贴图、各自不同 UV 尺度与漂移速度产生的视差。
    /// </summary>
    internal sealed class FogSpec
    {
        public const float DefaultStrength = 0.6f;
        public const int DefaultLayers = 3;
        public const float DefaultSpeed = 1f;
        public const float DefaultScale = 1.5f;

        public float Strength;
        public Color Color = new Color(0.80f, 0.85f, 0.90f, 1f);
        public int Layers = DefaultLayers;
        public float Speed = DefaultSpeed;
        public float Scale = DefaultScale;

        // 风向：未写 direction 时 HasDirection = false，沿用各层方向交叉的旧行为
        public bool HasDirection;
        public float DirectionMin;
        public float DirectionMax;

        public float Stretch = 1f;

        public bool IsClear { get { return Strength <= 0.0001f; } }

        public static FogSpec Clear()
        {
            return new FogSpec { Strength = 0f, Color = new Color(0.80f, 0.85f, 0.90f, 1f) };
        }

        public static FogSpec Parse(JToken value, out string error)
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
                if (!VignetteSpec.TryFloat(value, out s)) { error = "not a number"; return null; }
                return Create(s);
            }

            JObject obj = value as JObject;
            if (obj == null) { error = "expected number or object, got " + value.Type; return null; }

            FogSpec spec = new FogSpec
            {
                Strength = ReadFloat(obj, "strength", DefaultStrength),
                Color = ReadColor(obj),
                Layers = Mathf.RoundToInt(ReadFloat(obj, "layers", DefaultLayers)),
                Speed = ReadFloat(obj, "speed", DefaultSpeed),
                Scale = ReadFloat(obj, "scale", DefaultScale),
                Stretch = ReadFloat(obj, "stretch", 1f)
            };

            ReadDirection(obj, spec);

            return spec.Sanitised();
        }

        /// <summary>
        /// direction 支持两种写法：
        ///   数字      -> 固定角度
        ///   [min,max] -> 每次触发时在区间内随机取一个角度（写反自动交换）
        /// </summary>
        private static void ReadDirection(JObject obj, FogSpec spec)
        {
            foreach (JProperty prop in obj.Properties())
            {
                if (!string.Equals(prop.Name, "direction", StringComparison.OrdinalIgnoreCase)) continue;

                JArray arr = prop.Value as JArray;

                if (arr != null && arr.Count >= 2)
                {
                    float min, max;
                    if (!VignetteSpec.TryFloat(arr[0], out min) || !VignetteSpec.TryFloat(arr[1], out max))
                    {
                        return;
                    }

                    spec.HasDirection = true;
                    spec.DirectionMin = min;
                    spec.DirectionMax = max;
                    return;
                }

                float angle;
                if (VignetteSpec.TryFloat(prop.Value, out angle))
                {
                    spec.HasDirection = true;
                    spec.DirectionMin = angle;
                    spec.DirectionMax = angle;
                }

                return;
            }
        }

        private static FogSpec Create(float strength)
        {
            return new FogSpec { Strength = strength }.Sanitised();
        }

        private static float ReadFloat(JObject obj, string name, float fallback)
        {
            foreach (JProperty prop in obj.Properties())
            {
                if (!string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase)) continue;

                float v;
                return VignetteSpec.TryFloat(prop.Value, out v) ? v : fallback;
            }

            return fallback;
        }

        private static Color ReadColor(JObject obj)
        {
            foreach (JProperty prop in obj.Properties())
            {
                if (!string.Equals(prop.Name, "color", StringComparison.OrdinalIgnoreCase)) continue;

                JArray arr = prop.Value as JArray;
                if (arr == null || arr.Count < 3) break;

                float r, g, b;
                if (!VignetteSpec.TryFloat(arr[0], out r) ||
                    !VignetteSpec.TryFloat(arr[1], out g) ||
                    !VignetteSpec.TryFloat(arr[2], out b))
                {
                    break;
                }

                if (r > 1f || g > 1f || b > 1f)
                {
                    r /= 255f; g /= 255f; b /= 255f;
                }

                return new Color(Mathf.Clamp01(r), Mathf.Clamp01(g), Mathf.Clamp01(b), 1f);
            }

            return new Color(0.80f, 0.85f, 0.90f, 1f);
        }

        public FogSpec Sanitised()
        {
            Strength = Mathf.Clamp01(Strength);
            Layers = Mathf.Clamp(Layers, 1, 4);
            Speed = Mathf.Clamp(Speed, 0f, 100f);   // 狂风：上限放开到 100
            Scale = Mathf.Clamp(Scale, 0.5f, 4f);
            Stretch = Mathf.Clamp(Stretch, 1f, 20f);
            Color = new Color(Mathf.Clamp01(Color.r), Mathf.Clamp01(Color.g), Mathf.Clamp01(Color.b), 1f);

            if (HasDirection)
            {
                DirectionMin = NormaliseAngle(DirectionMin);
                DirectionMax = NormaliseAngle(DirectionMax);

                if (DirectionMin > DirectionMax)
                {
                    float swap = DirectionMin;
                    DirectionMin = DirectionMax;
                    DirectionMax = swap;
                }
            }

            return this;
        }

        public static float NormaliseAngle(float degrees)
        {
            float a = degrees % 360f;
            if (a < 0f) a += 360f;
            return a;
        }

        public float PickAngle()
        {
            if (!HasDirection) return 0f;
            if (Mathf.Approximately(DirectionMin, DirectionMax)) return DirectionMin;
            return UnityEngine.Random.Range(DirectionMin, DirectionMax);
        }

        public string ShapeKey()
        {
            return Layers + "|" + Scale.ToString("0.###") + "|" + Speed.ToString("0.###");
        }

        public override string ToString()
        {
            string direction = HasDirection
                ? (Mathf.Approximately(DirectionMin, DirectionMax)
                    ? DirectionMin.ToString("0.##") + "deg"
                    : DirectionMin.ToString("0.##") + "~" + DirectionMax.ToString("0.##") + "deg")
                : "legacy";

            return "strength=" + Strength.ToString("0.##") +
                   " color=" + Color.r.ToString("0.##") + "," + Color.g.ToString("0.##") + "," + Color.b.ToString("0.##") +
                   " layers=" + Layers +
                   " speed=" + Speed.ToString("0.##") +
                   " scale=" + Scale.ToString("0.##") +
                   " stretch=" + Stretch.ToString("0.##") +
                   " direction=" + direction;
        }
    }
}
