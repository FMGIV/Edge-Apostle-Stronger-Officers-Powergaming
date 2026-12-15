using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace JungleStudyCore
{
    /// <summary>
    /// 音效参数。三种写法：
    ///   "playsound": "cannon.ogg"
    ///   "playsound": ["a.ogg", "b.ogg"]
    ///   "playsound": { "files":[...], "duration":6, "volume":[0.5,0.9], "interval":[0.15,0.4] }
    /// duration > 0 时进入「连发」模式：在总时长内按随机间隔反复播放，
    /// 每一声都独立随机挑文件、独立随机音量。
    /// </summary>
    internal sealed class SoundSpec
    {
        public const float DefaultInterval = 0.3f;
        public const float MaxDuration = 60f;
        public const float MaxInterval = 5f;

        public string[] Files = new string[0];
        public float Duration;
        public float VolumeMin = 1f;
        public float VolumeMax = 1f;
        public float IntervalMin = DefaultInterval;
        public float IntervalMax = DefaultInterval;

        /// <summary>该配方所属模组的根目录，用于解析 audio\ 下的相对路径。</summary>
        public string SourceRoot;

        // 每发音效联动镜头抖动（可选）
        public bool ShakeEnabled;
        public float ShakeX = 1.5f;
        public float ShakeY = 1.5f;
        public float ShakeZ;
        public float ShakeDuration = 0.12f;
        public bool ShakeByVolume;

        /// <summary>音效触发时的瞬态泛色（可选）。</summary>
        public PulseSpec Pulse;

        /// <summary>音效触发时同时放飞的飞机影子（可选）。</summary>
        public PlaneSpec Plane;

        public bool IsBurst { get { return Duration > 0.0001f; } }

        public static SoundSpec Parse(JToken value, out string error)
        {
            error = null;
            if (value == null) { error = "null"; return null; }

            if (value.Type == JTokenType.String)
            {
                return new SoundSpec { Files = new[] { (string)value } }.Sanitised();
            }

            JArray array = value as JArray;
            if (array != null)
            {
                string[] files = ReadFileArray(array);
                if (files == null || files.Length == 0) { error = "empty file array"; return null; }
                return new SoundSpec { Files = files }.Sanitised();
            }

            JObject obj = value as JObject;
            if (obj == null) { error = "expected string, array or object, got " + value.Type; return null; }

            SoundSpec spec = new SoundSpec();

            foreach (JProperty prop in obj.Properties())
            {
                string name = prop.Name;

                if (string.Equals(name, "files", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "file", StringComparison.OrdinalIgnoreCase))
                {
                    if (prop.Value.Type == JTokenType.String)
                    {
                        spec.Files = new[] { (string)prop.Value };
                    }
                    else
                    {
                        JArray filesArray = prop.Value as JArray;
                        string[] files = filesArray != null ? ReadFileArray(filesArray) : null;
                        if (files != null) spec.Files = files;
                    }
                }
                else if (string.Equals(name, "duration", StringComparison.OrdinalIgnoreCase))
                {
                    float v;
                    if (VignetteSpec.TryFloat(prop.Value, out v)) spec.Duration = v;
                }
                else if (string.Equals(name, "volume", StringComparison.OrdinalIgnoreCase))
                {
                    ReadRange(prop.Value, ref spec.VolumeMin, ref spec.VolumeMax);
                }
                else if (string.Equals(name, "interval", StringComparison.OrdinalIgnoreCase))
                {
                    ReadRange(prop.Value, ref spec.IntervalMin, ref spec.IntervalMax);
                }
                else if (string.Equals(name, "shake", StringComparison.OrdinalIgnoreCase))
                {
                    ReadShake(prop.Value, spec);
                }
                else if (string.Equals(name, "pulse", StringComparison.OrdinalIgnoreCase))
                {
                    string pulseError;
                    PulseSpec pulse = PulseSpec.Parse(prop.Value, out pulseError);
                    if (pulse != null) spec.Pulse = pulse;
                    else if (pulseError != null) Log.Warn("playsound pulse ignored (" + pulseError + ")");
                }
                else if (string.Equals(name, "planes", StringComparison.OrdinalIgnoreCase))
                {
                    string planeError;
                    PlaneSpec plane = PlaneSpec.Parse(prop.Value, out planeError);
                    if (plane != null) spec.Plane = plane;
                    else if (planeError != null) Log.Warn("playsound planes ignored (" + planeError + ")");
                }
            }

            if (spec.Files == null || spec.Files.Length == 0) { error = "no files"; return null; }

            return spec.Sanitised();
        }

        private static string[] ReadFileArray(JArray array)
        {
            List<string> files = new List<string>();

            foreach (JToken token in array)
            {
                if (token.Type == JTokenType.String)
                {
                    string s = (string)token;
                    if (!string.IsNullOrEmpty(s)) files.Add(s);
                }
            }

            return files.ToArray();
        }

        /// <summary>
        /// shake 支持：
        ///   true                -> 默认小幅度
        ///   [x,y,z,(p)]         -> 自定义
        ///   "volume"            -> 默认幅度，按该发音量缩放
        ///   {vector:[x,y,z,p], byVolume:true} -> 自定义 + 音量缩放
        /// </summary>
        private static void ReadShake(JToken token, SoundSpec spec)
        {
            if (token == null) return;

            if (token.Type == JTokenType.Boolean)
            {
                spec.ShakeEnabled = (bool)token;
                return;
            }

            if (token.Type == JTokenType.String)
            {
                if (string.Equals((string)token, "volume", StringComparison.OrdinalIgnoreCase))
                {
                    spec.ShakeEnabled = true;
                    spec.ShakeByVolume = true;
                }
                return;
            }

            JObject obj = token as JObject;

            if (obj != null)
            {
                foreach (JProperty prop in obj.Properties())
                {
                    if (string.Equals(prop.Name, "vector", StringComparison.OrdinalIgnoreCase))
                    {
                        ReadShakeVector(prop.Value, spec);
                    }
                    else if (string.Equals(prop.Name, "byVolume", StringComparison.OrdinalIgnoreCase) &&
                             prop.Value.Type == JTokenType.Boolean)
                    {
                        spec.ShakeByVolume = (bool)prop.Value;
                    }
                }

                spec.ShakeEnabled = true;
                return;
            }

            JArray array = token as JArray;
            if (array != null)
            {
                ReadShakeVector(array, spec);
                spec.ShakeEnabled = true;
            }
        }

        private static void ReadShakeVector(JToken token, SoundSpec spec)
        {
            JArray array = token as JArray;
            if (array == null || array.Count < 2) return;

            float[] values = { 0f, 0f, 0f, 0.12f };
            int count = Math.Min(array.Count, 4);

            for (int i = 0; i < count; i++)
            {
                float v;
                if (VignetteSpec.TryFloat(array[i], out v)) values[i] = v;
            }

            spec.ShakeX = values[0];
            spec.ShakeY = values[1];
            spec.ShakeZ = values[2];
            spec.ShakeDuration = array.Count >= 4 ? values[3] : 0.12f;
        }

        private static void ReadRange(JToken token, ref float min, ref float max)
        {
            JArray array = token as JArray;

            if (array != null && array.Count >= 2)
            {
                float a, b;
                if (VignetteSpec.TryFloat(array[0], out a) && VignetteSpec.TryFloat(array[1], out b))
                {
                    min = a;
                    max = b;
                }
                return;
            }

            float single;
            if (VignetteSpec.TryFloat(token, out single))
            {
                min = single;
                max = single;
            }
        }

        public SoundSpec Sanitised()
        {
            Duration = Mathf.Clamp(Duration, 0f, MaxDuration);

            VolumeMin = Mathf.Clamp01(VolumeMin);
            VolumeMax = Mathf.Clamp01(VolumeMax);

            IntervalMin = Mathf.Clamp(IntervalMin, 0.05f, MaxInterval);
            IntervalMax = Mathf.Clamp(IntervalMax, 0.05f, MaxInterval);

            if (VolumeMin > VolumeMax) { float t = VolumeMin; VolumeMin = VolumeMax; VolumeMax = t; }
            if (IntervalMin > IntervalMax) { float t = IntervalMin; IntervalMin = IntervalMax; IntervalMax = t; }

            if (ShakeEnabled)
            {
                ShakeX = Mathf.Clamp(ShakeX, -50f, 50f);
                ShakeY = Mathf.Clamp(ShakeY, -50f, 50f);
                ShakeZ = Mathf.Clamp(ShakeZ, -0.5f, 0.5f);
                ShakeDuration = Mathf.Clamp(ShakeDuration, 0.02f, 2f);
            }

            return this;
        }

        /// <summary>为该发音效构造一次抖动；未启用返回 null。</summary>
        public ShakeSpec BuildShakeSpec(float volume)
        {
            if (!ShakeEnabled) return null;

            float scale = ShakeByVolume ? Mathf.Clamp01(volume) : 1f;

            return new ShakeSpec
            {
                X = ShakeX * scale,
                Y = ShakeY * scale,
                Z = ShakeZ,
                Duration = ShakeDuration
            };
        }

        public string PickFile()
        {
            if (Files == null || Files.Length == 0) return null;
            if (Files.Length == 1) return Files[0];
            return Files[UnityEngine.Random.Range(0, Files.Length)];
        }

        public float PickVolume()
        {
            if (Mathf.Approximately(VolumeMin, VolumeMax)) return VolumeMin;
            return UnityEngine.Random.Range(VolumeMin, VolumeMax);
        }

        public float PickInterval()
        {
            if (Mathf.Approximately(IntervalMin, IntervalMax)) return IntervalMin;
            return UnityEngine.Random.Range(IntervalMin, IntervalMax);
        }

        public override string ToString()
        {
            string files = Files == null ? "<none>" : string.Join(", ", Files);

            return "files=[" + files + "]" +
                   " duration=" + Duration.ToString("0.##") +
                   " volume=" + VolumeMin.ToString("0.##") + "~" + VolumeMax.ToString("0.##") +
                   " interval=" + IntervalMin.ToString("0.##") + "~" + IntervalMax.ToString("0.##") +
                   (ShakeEnabled ? " shake=" + (ShakeByVolume ? "volume" : ShakeX.ToString("0.##")) : "") +
                   (Pulse != null ? " pulse(" + Pulse + ")" : "");
        }
    }
}
