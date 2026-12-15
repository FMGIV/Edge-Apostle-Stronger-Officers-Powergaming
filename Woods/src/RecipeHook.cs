using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SecretHistories.Commands;
using SecretHistories.Core;
using SecretHistories.Entities;
using UnityEngine;

namespace JungleStudyCore
{
    /// <summary>
    /// 配方完成钩子。完成路径是多条并行命令，须同时挂：
    ///   RecipeCompletionEffectCommand（有 effects 的配方）
    ///   RecipeCompletionNotesCommand（只有描述/产出的配方）
    /// </summary>
    internal static class RecipeHook
    {
        private const float DedupeWindowSeconds = 0.25f;

        private static bool _installed;
        private static HarmonyLib.Harmony _harmony;

        private static readonly Dictionary<string, float> RecentlyApplied =
            new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

        public static void Install()
        {
            if (_installed) return;

            try
            {
                _harmony = new HarmonyLib.Harmony("junglestudy");

                bool any = false;
                any |= PatchAllExecuteMethods(typeof(RecipeCompletionEffectCommand));
                any |= PatchAllExecuteMethods(typeof(RecipeCompletionNotesCommand));

                _installed = any;
                if (!any) Log.Error("no recipe completion command could be hooked; vignette/fog will not fire.");
            }
            catch (Exception e)
            {
                Log.Error("failed to hook recipe completion", e);
            }
        }

        private static bool PatchAllExecuteMethods(Type commandType)
        {
            bool patched = false;

            try
            {
                MethodInfo postfix = typeof(RecipeHook).GetMethod(
                    "Postfix", BindingFlags.Static | BindingFlags.NonPublic);

                foreach (MethodInfo original in commandType.GetMethods(
                             BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
                {
                    if (original.Name != "Execute") continue;
                    if (original.IsAbstract) continue;

                    _harmony.Patch(original, postfix: new HarmonyMethod(postfix));
                    Log.Info("hooked " + original.DeclaringType.Name + "." + original.Name);
                    patched = true;
                }
            }
            catch (Exception e)
            {
                Log.Error("failed to hook " + commandType.Name, e);
            }

            return patched;
        }

        // ReSharper disable once UnusedMember.Local
        private static void Postfix(object __instance)
        {
            try
            {
                if (__instance == null) return;

                Recipe recipe = ReadRecipe(__instance);
                if (recipe == null) return;

                string id = recipe.Id;
                if (string.IsNullOrEmpty(id)) return;

                VignetteSpec vignette;
                FogSpec fog;
                FrostSpec frost;
                FlareSpec flare;
                SeaSpec sea;
                GlassSpec glass;
                ShakeSpec shake;
                SoundSpec sound;
                PulseSpec pulse;
                PlaneSpec planes;

                bool hasVignette = ContentLibrary.TryGetVignette(id, out vignette);
                bool hasFog = ContentLibrary.TryGetFog(id, out fog);
                bool hasFrost = ContentLibrary.TryGetFrost(id, out frost);
                bool hasFlare = ContentLibrary.TryGetFlare(id, out flare);
                bool hasSea = ContentLibrary.TryGetSea(id, out sea);
                bool hasGlass = ContentLibrary.TryGetGlass(id, out glass);
                bool hasShake = ContentLibrary.TryGetShake(id, out shake);
                bool hasSound = ContentLibrary.TryGetSound(id, out sound);
                bool hasPulse = ContentLibrary.TryGetPulse(id, out pulse);
                bool hasPlanes = ContentLibrary.TryGetPlanes(id, out planes);

                if (!hasVignette && !hasFog && !hasFrost && !hasFlare && !hasSea && !hasGlass &&
                    !hasShake && !hasSound && !hasPulse && !hasPlanes) return;

                float now = Time.unscaledTime;
                float last;
                if (RecentlyApplied.TryGetValue(id, out last) && now - last < DedupeWindowSeconds) return;

                if (RecentlyApplied.Count > 256) RecentlyApplied.Clear();
                RecentlyApplied[id] = now;

                if (hasVignette)
                {
                    Log.Info("recipe '" + id + "' completed -> vignette " + vignette);
                    VignetteState.Apply(vignette);
                }

                if (hasFog)
                {
                    Log.Info("recipe '" + id + "' completed -> fog " + fog);
                    FogState.Apply(fog);
                }

                if (hasFrost)
                {
                    Log.Info("recipe '" + id + "' completed -> frost " + frost);
                    FrostState.Apply(frost);
                }

                if (hasFlare)
                {
                    Log.Info("recipe '" + id + "' completed -> flare " + flare);
                    FlareState.Apply(flare);
                }

                if (hasSea)
                {
                    Log.Info("recipe '" + id + "' completed -> sea " + sea);
                    SeaState.Apply(sea);
                }

                if (hasGlass)
                {
                    Log.Info("recipe '" + id + "' completed -> glass " + glass);
                    GlassState.Apply(glass);
                }

                if (hasSound)
                {
                    Log.Info("recipe '" + id + "' completed -> playsound " + sound);
                    SoundPlayer.Play(sound);
                }

                if (hasPulse)
                {
                    Log.Info("recipe '" + id + "' completed -> playpulse " + pulse);
                    PulseState.Trigger(pulse);
                }

                if (hasShake)
                {
                    Log.Info("recipe '" + id + "' completed -> playshake " + shake);
                    ShakeRunner.Play(shake);
                }

                if (hasPlanes)
                {
                    Log.Info("recipe '" + id + "' completed -> planes " + planes);
                    PlaneState.Trigger(planes, 0f);
                }
            }
            catch (Exception e)
            {
                Log.Error("recipe completion postfix failed", e);
            }
        }

        private static Recipe ReadRecipe(object instance)
        {
            PropertyInfo prop = instance.GetType().GetProperty(
                "Recipe", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

            return prop != null ? prop.GetValue(instance, null) as Recipe : null;
        }
    }
}
