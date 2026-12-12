using System;
using System.Reflection;
using HarmonyLib;
using SecretHistories.Entities;
using UnityEngine;

namespace JungleStudyCore
{
    /// <summary>
    /// 把雾/暗角状态绑到「存档」上：
    ///   存档写入 -> WriteSaveFile(saveFilePath, JsonToSave)     -> 写对应 sidecar
    ///   读档     -> GetPersistedGameStateFromFile(saveFileLocation) -> 读回并恢复
    ///   离开本局 -> DepersistGameState()                         -> 回到干净状态
    /// 用反射取目标类型与方法、用 __args 取参数，避免编译期依赖与参数名不匹配。
    /// </summary>
    internal static class PersistenceHook
    {
        private const string ProviderTypeName =
            "SecretHistories.Infrastructure.Persistence.GamePersistenceProvider";

        private static bool _installed;
        private static HarmonyLib.Harmony _harmony;
        private static float _lastLoadTime = -9999f;

        public static void Install()
        {
            if (_installed) return;

            try
            {
                Assembly assembly = typeof(Recipe).Assembly;
                Type provider = assembly.GetType(ProviderTypeName, false);

                if (provider == null)
                {
                    Log.Warn("persistence: " + ProviderTypeName + " not found; effects will not follow saves");
                    return;
                }

                _harmony = new HarmonyLib.Harmony("woods.persistence");

                bool any = false;
                any |= Patch(provider, "WriteSaveFile", 2, "OnSaveWritten");
                any |= Patch(provider, "GetPersistedGameStateFromFile", 1, "OnSaveLoaded");
                any |= Patch(provider, "DepersistGameState", 0, "OnDepersist");

                any |= PatchNewGameEntries(assembly);

                _installed = any;
                if (!any) Log.Warn("persistence: no save/load method could be hooked");
            }
            catch (Exception e)
            {
                Log.Error("persistence: install failed", e);
            }
        }

        private static bool Patch(Type provider, string methodName, int parameterCount, string postfixName)
        {
            try
            {
                MethodInfo target = null;

                foreach (MethodInfo candidate in provider.GetMethods(
                             BindingFlags.Public | BindingFlags.NonPublic |
                             BindingFlags.Instance | BindingFlags.DeclaredOnly))
                {
                    if (candidate.Name != methodName) continue;
                    if (candidate.GetParameters().Length != parameterCount) continue;
                    target = candidate;
                    break;
                }

                if (target == null)
                {
                    Log.Warn("persistence: " + methodName + "(" + parameterCount + " args) not found");
                    return false;
                }

                MethodInfo postfix = typeof(PersistenceHook).GetMethod(
                    postfixName, BindingFlags.Static | BindingFlags.NonPublic);

                _harmony.Patch(target, postfix: new HarmonyMethod(postfix));
                Log.Info("persistence: hooked " + methodName);
                return true;
            }
            catch (Exception e)
            {
                Log.Warn("persistence: hook " + methodName + " failed :: " + e.Message);
                return false;
            }
        }

        /// <summary>
        /// 新游戏 / 新职业入口：一进去就把雾与暗角清空，保证新档从干净画面开始。
        /// 刻意不含 RestartGame —— 那是「继续同一个 legacy」，按语义应保留效果。
        /// </summary>
        private static bool PatchNewGameEntries(Assembly assembly)
        {
            string[] entryNames =
            {
                "StartNewGame",
                "StartNewGameInternal",
                "BeginGameWithDefaultLegacy",
                "BeginGameWithRelevantLegacy"
            };

            int patched = 0;

            try
            {
                MethodInfo prefix = typeof(PersistenceHook).GetMethod(
                    "OnNewGamePrefix", BindingFlags.Static | BindingFlags.NonPublic);

                foreach (Type type in assembly.GetTypes())
                {
                    if (!type.IsClass) continue;

                    foreach (MethodInfo method in type.GetMethods(
                                 BindingFlags.Public | BindingFlags.NonPublic |
                                 BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                    {
                        if (method.IsAbstract) continue;
                        if (Array.IndexOf(entryNames, method.Name) < 0) continue;

                        _harmony.Patch(method, prefix: new HarmonyMethod(prefix));
                        Log.Info("persistence: hooked new-game entry " + type.Name + "." + method.Name);
                        patched++;
                    }
                }
            }
            catch (Exception e)
            {
                Log.Warn("persistence: new-game probe failed :: " + e.Message);
            }

            if (patched == 0) Log.Warn("persistence: no new-game entry found; new saves may inherit effects");

            return patched > 0;
        }

        // ReSharper disable once UnusedMember.Local
        private static void OnNewGamePrefix()
        {
            try
            {
                SaveScopedStore.ClearRuntime();
                _lastLoadTime = -9999f;
                Log.Info("persistence: new game / new legacy -> effects cleared");
            }
            catch (Exception e)
            {
                Log.Warn("persistence: new-game clear failed :: " + e.Message);
            }
        }

        // ReSharper disable once UnusedMember.Local
        private static void OnSaveWritten(object[] __args)
        {
            try
            {
                if (__args == null || __args.Length < 1) return;

                string key = SaveScopedStore.KeyFromPath(__args[0] as string);
                if (key == null) return;

                SaveScopedStore.Save(key);
            }
            catch (Exception e)
            {
                Log.Warn("persistence: save hook failed :: " + e.Message);
            }
        }

        // ReSharper disable once UnusedMember.Local
        private static void OnSaveLoaded(object[] __args)
        {
            try
            {
                _lastLoadTime = Time.unscaledTime;

                string path = __args != null && __args.Length > 0 ? __args[0] as string : null;
                string key = SaveScopedStore.KeyFromPath(path);

                if (key == null)
                {
                    SaveScopedStore.ClearRuntime();
                    return;
                }

                SaveScopedStore.Load(key);
            }
            catch (Exception e)
            {
                Log.Warn("persistence: load hook failed :: " + e.Message);
            }
        }

        // ReSharper disable once UnusedMember.Local
        private static void OnDepersist()
        {
            try
            {
                // 读档流程内部也可能触发 Depersist，刚读过档时不要把它当成「回到主菜单」
                if (Time.unscaledTime - _lastLoadTime < 1.5f) return;

                SaveScopedStore.ClearRuntime();
                Log.Info("persistence: left game -> runtime state cleared");
            }
            catch (Exception e)
            {
                Log.Warn("persistence: depersist hook failed :: " + e.Message);
            }
        }
    }
}
