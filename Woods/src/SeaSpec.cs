using System;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace JungleStudyCore
{
    /// <summary>
    /// 深海/洪水氛围参数。
    ///   "sea": 0.8
    ///   "sea": 0
    ///   "sea": {"strength":0.8,"color":[0.06,0.18,0.32],"ripples":0.6,"speed":0.4,
    ///           "murky":0.5,"rays":0.6,"rayAngle":20,"depth":0.5,"wobble":0.15,"grain":0.3}
    /// </summary>
    internal sealed class SeaSpec
    {
        public const float DefaultStrength = 0.8f;
        public const float DefaultRipples = 0.6f;
        public const float DefaultSpeed = 0.4f;
        public const float DefaultMurky = 0.5f;
        public const float DefaultRays = 0.6f;
        public const float DefaultRayAngle = 20f;
        public const float DefaultDepth = 0.5f;
        public const float DefaultWobble = 0.15f;
        public const float DefaultGrain = 0.3f;

        public static readonly Color DefaultColor = new Color(0.06f, 0.18f, 0.32f, 1f);

        public float Strength;
        public Color Color = DefaultColor;
        public float Ripples = DefaultRipples;
        public float Speed = DefaultSpeed;
        public float Murky = DefaultMurky;
        public float Rays = DefaultRays;
        public float RayAngle = DefaultRayAngle;
        public float Depth = DefaultDepth;
        public float Wobble = DefaultWobble;
        public float Grain = DefaultGrain;

        public bool IsClear { get { return Strength <= 0.0001f; } }

        public static SeaSpec Clear()
        {
            return new SeaSpec
            {
                Strength = 0f,
                Color = DefaultColor,
                Ripples = DefaultRipples,
                Speed = DefaultSpeed,
                Murky = DefaultMurky,
                Rays = DefaultRays,
                RayAngle = DefaultRayAngle,
                Depth = DefaultDepth,
                Wobble = DefaultWobble,
                Grain = DefaultGrain
            };
        }

        public static SeaSpec Parse(JToken token, out string error)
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

            SeaSpec spec = new SeaSpec
            {
                Strength = DefaultStrength,
                Color = DefaultColor
            };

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
                else if (string.Equals(name, "ripples", StringComparison.OrdinalIgnoreCase))
                {
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Ripples = v;
                }
                else if (string.Equals(name, "speed", StringComparison.OrdinalIgnoreCase))
                {
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Speed = v;
                }
                else if (string.Equals(name, "murky", StringComparison.OrdinalIgnoreCase))
                {
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Murky = v;
                }
                else if (string.Equals(name, "rays", StringComparison.OrdinalIgnoreCase))
                {
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Rays = v;
                }
                else if (string.Equals(name, "rayAngle", StringComparison.OrdinalIgnoreCase))
                {
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.RayAngle = v;
                }
                else if (string.Equals(name, "depth", StringComparison.OrdinalIgnoreCase))
                {
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Depth = v;
                }
                else if (string.Equals(name, "wobble", StringComparison.OrdinalIgnoreCase))
                {
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Wobble = v;
                }
                else if (string.Equals(name, "grain", StringComparison.OrdinalIgnoreCase))
                {
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Grain = v;
                }
            }

            return spec.Sanitised();
        }

        private static SeaSpec Create(float strength)
        {
            return new SeaSpec { Strength = strength }.Sanitised();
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

        public SeaSpec Sanitised()
        {
            Strength = Mathf.Clamp01(Strength);
            Ripples = Mathf.Clamp01(Ripples);
            Speed = Mathf.Clamp(Speed, 0f, 2f);
            Murky = Mathf.Clamp01(Murky);
            Rays = Mathf.Clamp01(Rays);
            RayAngle = Mathf.Clamp(RayAngle, -80f, 80f);
            Depth = Mathf.Clamp01(Depth);
            Wobble = Mathf.Clamp01(Wobble);
            Grain = Mathf.Clamp01(Grain);
            Color = new Color(Mathf.Clamp01(Color.r), Mathf.Clamp01(Color.g), Mathf.Clamp01(Color.b), 1f);
            return this;
        }

        public string TextureKey()
        {
            return "sea";
        }

        public override string ToString()
        {
            return "strength=" + Strength.ToString("0.##") +
                   " color=" + Color.r.ToString("0.##") + "," + Color.g.ToString("0.##") + "," + Color.b.ToString("0.##") +
                   " ripples=" + Ripples.ToString("0.##") +
                   " speed=" + Speed.ToString("0.##") +
                   " murky=" + Murky.ToString("0.##") +
                   " rays=" + Rays.ToString("0.##") +
                   " rayAngle=" + RayAngle.ToString("0.#") +
                   " depth=" + Depth.ToString("0.##") +
                   " wobble=" + Wobble.ToString("0.##") +
                   " grain=" + Grain.ToString("0.##");
        }
    }
}
