using System;
using System.Reflection;
using HarmonyLib;
using SecretHistories.Entities;
using SecretHistories.UI;
using UnityEngine;
using UnityEngine.UI;

namespace JungleStudyCore
{
    /// <summary>
    /// 拿起卡牌时把时间流逝固定为设置里的倍率（覆盖玩家选的 1/2/4/6 倍；暂停仍是暂停）。
    /// 开关与倍率都是「选项 → 视效」里的设置项（content/settings 里的 Setting 实体）：
    ///   WoodsDragSlowEnabled     0 = 关，1 = 开
    ///   WoodsDragSlowMultiplier  1..10 对应 0.1×..1.0×
    /// 实现：给 Heart.GetTimerMultiplierForSpeed 挂 postfix，改掉它的返回值。
    /// </summary>
    internal static class DragSlowState
    {
        public const string EnabledSettingId = "WoodsDragSlowEnabled";
        public const string MultiplierSettingId = "WoodsDragSlowMultiplier";

        private const float ScanInterval = 0.15f;

        private static bool _enabled;
        private static bool _holding;
        private static float _multiplier = 0.5f;

        private static float _nextScan;
        private static bool _installed;
        private static bool _loggedMissingSettings;

        public static bool Enabled { get { return _enabled; } }
        public static bool Holding { get { return _holding; } }
        public static float Multiplier { get { return _multiplier; } }

        // ---------------------------------------------------------------- settings

        private static void RefreshSettings()
        {
            try
            {
                Compendium compendium = Watchman.Get<Compendium>();
                if (compendium == null) return;

                Setting enabledSetting = compendium.GetEntityById<Setting>(EnabledSettingId);
                Setting multiplierSetting = compendium.GetEntityById<Setting>(MultiplierSettingId);

                if (enabledSetting == null || multiplierSetting == null)
                {
                    if (!_loggedMissingSettings)
                    {
                        _loggedMissingSettings = true;
                        Log.Warn("dragslow: settings not found (enabled=" + (enabledSetting != null) +
                                 ", multiplier=" + (multiplierSetting != null) +
                                 "); feature stays off");
                    }
                    return;
                }

                bool enabled = ToFloat(enabledSetting.CurrentValue) > 0.5f;
                float raw = ToFloat(multiplierSetting.CurrentValue);
                float multiplier = raw / 10f;

                if (float.IsNaN(multiplier) || multiplier <= 0f) multiplier = 0.5f;
                multiplier = Mathf.Clamp(multiplier, 0.1f, 1f);

                if (enabled != _enabled)
                {
                    _enabled = enabled;
                    Log.Info("dragslow: enabled=" + _enabled + " (from settings)");
                }

                if (!Mathf.Approximately(multiplier, _multiplier))
                {
                    _multiplier = multiplier;
                    Log.Info("dragslow: multiplier=" + _multiplier.ToString("0.##") + " (from settings)");
                }
            }
            catch (Exception e)
            {
                if (!_loggedMissingSettings)
                {
                    _loggedMissingSettings = true;
                    Log.Warn("dragslow: settings read failed :: " + e.Message);
                }
            }
        }

        private static float ToFloat(object value)
        {
            if (value == null) return 0f;

            try
            {
                if (value is float) return (float)value;
                if (value is double) return (float)(double)value;
                if (value is int) return (int)value;
                if (value is bool) return (bool)value ? 1f : 0f;

                float parsed;
                if (float.TryParse(value.ToString(), out parsed)) return parsed;
            }
            catch (Exception)
            {
            }

            return 0f;
        }

        // ---------------------------------------------------------------- hook

        public static void Install()
        {
            if (_installed) return;

            try
            {
                HarmonyLib.Harmony harmony = new HarmonyLib.Harmony("junglestudy.dragslow");

                // 1) 时间倍率覆盖
                MethodInfo target = typeof(Heart).GetMethod(
                    "GetTimerMultiplierForSpeed",
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

                if (target == null)
                {
                    Log.Warn("dragslow: Heart.GetTimerMultiplierForSpeed not found; disabled");
                }
                else
                {
                    MethodInfo postfix = typeof(DragSlowState).GetMethod(
                        "SpeedPostfix", BindingFlags.Static | BindingFlags.NonPublic);

                    harmony.Patch(target, postfix: new HarmonyMethod(postfix));
                    Log.Info("dragslow: hooked Heart.GetTimerMultiplierForSpeed");
                }

                // 2) 我们的滑块用整数档位（关闭/开启 或 1..10），给策略的 SetSliderValues 挂 postfix
                try
                {
                    Type strategyType = typeof(FucineSliderSettingControlStrategy);

                    MethodInfo setValues = strategyType.GetMethod(
                        "SetSliderValues",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

                    if (setValues != null)
                    {
                        MethodInfo postfix = typeof(DragSlowState).GetMethod(
                            "SliderPostfix", BindingFlags.Static | BindingFlags.NonPublic);

                        harmony.Patch(setValues, postfix: new HarmonyMethod(postfix));
                        Log.Info("dragslow: hooked FucineSliderSettingControlStrategy.SetSliderValues");
                    }
                }
                catch (Exception e)
                {
                    Log.Warn("dragslow: slider hook failed :: " + e.Message);
                }

                _installed = true;
            }
            catch (Exception e)
            {
                Log.Error("dragslow: install failed", e);
            }
        }

        // ReSharper disable once UnusedMember.Local
        private static void SpeedPostfix(ref float __result)
        {
            try
            {
                if (!_enabled || !_holding) return;

                // 0 = 暂停：保持暂停，不覆盖
                if (__result <= 0f) return;

                __result = _multiplier;
            }
            catch (Exception)
            {
            }
        }

        // ReSharper disable once UnusedMember.Local
        private static void SliderPostfix(object __instance, Slider slider)
        {
            try
            {
                if (__instance == null || slider == null) return;

                FieldInfo boundField = FindField(__instance.GetType(), "boundSetting");
                if (boundField == null) return;

                Setting setting = boundField.GetValue(__instance) as Setting;
                if (setting == null) return;

                if (!string.Equals(setting.Id, EnabledSettingId, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(setting.Id, MultiplierSettingId, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                slider.wholeNumbers = true;
            }
            catch (Exception)
            {
            }
        }

        private static FieldInfo FindField(Type type, string name)
        {
            Type current = type;

            while (current != null)
            {
                FieldInfo field = current.GetField(
                    name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);

                if (field != null) return field;
                current = current.BaseType;
            }

            return null;
        }

        /// <summary>每帧调用（由 ScreenEffectsOverlay.Update 驱动）。</summary>
        public static void Tick()
        {
            if (Time.unscaledTime < _nextScan) return;
            _nextScan = Time.unscaledTime + ScanInterval;

            RefreshSettings();

            bool holding = false;

            try
            {
                Token[] tokens = UnityEngine.Object.FindObjectsOfType<Token>();

                if (tokens != null)
                {
                    foreach (Token token in tokens)
                    {
                        if (token == null) continue;

                        try
                        {
                            if (!token.CurrentlyBeingDragged()) continue;

                            ElementStack stack = token.Payload as ElementStack;
                            if (stack == null) continue;

                            holding = true;
                            break;
                        }
                        catch (Exception)
                        {
                        }
                    }
                }
            }
            catch (Exception)
            {
            }

            if (holding != _holding)
            {
                _holding = holding;
                Log.Info("dragslow: holding card = " + holding + " (enabled=" + _enabled +
                         ", multiplier=" + _multiplier.ToString("0.##") + ")");
            }
        }
    }
}
