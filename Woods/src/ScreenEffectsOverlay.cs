using System;
using UnityEngine;

namespace JungleStudyCore
{
    /// <summary>
    /// 屏幕效果叠层：先雾、后暗角。挂在自建的隐藏宿主上（DontDestroyOnLoad），
    /// 只在牌桌场景（SecretHistories.Spheres.TabletopSphere 激活时）绘制；
    /// 判定不出来时一律不画。
    /// </summary>
    internal sealed class ScreenEffectsOverlay : MonoBehaviour
    {
        private const float TabletopCheckInterval = 0.5f;

        private static ScreenEffectsOverlay _host;
        private static Type _tabletopType;
        private static bool _tabletopTypeResolved;

        private float _nextTabletopCheck;
        private bool _onTabletop;

        public static void EnsureHost()
        {
            if (_host != null) return;

            try
            {
                GameObject go = new GameObject("JungleStudyHost");
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.hideFlags = HideFlags.HideAndDontSave;
                _host = go.AddComponent<ScreenEffectsOverlay>();
                Log.Info("overlay host created");
            }
            catch (Exception e)
            {
                Log.Error("overlay: failed to create host", e);
            }
        }

        private void Update()
        {
            try
            {
                VignetteState.Tick(Time.unscaledDeltaTime);
                FogState.Tick(Time.unscaledDeltaTime);
                FrostState.Tick(Time.unscaledDeltaTime);
                FlareState.Tick(Time.unscaledDeltaTime);

                if (Time.unscaledTime < _nextTabletopCheck) return;

                _nextTabletopCheck = Time.unscaledTime + TabletopCheckInterval;

                bool active = IsTabletopActive();
                if (active == _onTabletop) return;

                _onTabletop = active;
                Log.Info("overlay: tabletop " + (active ? "entered" : "left") +
                         " (vignette=" + VignetteState.Current + " | fog=" + FogState.Current + ")");
            }
            catch (Exception e)
            {
                Log.Warn("overlay: update failed :: " + e.Message);
            }
        }

        private void OnGUI()
        {
            if (!_onTabletop) return;

            try
            {
                GUI.depth = -10000;

                Color previous = GUI.color;

                DrawFog();
                GUI.color = previous;

                DrawFrost();
                GUI.color = previous;

                DrawVignette();
                GUI.color = previous;

                DrawFlare();
                GUI.color = previous;
            }
            catch (Exception e)
            {
                Log.Warn("overlay: draw failed :: " + e.Message);
            }
        }

        private static void DrawFog()
        {
            if (!FogState.HasEffect) return;

            Texture2D texture = FogState.Texture;
            if (texture == null) return;

            FogSpec spec = FogState.Current;
            Color tint = spec.Color;
            float strength = Mathf.Clamp01(FogState.DisplayStrength);

            float width = Screen.width;
            float height = Screen.height;

            bool directional = FogState.UseDirection;
            float stretch = Mathf.Max(FogState.Stretch, 1f);

            Matrix4x4 previousMatrix = GUI.matrix;

            Rect drawRect;
            float diagonal = 1f;

            if (directional)
            {
                diagonal = Mathf.Sqrt(width * width + height * height);
                Vector2 pivot = new Vector2(width * 0.5f, height * 0.5f);

                GUIUtility.RotateAroundPivot(-FogState.ResolvedAngle, pivot);
                drawRect = new Rect(pivot.x - diagonal * 0.5f, pivot.y - diagonal * 0.5f, diagonal, diagonal);
            }
            else
            {
                drawRect = new Rect(0f, 0f, width, height);
            }

            for (int i = 0; i < FogState.LayerCount; i++)
            {
                float alpha = strength * FogState.LayerWeight(i);
                if (alpha <= 0.001f) continue;

                Vector2 offset = FogState.LayerOffset(i);
                float baseTile = 1f / Mathf.Max(FogState.LayerScale(i), 0.01f);

                float uvWidth;
                float uvHeight;

                if (directional)
                {
                    uvWidth = baseTile * (diagonal / Mathf.Max(width, 1f)) / stretch;
                    uvHeight = baseTile * (diagonal / Mathf.Max(height, 1f));
                }
                else
                {
                    uvWidth = baseTile;
                    uvHeight = baseTile;
                }

                GUI.color = new Color(tint.r, tint.g, tint.b, Mathf.Clamp01(alpha));
                GUI.DrawTextureWithTexCoords(
                    drawRect, texture, new Rect(offset.x, offset.y, uvWidth, uvHeight), true);
            }

            if (directional) GUI.matrix = previousMatrix;
        }

        /// <summary>玻璃结霜：画在雾之上、暗角之下，像贴在镜头玻璃上的一层霜。</summary>
        /// <summary>
        /// 结霜：底层大图（images\frost.png）+ 上层雪花拼贴（images\snowflake.png），两层可同时存在。
        /// 大图用 frost.background 单独控制浓度，雪花用 frost.strength。
        /// </summary>
        private static void DrawFrost()
        {
            if (!FrostState.HasEffect) return;

            Rect fullScreen = new Rect(0f, 0f, Screen.width, Screen.height);

            // 1) 底层大图：保留原图颜色，只调透明度
            Texture2D background = FrostState.BackgroundTexture;
            if (background != null)
            {
                float backgroundAlpha = Mathf.Clamp01(FrostState.Alpha * FrostState.Current.Background);

                if (backgroundAlpha > 0.002f)
                {
                    GUI.color = new Color(1f, 1f, 1f, backgroundAlpha);
                    GUI.DrawTexture(fullScreen, background, ScaleMode.StretchToFill, true);
                }
            }

            // 2) 上层雪花拼贴
            Texture2D texture = FrostState.Texture;
            if (texture == null) return;

            Color color = FrostState.Color;
            Vector2 offset = FrostState.UvOffset;

            GUI.color = new Color(color.r, color.g, color.b,
                Mathf.Clamp01(FrostState.Alpha * FrostState.Breath));

            GUI.DrawTextureWithTexCoords(
                fullScreen, texture,
                new Rect(offset.x, offset.y, 1f, 1f), true);
        }

        /// <summary>
        /// 镜头光晕：光晕 → 水平拉丝 → 彩虹环 → 六边形鬼影链 → 光核（两层模拟过曝）。
        /// 画在最上层，避免被暗角压暗。
        /// </summary>
        private static void DrawFlare()
        {
            if (!FlareState.HasEffect) return;

            FlareSpec spec = FlareState.Current;
            Texture2D core = FlareState.Core;
            Texture2D halo = FlareState.Halo;
            Texture2D streak = FlareState.Streak;
            Texture2D hex = FlareState.Hex;
            Texture2D ring = FlareState.Ring;

            if (core == null || halo == null || hex == null || ring == null) return;

            float width = Screen.width;
            float height = Screen.height;

            float baseSize = Mathf.Max(spec.Size * height, 8f);
            Vector2 center = new Vector2(spec.Position.x * width, spec.Position.y * height);
            float bright = Mathf.Clamp(FlareState.Alpha * FlareState.Breath, 0f, 3f);
            Color tint = spec.Color;

            if (bright <= 0.002f) return;

            // 柔和光晕
            DrawTex(halo, center, baseSize * 3.4f, baseSize * 3.4f, tint, bright * 0.5f);

            // 水平拉丝
            if (streak != null && spec.Streak > 0.001f)
            {
                DrawTex(streak, center,
                    baseSize * 9f,
                    baseSize * (0.10f + 0.22f * spec.Streak),
                    tint, bright * spec.Streak * 0.9f);
            }

            // 彩虹映射光
            if (spec.Rainbow && ring != null)
            {
                for (int i = 0; i < 4; i++)
                {
                    float scale = baseSize * (1.9f + i * 0.75f);
                    Color hue = Color.HSVToRGB(Mathf.Repeat(0.02f + i * 0.19f, 1f), 0.55f, 1f);
                    DrawTex(ring, center, scale, scale, hue, bright * 0.26f);
                }
            }

            // 六边形映射光：只在「越过屏幕中心之后的远端」出现，且尺寸更小
            if (spec.Hexagon && hex != null && spec.Ghosts > 0)
            {
                Vector2 screenCenter = new Vector2(width * 0.5f, height * 0.5f);
                Vector2 mirrored = screenCenter * 2f - center;   // 光源关于屏幕中心的对称点

                for (int i = 1; i <= spec.Ghosts; i++)
                {
                    float t = 0.55f + 0.45f * (i / (float)spec.Ghosts);   // 0.55~1.0：远端
                    Vector2 point = Vector2.Lerp(center, mirrored, t);

                    if (point.x < -baseSize || point.x > width + baseSize) continue;
                    if (point.y < -baseSize || point.y > height + baseSize) continue;

                    float ghostSize = baseSize * (0.10f + 0.16f * (t - 0.55f) / 0.45f);
                    float ghostAlpha = bright * 0.16f * (1f - 0.25f * t);
                    Color ghostTint = Color.Lerp(tint, Color.white, 0.3f);

                    DrawTex(hex, point, ghostSize, ghostSize, ghostTint, ghostAlpha);
                }
            }

            // 光核：外层染色 + 内层近白，模拟过曝
            DrawTex(core, center, baseSize, baseSize, tint, bright);
            DrawTex(core, center, baseSize * 0.45f, baseSize * 0.45f,
                Color.Lerp(tint, Color.white, 0.65f), Mathf.Min(bright * 1.2f, 1f));
        }

        private static void DrawTex(Texture2D texture, Vector2 center, float width, float height, Color color, float alpha)
        {
            if (texture == null || alpha <= 0.002f) return;

            GUI.color = new Color(color.r, color.g, color.b, Mathf.Clamp01(alpha));
            GUI.DrawTexture(
                new Rect(center.x - width * 0.5f, center.y - height * 0.5f, width, height),
                texture, ScaleMode.StretchToFill, true);
        }

        private static void DrawVignette()
        {
            if (!VignetteState.HasEffect) return;

            Texture2D texture = VignetteState.Texture;
            if (texture == null) return;

            GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(VignetteState.DisplayStrength));
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), texture,
                ScaleMode.StretchToFill, true);
        }

        private static bool IsTabletopActive()
        {
            try
            {
                if (!_tabletopTypeResolved)
                {
                    _tabletopTypeResolved = true;
                    _tabletopType = Type.GetType(
                        "SecretHistories.Spheres.TabletopSphere, SecretHistories.Main");
                    if (_tabletopType == null)
                    {
                        Log.Warn("overlay: TabletopSphere type not found; effect layers stay off");
                    }
                }

                if (_tabletopType == null) return false;

                UnityEngine.Object[] found = UnityEngine.Object.FindObjectsOfType(_tabletopType);
                if (found == null) return false;

                foreach (UnityEngine.Object candidate in found)
                {
                    MonoBehaviour behaviour = candidate as MonoBehaviour;
                    if (behaviour == null) continue;
                    if (!behaviour.gameObject.activeInHierarchy) continue;
                    if (!behaviour.isActiveAndEnabled) continue;
                    return true;
                }

                return false;
            }
            catch (Exception e)
            {
                Log.Warn("overlay: tabletop check failed :: " + e.Message);
                return false;
            }
        }
    }
}
