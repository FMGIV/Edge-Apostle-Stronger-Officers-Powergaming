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
                SeaState.Tick(Time.unscaledDeltaTime);
                GlassState.Tick(Time.unscaledDeltaTime);
                PulseState.Tick(Time.unscaledDeltaTime);
                PlaneState.Tick(Time.unscaledDeltaTime);
                RenameFeature.Tick();
                DragSlowState.Tick();
                SoundPlayer.Tick();

                if (Time.unscaledTime < _nextTabletopCheck) return;

                _nextTabletopCheck = Time.unscaledTime + TabletopCheckInterval;

                bool active = IsTabletopActive();
                if (active == _onTabletop) return;

                _onTabletop = active;

                if (!active)
                {
                    // 离开牌桌：连发音效立刻掐断、泛色归零、飞机影子清空，避免漏到菜单
                    SoundPlayer.StopAll();
                    PulseState.Reset();
                    PlaneState.Reset();
                }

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

                DrawSea();
                GUI.color = previous;

                DrawFlare();
                GUI.color = previous;

                DrawGlass();
                GUI.color = previous;

                DrawPlanes();
                GUI.color = previous;

                DrawPulse();
                GUI.color = previous;
            }
            catch (Exception e)
            {
                Log.Warn("overlay: draw failed :: " + e.Message);
            }
        }

        /// <summary>飞机影子：灰色半透明剪影，画在玻璃之上、瞬态泛色之下。</summary>
        private static void DrawPlanes()
        {
            if (!PlaneState.HasEffect) return;

            PlaneState.Draw();
        }

        /// <summary>瞬态泛色（屏幕闪红等）：最上层，触发后按 duration 淡出。</summary>
        private static void DrawPulse()
        {
            if (!PulseState.HasEffect) return;

            Texture2D texture = PulseState.Texture;
            if (texture == null) return;

            Color color = PulseState.Color;

            GUI.color = new Color(color.r, color.g, color.b, Mathf.Clamp01(PulseState.Alpha));
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), texture,
                ScaleMode.StretchToFill, true);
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

        /// <summary>
        /// 深海/洪水：深蓝水体 → 浑浊 → 两层水纹 → 侧向光柱 → 深度压暗 → 水下颗粒。
        /// 画在暗角之上、光晕之下（光晕代表穿透水面的阳光）。
        /// </summary>
        private static void DrawSea()
        {
            if (!SeaState.HasEffect) return;

            SeaSpec spec = SeaState.Current;
            float alpha = SeaState.Alpha;
            if (alpha <= 0.002f) return;

            float width = Screen.width;
            float height = Screen.height;
            Rect fullScreen = new Rect(0f, 0f, width, height);

            Vector2 wobble = SeaState.WobbleOffset;

            // 1) 深蓝水体
            GUI.color = new Color(spec.Color.r, spec.Color.g, spec.Color.b, Mathf.Clamp01(alpha * 0.55f));
            GUI.DrawTexture(fullScreen, Texture2D.whiteTexture, ScaleMode.StretchToFill, true);

            // 2) 浑浊：低频噪声大尺度平铺
            Texture2D murk = SeaState.Murk;
            if (murk != null && spec.Murky > 0.001f)
            {
                Vector2 mo = SeaState.MurkOffset + wobble;
                GUI.color = new Color(0.75f, 0.85f, 0.95f, Mathf.Clamp01(alpha * spec.Murky * 0.22f));
                GUI.DrawTextureWithTexCoords(fullScreen, murk, new Rect(mo.x, mo.y, 1.2f, 1.2f), true);
            }

            // 3) 水纹：两层不同尺度与速度
            Texture2D ripple = SeaState.Ripple;
            if (ripple != null && spec.Ripples > 0.001f)
            {
                Vector2 r1 = SeaState.RippleOffsetA + wobble * 1.5f;
                GUI.color = new Color(0.85f, 0.95f, 1f, Mathf.Clamp01(alpha * spec.Ripples * 0.16f));
                GUI.DrawTextureWithTexCoords(fullScreen, ripple, new Rect(r1.x, r1.y, 2.2f, 1.4f), true);

                Vector2 r2 = SeaState.RippleOffsetB + wobble * 2.2f;
                GUI.color = new Color(0.80f, 0.92f, 1f, Mathf.Clamp01(alpha * spec.Ripples * 0.11f));
                GUI.DrawTextureWithTexCoords(fullScreen, ripple, new Rect(r2.x, r2.y, 3.4f, 2.2f), true);
            }

            // 4) 侧向光柱：按 rayAngle 旋转，从上方射入
            Texture2D ray = SeaState.Ray;
            if (ray != null && spec.Rays > 0.001f)
            {
                Matrix4x4 previousMatrix = GUI.matrix;
                Vector2 pivot = new Vector2(width * 0.5f, 0f);

                GUIUtility.RotateAroundPivot(spec.RayAngle, pivot);

                float beamWidth = width * 0.9f;
                float beamHeight = height * 1.8f;
                Rect beam = new Rect(pivot.x - beamWidth * 0.5f, 0f, beamWidth, beamHeight);

                GUI.color = new Color(0.80f, 0.92f, 1f, Mathf.Clamp01(alpha * spec.Rays * 0.20f));
                GUI.DrawTexture(beam, ray, ScaleMode.StretchToFill, true);

                GUI.matrix = previousMatrix;
            }

            // 5) 深度压暗：四周 + 底部
            Texture2D depth = SeaState.DepthMask;
            if (depth != null && spec.Depth > 0.001f)
            {
                GUI.color = new Color(spec.Color.r * 0.5f, spec.Color.g * 0.5f, spec.Color.b * 0.6f,
                    Mathf.Clamp01(alpha * spec.Depth * 0.75f));
                GUI.DrawTexture(fullScreen, depth, ScaleMode.StretchToFill, true);
            }

            // 6) 水下颗粒
            Texture2D grain = SeaState.Grain;
            if (grain != null && spec.Grain > 0.001f)
            {
                float scroll = (Time.unscaledTime * 0.6f * spec.Speed) % 1f;
                GUI.color = new Color(0.9f, 0.95f, 1f, Mathf.Clamp01(alpha * spec.Grain * 0.10f));
                GUI.DrawTextureWithTexCoords(fullScreen, grain, new Rect(0.31f, scroll, 3f, 2f), true);
            }
        }

        /// <summary>
        /// 隔玻璃观看：色偏 → 边缘反光斜带 → 灰尘污渍 → 边缘厚度（折射感）。
        /// 画在最上层——它是镜头前的那层玻璃，连光晕也在它后面。
        /// </summary>
        private static void DrawGlass()
        {
            if (!GlassState.HasEffect) return;

            GlassSpec spec = GlassState.Current;
            float alpha = GlassState.Alpha;
            if (alpha <= 0.002f) return;

            float width = Screen.width;
            float height = Screen.height;
            Rect fullScreen = new Rect(0f, 0f, width, height);

            // 1) 玻璃色偏
            GUI.color = new Color(spec.Color.r, spec.Color.g, spec.Color.b, Mathf.Clamp01(alpha * 0.16f));
            GUI.DrawTexture(fullScreen, Texture2D.whiteTexture, ScaleMode.StretchToFill, true);

            // 2) 边缘反光：斜向柔带
            Texture2D sheen = GlassState.Sheen;
            if (sheen != null && spec.Reflection > 0.001f)
            {
                Matrix4x4 previousMatrix = GUI.matrix;
                Vector2 pivot = new Vector2(width * 0.5f, height * 0.5f);

                GUIUtility.RotateAroundPivot(-18f, pivot);

                float diagonal = Mathf.Sqrt(width * width + height * height);
                Rect rotated = new Rect(pivot.x - diagonal * 0.5f, pivot.y - diagonal * 0.5f, diagonal, diagonal);

                GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha * spec.Reflection * 0.35f));
                GUI.DrawTexture(rotated, sheen, ScaleMode.StretchToFill, true);

                GUI.matrix = previousMatrix;
            }

            // 3) 灰尘与污渍
            Texture2D dirt = GlassState.Dirt;
            if (dirt != null && spec.Dirt > 0.001f)
            {
                Vector2 offset = GlassState.DirtOffset;
                GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha * spec.Dirt * 0.22f));
                GUI.DrawTextureWithTexCoords(fullScreen, dirt, new Rect(offset.x, offset.y, 2.5f, 2.5f), true);
            }

            // 4) 边缘厚度：玻璃边缘的折射/发白感
            Texture2D edge = GlassState.EdgeMask;
            if (edge != null && spec.Refraction > 0.001f)
            {
                GUI.color = new Color(
                    Mathf.Clamp01(spec.Color.r * 1.1f),
                    Mathf.Clamp01(spec.Color.g * 1.1f),
                    Mathf.Clamp01(spec.Color.b * 1.1f),
                    Mathf.Clamp01(alpha * spec.Refraction * 0.45f));

                GUI.DrawTexture(fullScreen, edge, ScaleMode.StretchToFill, true);
            }

            // 5) 白色块状反光：随相机位置位移（相机不动则不动）
            Texture2D blocks = GlassState.Blocks;
            if (blocks != null && spec.Blocks > 0.001f)
            {
                Vector2 offset = GlassState.BlocksOffset;

                GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha * spec.Blocks * 0.30f));
                GUI.DrawTextureWithTexCoords(
                    fullScreen, blocks,
                    new Rect(offset.x, offset.y, 1.2f, 1.2f), true);
            }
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
