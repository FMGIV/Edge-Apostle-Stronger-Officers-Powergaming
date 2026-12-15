using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace JungleStudyCore
{
    /// <summary>
    /// 飞机影子：灰色半透明剪影，沿随机航向从画面外飞入并飞出。
    /// 贴图取自 images\plane.png（可按 spec.Image 覆盖）。
    /// </summary>
    internal static class PlaneState
    {
        private sealed class Plane
        {
            public Vector2 Position;      // 像素坐标（中心）
            public Vector2 Direction;     // 单位方向（屏幕坐标，y 向下）
            public float Speed;           // 像素 / 秒
            public float Length;          // 已飞距离
            public float Travel;          // 需要飞完的总距离
            public float AngleDeg;
            public float SizePx;
            public float Opacity;
            public Color Color;
            public float Width;
            public float Height;
            public Texture2D Texture;
        }

        private sealed class PendingSpawn
        {
            public float At;
            public PlaneSpec Spec;
            public float Angle;
        }

        private static readonly List<Plane> _planes = new List<Plane>();
        private static readonly List<PendingSpawn> _pending = new List<PendingSpawn>();

        private static string _modRoot;
        private static readonly Dictionary<string, Texture2D> _textures =
            new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _failed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private static float _now;
        private static bool _warnedNoTexture;

        public static bool HasEffect
        {
            get { return _planes.Count > 0 || _pending.Count > 0; }
        }

        public static void Init(string modRoot)
        {
            _modRoot = modRoot;
        }

        /// <summary>开始一次演出。fallbackDuration 用于 Duration 未设置时（例如随音效触发）。</summary>
        public static void Trigger(PlaneSpec spec, float fallbackDuration)
        {
            if (spec == null || spec.Count <= 0) return;

            float window = spec.Duration > 0.01f ? spec.Duration : fallbackDuration;
            if (window <= 0.01f) window = PlaneSpec.DefaultDuration;

            for (int i = 0; i < spec.Count; i++)
            {
                // 均匀铺在窗口里，带一点抖动，避免整齐得像程序
                float at = window * (i + 0.5f) / spec.Count;
                at += UnityEngine.Random.Range(-0.5f, 0.5f) * (window / spec.Count) * 0.6f;
                at = Mathf.Max(0f, at);

                float baseAngle = spec.AngleSet
                    ? spec.Angle
                    : UnityEngine.Random.Range(0f, 360f);

                float spread = spec.AngleSet ? spec.Spread : 0f;
                float angle = baseAngle + UnityEngine.Random.Range(-spread, spread);

                _pending.Add(new PendingSpawn { At = _now + at, Spec = spec, Angle = angle });
            }

            _pending.Sort(delegate(PendingSpawn a, PendingSpawn b) { return a.At.CompareTo(b.At); });

            Log.Info("planes: armed " + spec.Count + " over " + window.ToString("0.##") + "s (" + spec + ")");
        }

        public static void Tick(float deltaTime)
        {
            if (deltaTime <= 0f) return;

            _now += deltaTime;

            SpawnDue();

            for (int i = _planes.Count - 1; i >= 0; i--)
            {
                Plane plane = _planes[i];
                plane.Length += plane.Speed * deltaTime;
                plane.Position += plane.Direction * (plane.Speed * deltaTime);

                if (plane.Length >= plane.Travel) _planes.RemoveAt(i);
            }
        }

        private static void SpawnDue()
        {
            while (_pending.Count > 0 && _pending[0].At <= _now)
            {
                PendingSpawn spawn = _pending[0];
                _pending.RemoveAt(0);
                Spawn(spawn.Spec, spawn.Angle);
            }
        }

        private static void Spawn(PlaneSpec spec, float angleDeg)
        {
            Texture2D texture = ResolveTexture(spec.Image);
            if (texture == null) return;

            float width = Mathf.Max(Screen.width, 1);
            float height = Mathf.Max(Screen.height, 1);
            float diagonal = Mathf.Sqrt(width * width + height * height);

            float rad = angleDeg * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));

            // 垂直于航向的单位向量，用来让航线偏移到画面不同高度
            Vector2 perp = new Vector2(-dir.y, dir.x);

            Vector2 center = new Vector2(width * 0.5f, height * 0.5f);
            float offset = UnityEngine.Random.Range(-0.45f, 0.45f) * Mathf.Min(width, height);

            float sizePx = Mathf.Max(spec.Size * height, 12f);
            float aspect = texture.height > 0 ? (float)texture.width / texture.height : 1.5f;
            float planeHeight = sizePx;
            float planeWidth = sizePx * aspect;

            // 起点放在画面外，保证整只飞机都在画外
            float margin = Mathf.Max(planeWidth, planeHeight);
            float travel = diagonal + margin * 2f + Mathf.Abs(offset) * 0.5f;

            Vector2 start = center + perp * offset - dir * (diagonal * 0.5f + margin);
            float speedPx = travel / Mathf.Max(spec.Speed, 0.1f);

            Plane plane = new Plane
            {
                Position = start,
                Direction = dir,
                Speed = speedPx,
                Length = 0f,
                Travel = travel,
                AngleDeg = angleDeg,
                SizePx = sizePx,
                Opacity = spec.Opacity,
                Color = spec.Color,
                Width = planeWidth,
                Height = planeHeight,
                Texture = texture
            };

            _planes.Add(plane);
        }

        private static Texture2D ResolveTexture(string image)
        {
            if (string.IsNullOrEmpty(image)) return null;

            string path = null;

            try
            {
                if (Path.IsPathRooted(image) && File.Exists(image))
                {
                    path = image;
                }
                else if (!string.IsNullOrEmpty(_modRoot))
                {
                    string a = Path.Combine(Path.Combine(_modRoot, "images"), image);
                    string b = Path.Combine(_modRoot, image);

                    if (File.Exists(a)) path = a;
                    else if (File.Exists(b)) path = b;
                }
            }
            catch (Exception)
            {
            }

            if (path == null)
            {
                if (_failed.Add(image))
                {
                    Log.Warn("planes: image not found '" + image + "' (looked in <mod>\\images\\)");
                }
                return null;
            }

            Texture2D cached;
            if (_textures.TryGetValue(path, out cached) && cached != null) return cached;

            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    name = "WoodsPlane"
                };

                if (!texture.LoadImage(bytes))
                {
                    if (_failed.Add(path)) Log.Warn("planes: cannot decode '" + path + "'");
                    UnityEngine.Object.Destroy(texture);
                    return null;
                }

                _textures[path] = texture;
                Log.Info("planes: texture loaded " + texture.width + "x" + texture.height + " (" + Path.GetFileName(path) + ")");
                return texture;
            }
            catch (Exception e)
            {
                if (_failed.Add(path)) Log.Warn("planes: load failed '" + path + "' :: " + e.Message);
                return null;
            }
        }

        public static void Reset()
        {
            _planes.Clear();
            _pending.Clear();
        }

        /// <summary>由叠层在 OnGUI 中调用。</summary>
        public static void Draw()
        {
            if (_planes.Count == 0) return;

            for (int i = 0; i < _planes.Count; i++)
            {
                Plane plane = _planes[i];

                Texture2D texture = plane.Texture;
                if (texture == null) continue;

                Matrix4x4 previous = GUI.matrix;
                Vector2 center = plane.Position;

                GUIUtility.RotateAroundPivot(plane.AngleDeg, center);

                GUI.color = new Color(plane.Color.r, plane.Color.g, plane.Color.b, Mathf.Clamp01(plane.Opacity));

                GUI.DrawTexture(
                    new Rect(center.x - plane.Width * 0.5f, center.y - plane.Height * 0.5f, plane.Width, plane.Height),
                    texture, ScaleMode.StretchToFill, true);

                GUI.matrix = previous;
            }

            GUI.color = Color.white;
        }

    }
}
