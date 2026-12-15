using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace JungleStudyCore
{
    /// <summary>
    /// playsound 播放器。
    /// - 音频从配方所属模组的 audio\ 目录解析（其次退回本模组的 audio\）
    /// - 文件异步解码并缓存；同一文件只解码一次
    /// - 8 个 AudioSource 组成复用池，连发时轮流使用
    /// - 连发（duration > 0）由 Tick 驱动，每声独立随机文件与音量
    /// - 离开牌桌时 StopAll，声音不会漏到菜单
    /// </summary>
    internal static class SoundPlayer
    {
        private const int SourcePoolSize = 8;

        private static readonly List<AudioSource> Sources = new List<AudioSource>();
        private static readonly Dictionary<string, AudioClip> Clips =
            new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> Warnings =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<Burst> Active = new List<Burst>();

        private static MonoBehaviour _host;
        private static string _fallbackAudioDir;
        private static int _nextSource;

        private sealed class Burst
        {
            public SoundSpec Spec;
            public float EndTime;
            public float NextShot;
        }

        public static int ActiveBurstCount { get { return Active.Count; } }

        public static void Init(MonoBehaviour host, string modRoot)
        {
            _host = host;

            if (!string.IsNullOrEmpty(modRoot))
            {
                _fallbackAudioDir = Path.Combine(modRoot, "audio");
            }

            if (_host == null)
            {
                Log.Warn("sound: no host object; playsound disabled");
                return;
            }

            try
            {
                for (int i = 0; i < SourcePoolSize; i++)
                {
                    AudioSource source = _host.gameObject.AddComponent<AudioSource>();
                    source.playOnAwake = false;
                    source.loop = false;
                    source.spatialBlend = 0f;
                    source.volume = 1f;
                    Sources.Add(source);
                }

                Log.Info("sound: source pool ready (" + SourcePoolSize + "), fallback audio dir = " + _fallbackAudioDir);
            }
            catch (Exception e)
            {
                Log.Error("sound: pool init failed", e);
            }
        }

        public static void Play(SoundSpec spec)
        {
            if (spec == null || spec.Files == null || spec.Files.Length == 0) return;
            if (_host == null) return;

            PlayShot(spec);

            // 随音效一起放飞飞机影子（连发时覆盖整段音效时长）
            if (spec.Plane != null)
            {
                PlaneState.Trigger(spec.Plane, spec.IsBurst ? spec.Duration : 1.5f);
            }

            if (!spec.IsBurst) return;

            float now = Time.unscaledTime;
            Active.Add(new Burst
            {
                Spec = spec,
                EndTime = now + spec.Duration,
                NextShot = now + spec.PickInterval()
            });

            Log.Info("sound: burst started, " + spec.Duration.ToString("0.##") + "s / " +
                     spec.Files.Length + " file(s)");
        }

        public static void Tick()
        {
            if (Active.Count == 0) return;

            float now = Time.unscaledTime;

            for (int i = Active.Count - 1; i >= 0; i--)
            {
                Burst burst = Active[i];

                if (now >= burst.EndTime)
                {
                    Active.RemoveAt(i);
                    Log.Info("sound: burst finished");
                    continue;
                }

                if (now < burst.NextShot) continue;

                PlayShot(burst.Spec);
                burst.NextShot = now + burst.Spec.PickInterval();
            }
        }

        public static void StopAll()
        {
            if (Active.Count > 0)
            {
                Active.Clear();
                Log.Info("sound: all bursts stopped");
            }

            foreach (AudioSource source in Sources)
            {
                if (source != null) source.Stop();
            }
        }

        private static void PlayShot(SoundSpec spec)
        {
            string file = spec.PickFile();
            if (string.IsNullOrEmpty(file)) return;

            float volume = spec.PickVolume();
            string path = ResolvePath(file, spec.SourceRoot);

            if (path == null)
            {
                if (Warnings.Add("missing:" + file))
                {
                    Log.Warn("sound: file not found '" + file + "' (looked in audio folder of the recipe's mod and of Woods)");
                }
                return;
            }

            AudioClip clip;
            if (Clips.TryGetValue(path, out clip))
            {
                PlayClip(clip, volume, spec);
                return;
            }

            if (_host != null) _host.StartCoroutine(LoadAndPlay(path, volume, spec));
        }

        private static string ResolvePath(string file, string sourceRoot)
        {
            try
            {
                if (Path.IsPathRooted(file) && File.Exists(file)) return file;

                List<string> candidates = new List<string>();

                if (!string.IsNullOrEmpty(sourceRoot))
                {
                    candidates.Add(Path.Combine(Path.Combine(sourceRoot, "audio"), file));
                }

                if (!string.IsNullOrEmpty(_fallbackAudioDir))
                {
                    candidates.Add(Path.Combine(_fallbackAudioDir, file));
                }

                foreach (string candidate in candidates)
                {
                    if (File.Exists(candidate)) return candidate;
                }
            }
            catch (Exception e)
            {
                Log.Warn("sound: path resolve failed for '" + file + "' :: " + e.Message);
            }

            return null;
        }

        private static IEnumerator LoadAndPlay(string path, float volume, SoundSpec spec)
        {
            AudioType type = TypeFor(path);
            if (type == AudioType.UNKNOWN)
            {
                if (Warnings.Add("type:" + path))
                {
                    Log.Warn("sound: unsupported audio extension '" + Path.GetExtension(path) +
                             "' (supported: .wav .ogg .mp3 .aiff)");
                }
                yield break;
            }

            UnityWebRequest request = null;

            try
            {
                request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, type);
            }
            catch (Exception e)
            {
                Log.Warn("sound: cannot open '" + path + "' :: " + e.Message);
                yield break;
            }

            yield return request.SendWebRequest();

            bool ok = request.result == UnityWebRequest.Result.Success;
            string errorText = request.error;

            AudioClip clip = null;
            if (ok)
            {
                clip = DownloadHandlerAudioClip.GetContent(request);
            }

            request.Dispose();

            if (!ok || clip == null)
            {
                if (Warnings.Add("load:" + path))
                {
                    Log.Warn("sound: load failed '" + path + "' :: " + errorText);
                }
                yield break;
            }

            Clips[path] = clip;
            PlayClip(clip, volume, spec);
        }

        private static void PlayClip(AudioClip clip, float volume, SoundSpec spec)
        {
            if (clip == null || Sources.Count == 0) return;

            AudioSource source = null;

            for (int i = 0; i < Sources.Count; i++)
            {
                AudioSource candidate = Sources[(_nextSource + i) % Sources.Count];
                if (candidate == null) continue;
                if (candidate.isPlaying) continue;
                source = candidate;
                _nextSource = (_nextSource + i + 1) % Sources.Count;
                break;
            }

            if (source == null)
            {
                source = Sources[_nextSource % Sources.Count];
                _nextSource = (_nextSource + 1) % Sources.Count;
            }

            if (source == null) return;

            source.volume = 1f;
            source.PlayOneShot(clip, Mathf.Clamp01(volume));

            // 每发音效联动一次镜头抖动（可选）
            ShakeSpec shake = spec != null ? spec.BuildShakeSpec(volume) : null;
            if (shake != null) ShakeRunner.Play(shake);

            // 每发音效触发一次瞬态泛色（可选，与抖动解耦）
            if (spec != null && spec.Pulse != null) PulseState.Trigger(spec.Pulse);
        }

        private static AudioType TypeFor(string path)
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".wav": return AudioType.WAV;
                case ".ogg": return AudioType.OGGVORBIS;
                case ".mp3": return AudioType.MPEG;
                case ".aif":
                case ".aiff": return AudioType.AIFF;
                default: return AudioType.UNKNOWN;
            }
        }
    }
}
