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
                SaveScopedStore.Init(mod != null ? mod.ModRootFolder : null);
                FrostState.Init(mod != null ? mod.ModRootFolder : null);
                PersistenceHook.Install();
                RecipeHook.Install();
                ScreenEffectsOverlay.EnsureHost();

                Log.Info("ready: " + ContentLibrary.VignetteCount + " vignette / " +
                         ContentLibrary.FogCount + " fog / " +
                         ContentLibrary.FrostCount + " frost / " +
                         ContentLibrary.FlareCount + " flare / " +
                         ContentLibrary.SeaCount + " sea / " +
                         ContentLibrary.GlassCount + " glass recipe(s) armed");
            }
            catch (Exception e)
            {
                Log.Error("initialise failed", e);
            }
        }
    }
}
