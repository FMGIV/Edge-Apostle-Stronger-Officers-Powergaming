using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace JungleStudyCore
{
    /// <summary>
    /// 抖动执行器。宿主是一个隐藏的常驻 GameObject（仅一个，DontDestroyOnLoad），
    /// 只用来跑协程，不参与任何游戏逻辑；正式版不注册任何按键。
    /// </summary>
    internal sealed class ShakeRunner : MonoBehaviour
    {
        private static ShakeRunner _host;

        private Coroutine _running;

        /// <summary>宿主组件，供音效播放器挂 AudioSource 与跑协程。</summary>
        public static MonoBehaviour HostBehaviour { get { return _host; } }

        public static void EnsureHost()
        {
            if (_host != null) return;

            try
            {
                GameObject go = new GameObject("WoodsShakeHost");
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.hideFlags = HideFlags.HideAndDontSave;
                _host = go.AddComponent<ShakeRunner>();
                Log.Info("shake host created");
            }
            catch (Exception e)
            {
                Log.Error("failed to create shake host", e);
            }
        }

        public static void Play(ShakeSpec spec)
        {
            if (spec == null) return;
            if (_host == null) EnsureHost();
            if (_host == null) return;
            _host.Begin(spec);
        }

        /// <summary>
        /// 延时自检：autotest.txt 存在时，启动若干秒后自动抖一次，不依赖键盘与配方。
        /// </summary>
        public static void ScheduleAutoTest(float delaySeconds, ShakeSpec spec)
        {
            if (_host == null) EnsureHost();
            if (_host == null) return;
            _host.StartCoroutine(_host.AutoTest(delaySeconds, spec));
        }

        private IEnumerator AutoTest(float delaySeconds, ShakeSpec spec)
        {
            Log.Info("autotest armed: will shake in " + delaySeconds + "s (spec " + spec + ")");
            yield return new WaitForSecondsRealtime(delaySeconds);
            Play(spec);
        }

        private void Begin(ShakeSpec spec)
        {
            try
            {
                if (_running != null) StopCoroutine(_running);
                _running = StartCoroutine(Run(spec));
            }
            catch (Exception e)
            {
                Log.Error("failed to start shake coroutine", e);
            }
        }

        private static List<Transform> CollectTargets()
        {
            List<Transform> targets = new List<Transform>();

            // 预期效果：抖动主相机（游戏内画面随相机走）。
            // 主菜单是画在 Canvas 上的，抖画布既看不出效果也不是想要的手感，故 Canvas 只作兜底。
            Camera cam = Camera.main;
            if (cam == null)
            {
                Camera[] cameras = UnityEngine.Object.FindObjectsOfType<Camera>();
                if (cameras != null)
                {
                    foreach (Camera c in cameras)
                    {
                        if (c == null) continue;
                        if (!c.gameObject.activeInHierarchy) continue;
                        cam = c;
                        break;
                    }
                }
            }

            if (cam != null)
            {
                targets.Add(cam.transform);
                Log.Info("target camera '" + cam.name + "'");
                return targets;
            }

            Log.Warn("no camera found, falling back to root canvases");

            Canvas[] canvases = UnityEngine.Object.FindObjectsOfType<Canvas>();
            if (canvases != null)
            {
                foreach (Canvas canvas in canvases)
                {
                    if (canvas == null) continue;
                    if (!canvas.isRootCanvas) continue;
                    if (!canvas.gameObject.activeInHierarchy) continue;
                    targets.Add(canvas.transform);
                }
            }

            return targets;
        }

        private IEnumerator Run(ShakeSpec spec)
        {
            List<Transform> targets = CollectTargets();
            if (targets.Count == 0)
            {
                Log.Warn("no shake target found (no root canvas / main camera)");
                _running = null;
                yield break;
            }

            int n = targets.Count;
            Vector3[] originPosition = new Vector3[n];
            Vector3[] originScale = new Vector3[n];

            for (int i = 0; i < n; i++)
            {
                originPosition[i] = targets[i].localPosition;
                originScale[i] = targets[i].localScale;
            }

            Log.Info("shaking " + n + " target(s) for " + spec.Duration + "s");

            float elapsed = 0f;
            float duration = Mathf.Max(spec.Duration, ShakeSpec.MinDuration);

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;

                float remain = Mathf.Clamp01(1f - elapsed / duration);
                float envelope = remain * remain; // 缓出衰减：开头最猛，末尾归零

                for (int i = 0; i < n; i++)
                {
                    Transform t = targets[i];
                    if (t == null) continue;

                    float phase = i * 1.7f;

                    float wobbleX = Mathf.Sin(elapsed * 38f + phase) * 0.6f
                                    + (Mathf.PerlinNoise(elapsed * 22f + phase, 0.37f) * 2f - 1f) * 0.4f;
                    float wobbleY = Mathf.Cos(elapsed * 31f + phase * 1.3f) * 0.6f
                                    + (Mathf.PerlinNoise(0.71f, elapsed * 22f + phase) * 2f - 1f) * 0.4f;

                    Vector3 offset = new Vector3(spec.X * wobbleX, spec.Y * wobbleY, 0f) * envelope;
                    t.localPosition = originPosition[i] + offset;

                    if (Mathf.Abs(spec.Z) > 0.0001f)
                    {
                        float pulse = 1f + spec.Z * envelope * Mathf.Sin(elapsed * 27f + phase);
                        t.localScale = originScale[i] * pulse;
                    }
                }

                yield return null;
            }

            for (int i = 0; i < n; i++)
            {
                Transform t = targets[i];
                if (t == null) continue;
                t.localPosition = originPosition[i];
                t.localScale = originScale[i];
            }

            _running = null;
        }

        private void OnDisable()
        {
            _host = null;
        }
    }
}
