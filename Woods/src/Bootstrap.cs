using System;
using SecretHistories.Infrastructure.Modding;

namespace JungleStudyCore
{
    internal static class Bootstrap
    {
        public static void Run(Mod mod)
        {
            try
            {
                Log.Info("initialising (mod=" + (mod == null ? "<null>" : mod.Name) + ")");

                ContentLibrary.Reload(mod);
                NoFade.Reload(mod);
                RenameFeature.ReadConfig(mod);
                SaveScopedStore.Init(mod != null ? mod.ModRootFolder : null);
                FrostState.Init(mod != null ? mod.ModRootFolder : null);
                PersistenceHook.Install();
                RecipeHook.Install();
                NoFade.Install();
                RenameFeature.Install();
                DragSlowState.Install();
                ScreenEffectsOverlay.EnsureHost();

                // 音效播放器需要宿主组件（AudioSource 池）与模组根目录（audio\ 兜底路径）
                ShakeRunner.EnsureHost();
                SoundPlayer.Init(ShakeRunner.HostBehaviour, mod != null ? mod.ModRootFolder : null);
                PlaneState.Init(mod != null ? mod.ModRootFolder : null);

                Log.Info("ready: " + ContentLibrary.VignetteCount + " vignette / " +
                         ContentLibrary.FogCount + " fog / " +
                         ContentLibrary.FrostCount + " frost / " +
                         ContentLibrary.FlareCount + " flare / " +
                         ContentLibrary.SeaCount + " sea / " +
                         ContentLibrary.GlassCount + " glass / " +
                         ContentLibrary.ShakeCount + " playshake / " +
                         ContentLibrary.SoundCount + " playsound / " +
                         ContentLibrary.PulseCount + " playpulse / " +
                         ContentLibrary.PlaneCount + " planes recipe(s) armed");
            }
            catch (Exception e)
            {
                Log.Error("initialise failed", e);
            }
        }
    }
}
