using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using SecretHistories.Core;
using SecretHistories.Commands;
using SecretHistories.Entities;
using SecretHistories.Spheres;
using SecretHistories.UI;
using SecretHistories.Infrastructure.Modding;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace JungleStudyCore
{
    /// <summary>
    /// 单张卡牌改名：在指定配方（默认 abandon.nameplate.end）运行期间，
    /// 在指定卡槽（默认 needsfriend）右侧显示一个输入框；配方完成时把文字写进
    /// 该卡槽里那张卡的 Illuminations["csx.name"]，并给 ElementStack.Label 挂 postfix 显示它。
    /// 只动槽位里的卡，触发卡不受影响。
    /// </summary>
    internal static class RenameFeature
    {
        public const string CustomNameKey = "csx.name";

        private static string _recipeId = "abandon.nameplate.end";
        private static string _slotId = "needsfriend";

        public static string RecipeId { get { return _recipeId; } }
        public static string SlotId { get { return _slotId; } }

        private sealed class InputHandle
        {
            public GameObject Root;
            public TMP_InputField Field;
            public Sphere Slot;

            // 配方完成前游戏会把卡槽里的卡移走，所以要在槽位还有卡时先记住它们
            public readonly List<ElementStack> CapturedStacks = new List<ElementStack>();
            public readonly List<Token> CapturedTokens = new List<Token>();
        }

        private static readonly Dictionary<string, InputHandle> Handles =
            new Dictionary<string, InputHandle>(StringComparer.OrdinalIgnoreCase);

        private static readonly HashSet<string> CompletedRuns =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private static HarmonyLib.Harmony _harmony;
        private static bool _installed;
        private static float _nextScan;

        public static void ReadConfig(Mod mod)
        {
            try
            {
                if (mod == null || string.IsNullOrEmpty(mod.ModRootFolder)) return;

                string path = Path.Combine(mod.ModRootFolder, "rename.txt");
                if (!File.Exists(path)) return;

                foreach (string line in File.ReadAllLines(path))
                {
                    string text = line.Trim();
                    if (text.Length == 0 || text.StartsWith("#")) continue;

                    int eq = text.IndexOf('=');
                    if (eq <= 0) continue;

                    string key = text.Substring(0, eq).Trim();
                    string value = text.Substring(eq + 1).Trim();
                    if (string.IsNullOrEmpty(value)) continue;

                    if (key.Equals("recipe", StringComparison.OrdinalIgnoreCase)) _recipeId = value;
                    else if (key.Equals("slot", StringComparison.OrdinalIgnoreCase)) _slotId = value;
                }

                Log.Info("rename config: recipe=" + _recipeId + ", slot=" + _slotId);
            }
            catch (Exception e)
            {
                Log.Warn("rename config read failed :: " + e.Message);
            }
        }

        public static void Install()
        {
            if (_installed) return;

            try
            {
                _harmony = new HarmonyLib.Harmony("junglestudy.rename");

                // 1) 显示层：给 ElementStack.Label 挂 postfix
                PatchGetter(typeof(ElementStack), "Label", "LabelPostfix");
                PatchGetter(typeof(ElementStack), "MetafictionalLabel", "LabelPostfix");

                // 2) 配方完成：拿到 Situation，做改名
                PatchCompletion(typeof(RecipeCompletionEffectCommand));
                PatchCompletion(typeof(RecipeCompletionNotesCommand));

                _installed = true;
                Log.Info("rename: hooks installed (recipe=" + _recipeId + ", slot=" + _slotId + ")");
            }
            catch (Exception e)
            {
                Log.Error("rename: install failed", e);
            }
        }

        private static void PatchGetter(Type type, string propertyName, string postfixName)
        {
            PropertyInfo prop = type.GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public);

            if (prop == null)
            {
                Log.Warn("rename: property not found: " + type.Name + "." + propertyName);
                return;
            }

            MethodInfo getter = prop.GetGetMethod();
            if (getter == null)
            {
                Log.Warn("rename: getter not found: " + type.Name + "." + propertyName);
                return;
            }

            MethodInfo postfix = typeof(RenameFeature).GetMethod(
                postfixName, BindingFlags.Static | BindingFlags.NonPublic);

            _harmony.Patch(getter, postfix: new HarmonyMethod(postfix));
            Log.Info("rename: hooked " + type.Name + ".get_" + propertyName);
        }

        private static void PatchCompletion(Type commandType)
        {
            MethodInfo target = commandType.GetMethod(
                "Execute",
                BindingFlags.Instance | BindingFlags.Public,
                null,
                new[] { typeof(Situation) },
                null);

            if (target == null)
            {
                Log.Warn("rename: " + commandType.Name + ".Execute(Situation) not found");
                return;
            }

            MethodInfo postfix = typeof(RenameFeature).GetMethod(
                "OnRecipeCompleted", BindingFlags.Static | BindingFlags.NonPublic);

            _harmony.Patch(target, postfix: new HarmonyMethod(postfix));
            Log.Info("rename: hooked " + commandType.Name + ".Execute(Situation)");
        }

        // ---------------------------------------------------------------- harmony

        // ReSharper disable once UnusedMember.Local
        private static void LabelPostfix(ElementStack __instance, ref string __result)
        {
            try
            {
                if (__instance == null) return;

                string custom = __instance.GetIllumination(CustomNameKey);
                if (!string.IsNullOrEmpty(custom)) __result = custom;
            }
            catch (Exception)
            {
            }
        }

        // ReSharper disable once UnusedMember.Local
        private static void OnRecipeCompleted(object __instance, Situation situation)
        {
            try
            {
                if (__instance == null || situation == null) return;

                Recipe recipe = ReadRecipe(__instance);
                if (recipe == null) return;
                if (!string.Equals(recipe.Id, _recipeId, StringComparison.OrdinalIgnoreCase)) return;

                string key = KeyOf(situation);

                // 两类完成命令（Effect / Notes）会各触发一次，只处理第一次
                if (CompletedRuns.Contains(key)) return;

                InputHandle handle;
                Handles.TryGetValue(key, out handle);

                string typed = handle != null && handle.Field != null ? handle.Field.text : null;
                typed = typed != null ? typed.Trim() : null;

                if (string.IsNullOrEmpty(typed))
                {
                    Log.Info("rename: recipe '" + recipe.Id + "' completed, but name box is empty" +
                             " (focused=" + (handle != null && handle.Field != null && handle.Field.isFocused) + ")" +
                             "; nothing renamed");
                }
                else
                {
                    int applied = ApplyName(situation, typed, handle);
                    Log.Info("rename: '" + typed + "' applied to " + applied +
                             " card(s) in slot '" + _slotId + "' (trigger card untouched)");
                }

                Cleanup(key);
                CompletedRuns.Add(key);
            }
            catch (Exception e)
            {
                Log.Warn("rename: completion handler failed :: " + e.Message);
            }
        }

        // ---------------------------------------------------------------- core

        private static string KeyOf(Situation situation)
        {
            try
            {
                if (situation != null && !string.IsNullOrEmpty(situation.Id)) return situation.Id;
            }
            catch (Exception)
            {
            }

            return situation != null ? "sit:" + situation.GetHashCode() : "sit:?";
        }

        private static Recipe ReadRecipe(object command)
        {
            try
            {
                PropertyInfo prop = command.GetType().GetProperty(
                    "Recipe", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

                return prop != null ? prop.GetValue(command, null) as Recipe : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static int ApplyName(Situation situation, string name, InputHandle handle)
        {
            int count = 0;

            // 1) 正常：卡槽里还有卡
            foreach (Sphere sphere in situation.GetSpheres())
            {
                if (sphere == null || sphere.GoverningSphereSpec == null) continue;
                if (!string.Equals(sphere.GoverningSphereSpec.Id, _slotId, StringComparison.OrdinalIgnoreCase)) continue;

                foreach (Token token in sphere.GetElementTokens())
                {
                    if (token == null) continue;

                    ElementStack stack = token.Payload as ElementStack;
                    if (stack == null) continue;

                    stack.SetIllumination(CustomNameKey, name);
                    count++;

                    try { token.UpdateVisuals(); } catch (Exception) { }
                }
            }

            // 2) 兜底：配方完成前槽位已被清空（EvictOutputCommand 先于完成命令执行）
            if (count == 0 && handle != null)
            {
                foreach (ElementStack stack in handle.CapturedStacks)
                {
                    if (stack == null) continue;

                    stack.SetIllumination(CustomNameKey, name);
                    count++;
                }

                foreach (Token token in handle.CapturedTokens)
                {
                    if (token == null) continue;
                    try { token.UpdateVisuals(); } catch (Exception) { }
                }
            }

            return count;
        }

        private static void CaptureSlot(InputHandle handle, string key)
        {
            if (handle == null || handle.Slot == null) return;

            try
            {
                List<Token> tokens = handle.Slot.GetElementTokens();
                if (tokens == null) return;

                int added = 0;

                foreach (Token token in tokens)
                {
                    if (token == null) continue;

                    ElementStack stack = token.Payload as ElementStack;
                    if (stack == null) continue;

                    if (!handle.CapturedStacks.Contains(stack))
                    {
                        handle.CapturedStacks.Add(stack);
                        added++;
                    }

                    if (!handle.CapturedTokens.Contains(token)) handle.CapturedTokens.Add(token);
                }

                if (added > 0)
                {
                    Log.Info("rename: remembered " + handle.CapturedStacks.Count +
                             " card(s) from slot '" + _slotId + "'");
                }
            }
            catch (Exception)
            {
            }
        }

        private static Sphere FindSlotSphere(Situation situation)
        {
            try
            {
                foreach (Sphere sphere in situation.GetSpheres())
                {
                    if (sphere == null || sphere.GoverningSphereSpec == null) continue;
                    if (string.Equals(sphere.GoverningSphereSpec.Id, _slotId, StringComparison.OrdinalIgnoreCase))
                    {
                        return sphere;
                    }
                }
            }
            catch (Exception)
            {
            }

            return null;
        }

        // ---------------------------------------------------------------- ui

        /// <summary>每帧调用（由 ScreenEffectsOverlay.Update 驱动）。</summary>
        public static void Tick()
        {
            if (Time.unscaledTime < _nextScan) return;
            _nextScan = Time.unscaledTime + 0.25f;

            try
            {
                HashSet<string> active = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                HashSet<string> alive = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (Token token in UnityEngine.Object.FindObjectsOfType<Token>())
                {
                    if (token == null) continue;

                    Situation situation;
                    try { situation = token.Payload as Situation; } catch (Exception) { continue; }
                    if (situation == null) continue;

                    string current = null;
                    try { current = situation.CurrentRecipeId; } catch (Exception) { }

                    string key = KeyOf(situation);
                    alive.Add(key);

                    if (string.Equals(current, _recipeId, StringComparison.OrdinalIgnoreCase))
                    {
                        if (CompletedRuns.Contains(key)) continue;

                        active.Add(key);
                        EnsureHandle(situation, key);

                        InputHandle handle;
                        if (Handles.TryGetValue(key, out handle)) CaptureSlot(handle, key);
                    }
                    else
                    {
                        // 配方已切走：本次命名流程结束，允许下一次重新开始
                        CompletedRuns.Remove(key);
                    }
                }

                // 清理已经不在运行中的输入框
                if (Handles.Count > 0)
                {
                    List<string> gone = null;

                    foreach (KeyValuePair<string, InputHandle> kv in Handles)
                    {
                        if (active.Contains(kv.Key)) continue;

                        if (gone == null) gone = new List<string>();
                        gone.Add(kv.Key);
                    }

                    if (gone != null)
                    {
                        foreach (string key in gone) Cleanup(key);
                    }
                }

                // 清理已被销毁的处境的完成标记
                if (CompletedRuns.Count > 0)
                {
                    List<string> stale = null;
                    foreach (string key in CompletedRuns)
                    {
                        if (alive.Contains(key)) continue;
                        if (stale == null) stale = new List<string>();
                        stale.Add(key);
                    }

                    if (stale != null)
                    {
                        foreach (string key in stale) CompletedRuns.Remove(key);
                    }
                }
            }
            catch (Exception e)
            {
                Log.Warn("rename: tick failed :: " + e.Message);
            }
        }

        private static void EnsureHandle(Situation situation, string key)
        {
            InputHandle existing;
            if (Handles.TryGetValue(key, out existing) && existing.Root != null) return;

            Sphere slot = FindSlotSphere(situation);
            if (slot == null) return;

            RectTransform slotRt = slot.GetRectTransform();
            if (slotRt == null || slotRt.parent == null) return;

            // 找到槽位所在的 Canvas，确保那一层有 GraphicRaycaster。
            // 没有 GraphicRaycaster 的 Canvas 上点击不会派发给 InputField → 无法聚焦、无法输入。
            Canvas canvas = slotRt.GetComponentInParent<Canvas>();
            Transform parentForField = canvas != null ? canvas.transform : slotRt.parent;

            if (canvas != null && canvas.GetComponent<GraphicRaycaster>() == null)
            {
                canvas.gameObject.AddComponent<GraphicRaycaster>();
                Log.Info("rename: added GraphicRaycaster to canvas '" + canvas.name + "'");
            }

            TMP_FontAsset font = FindFont(slot);
            if (font == null)
            {
                Log.Warn("rename: no TMP font available in scene; name box disabled");
                return;
            }

            GameObject root = new GameObject("WoodsRenameInput", typeof(RectTransform));
            root.SetActive(false);
            root.transform.SetParent(parentForField, false);

            RectTransform rt = (RectTransform)root.transform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(200f, 36f);

            Image background = root.AddComponent<Image>();
            background.color = new Color(0.08f, 0.08f, 0.08f, 0.9f);
            background.raycastTarget = true;

            GameObject area = new GameObject("Text Area", typeof(RectTransform));
            area.transform.SetParent(root.transform, false);
            RectTransform areaRt = (RectTransform)area.transform;
            areaRt.anchorMin = Vector2.zero;
            areaRt.anchorMax = Vector2.one;
            areaRt.offsetMin = new Vector2(8f, 4f);
            areaRt.offsetMax = new Vector2(-8f, -4f);
            area.AddComponent<RectMask2D>();

            GameObject placeholder = new GameObject("Placeholder", typeof(RectTransform));
            placeholder.transform.SetParent(area.transform, false);
            Stretch((RectTransform)placeholder.transform);
            TextMeshProUGUI phText = placeholder.AddComponent<TextMeshProUGUI>();
            phText.font = font;
            phText.fontSize = 20f;
            phText.color = new Color(1f, 1f, 1f, 0.45f);
            phText.alignment = TextAlignmentOptions.MidlineLeft;
            phText.enableWordWrapping = false;
            phText.raycastTarget = false;
            phText.text = "输入新名字";

            GameObject textGo = new GameObject("Text", typeof(RectTransform));
            textGo.transform.SetParent(area.transform, false);
            Stretch((RectTransform)textGo.transform);
            TextMeshProUGUI textComp = textGo.AddComponent<TextMeshProUGUI>();
            textComp.font = font;
            textComp.fontSize = 20f;
            textComp.color = Color.white;
            textComp.alignment = TextAlignmentOptions.MidlineLeft;
            textComp.enableWordWrapping = false;
            textComp.raycastTarget = true;

            TMP_InputField field = root.AddComponent<TMP_InputField>();
            field.textViewport = areaRt;
            field.textComponent = textComp;
            field.placeholder = phText;
            field.fontAsset = font;
            field.lineType = TMP_InputField.LineType.SingleLine;
            field.characterLimit = 24;
            field.restoreOriginalTextOnEscape = false;
            field.interactable = true;

            // 摆到卡槽右侧
            root.transform.SetAsLastSibling();
            Vector3 worldRight = slotRt.TransformPoint(new Vector3(
                slotRt.rect.xMax + 24f + 100f, slotRt.rect.center.y, 0f));
            rt.position = worldRight;

            root.SetActive(true);

            // 自动聚焦：省得玩家以为输入框没反应
            try
            {
                if (UnityEngine.EventSystems.EventSystem.current != null)
                {
                    UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(root);
                }

                field.ActivateInputField();
            }
            catch (Exception)
            {
            }

            Handles[key] = new InputHandle { Root = root, Field = field, Slot = slot };

            LogUiContext(canvas, font);
            Log.Info("rename: name box shown next to slot '" + _slotId + "'");
        }

        private static void LogUiContext(Canvas canvas, TMP_FontAsset font)
        {
            try
            {
                UnityEngine.EventSystems.EventSystem es = UnityEngine.EventSystems.EventSystem.current;

                Log.Info("rename: ui context: EventSystem=" + (es != null ? es.name : "<null>") +
                         ", inputModule=" + (es != null && es.currentInputModule != null
                             ? es.currentInputModule.GetType().Name : "<null>") +
                         ", canvas=" + (canvas != null ? canvas.name + "/" + canvas.renderMode : "<null>") +
                         ", raycaster=" + (canvas != null && canvas.GetComponent<GraphicRaycaster>() != null) +
                         ", font=" + (font != null ? font.name : "<null>"));
            }
            catch (Exception e)
            {
                Log.Warn("rename: ui context log failed :: " + e.Message);
            }
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static TMP_FontAsset FindFont(Sphere slot)
        {
            // 1) 槽位所在 UI 的字体：一定带中文，和游戏文字一致
            try
            {
                if (slot != null)
                {
                    foreach (TMP_Text text in slot.GetComponentsInChildren<TMP_Text>(true))
                    {
                        if (text != null && text.font != null) return text.font;
                    }
                }
            }
            catch (Exception)
            {
            }

            // 2) 场景里任一含中文的 TMP 文本的字体
            try
            {
                TMP_Text[] texts = UnityEngine.Object.FindObjectsOfType<TMP_Text>();
                TMP_FontAsset any = null;

                foreach (TMP_Text text in texts)
                {
                    if (text == null || text.font == null) continue;
                    if (any == null) any = text.font;

                    string s = text.text;
                    if (string.IsNullOrEmpty(s)) continue;

                    foreach (char c in s)
                    {
                        if (c >= 0x2E80) return text.font;
                    }
                }

                if (any != null) return any;
            }
            catch (Exception)
            {
            }

            try
            {
                return TMP_Settings.defaultFontAsset;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static void Cleanup(string key)
        {
            InputHandle handle;
            if (!Handles.TryGetValue(key, out handle)) return;

            Handles.Remove(key);

            try
            {
                if (handle.Root != null) UnityEngine.Object.Destroy(handle.Root);
            }
            catch (Exception)
            {
            }
        }
    }
}
