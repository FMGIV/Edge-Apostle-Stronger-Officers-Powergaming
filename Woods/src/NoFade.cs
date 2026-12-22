using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using SecretHistories.Manifestations;
using SecretHistories.Infrastructure.Modding;
using UnityEngine;

namespace JungleStudyCore
{
    /// <summary>
    /// 卡牌「不褪色」开关：在 element JSON 里写 "nofade": true。
    /// 游戏在 CardManifestation.UpdateTimerVisuals 里按剩余寿命把 artwork.color 压暗；
    /// 本类给该方法挂 postfix，对标记过的元素把颜色还原为白色（倒计时数字/图标照常显示）。
    /// </summary>
    internal static class NoFade
    {
        private static readonly HashSet<string> Ids =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private static bool _installed;
        private static HarmonyLib.Harmony _harmony;

        private static FieldInfo _entityIdField;
        private static FieldInfo _artworkField;
        private static PropertyInfo _colorProperty;
        private static PropertyInfo _spriteProperty;

        public static int Count { get { return Ids.Count; } }

        public static void Reload(Mod mod)
        {
            Ids.Clear();

            string persistent;
            try { persistent = Application.persistentDataPath; }
            catch (Exception) { persistent = null; }

            if (string.IsNullOrEmpty(persistent)) return;

            string root = Path.Combine(persistent, "mods");

            if (!Directory.Exists(root)) return;

            string[] files;
            try { files = Directory.GetFiles(root, "*.json", SearchOption.AllDirectories); }
            catch (Exception e)
            {
                Log.Warn("nofade: scan failed :: " + e.Message);
                return;
            }

            int seen = 0;

            foreach (string path in files)
            {
                if (path.IndexOf("\\examples\\", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (path.IndexOf("\\saves\\", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                try
                {
                    string text = File.ReadAllText(path);
                    if (text.IndexOf("nofade", StringComparison.OrdinalIgnoreCase) < 0) continue;

                    JToken token = JToken.Parse(text);
                    seen += Walk(token);
                }
                catch (Exception)
                {
                }
            }

            Log.Info("nofade: " + Ids.Count + " element(s) marked (" + seen + " hit(s))");
        }

        private static int Walk(JToken token)
        {
            int hits = 0;

            JObject obj = token as JObject;

            if (obj != null)
            {
                JToken flag = obj["nofade"];
                JToken idToken = obj["id"];

                if (flag != null && idToken != null && idToken.Type == JTokenType.String)
                {
                    bool on = false;

                    if (flag.Type == JTokenType.Boolean) on = (bool)flag;
                    else if (flag.Type == JTokenType.Integer) on = (int)flag != 0;
                    else if (flag.Type == JTokenType.String) on = string.Equals((string)flag, "true", StringComparison.OrdinalIgnoreCase);

                    if (on)
                    {
                        string id = ((string)idToken).Trim();
                        if (!string.IsNullOrEmpty(id))
                        {
                            Ids.Add(id);
                            hits++;
                        }
                    }
                }

                foreach (JProperty prop in obj.Properties())
                {
                    hits += Walk(prop.Value);
                }

                return hits;
            }

            JArray arr = token as JArray;

            if (arr != null)
            {
                foreach (JToken child in arr)
                {
                    hits += Walk(child);
                }
            }

            return hits;
        }

        public static void Install()
        {
            if (_installed) return;

            try
            {
                Type type = typeof(CardManifestation);

                _entityIdField = type.GetField("_entityId", BindingFlags.Instance | BindingFlags.NonPublic);
                _artworkField = type.GetField("artwork", BindingFlags.Instance | BindingFlags.NonPublic);

                if (_entityIdField == null || _artworkField == null)
                {
                    Log.Warn("nofade: CardManifestation fields not found; disabled");
                    return;
                }

                MethodInfo original = type.GetMethod(
                    "UpdateTimerVisuals",
                    BindingFlags.Instance | BindingFlags.NonPublic,
                    null,
                    new[] { typeof(float), typeof(float), typeof(bool) },
                    null);

                if (original == null)
                {
                    Log.Warn("nofade: CardManifestation.UpdateTimerVisuals not found; disabled");
                    return;
                }

                MethodInfo postfix = typeof(NoFade).GetMethod(
                    "Postfix", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

                _harmony = new HarmonyLib.Harmony("junglestudy.nofade");
                _harmony.Patch(original, postfix: new HarmonyMethod(postfix));

                _installed = true;
                Log.Info("hooked CardManifestation.UpdateTimerVisuals");
            }
            catch (Exception e)
            {
                Log.Error("nofade: install failed", e);
            }
        }

        // ReSharper disable once UnusedMember.Local
        private static void Postfix(object __instance)
        {
            try
            {
                if (__instance == null || Ids.Count == 0) return;

                CardManifestation manifestation = __instance as CardManifestation;
                if (manifestation == null) return;

                string id = (string)_entityIdField.GetValue(manifestation);
                if (string.IsNullOrEmpty(id) || !Ids.Contains(id)) return;

                object artwork = _artworkField.GetValue(manifestation);
                if (artwork == null) return;

                if (_colorProperty == null) _colorProperty = artwork.GetType().GetProperty("color");
                if (_spriteProperty == null) _spriteProperty = artwork.GetType().GetProperty("sprite");

                if (_colorProperty == null) return;

                // 没有图（sprite 为空）的卡保持透明，别强行涂白
                if (_spriteProperty != null)
                {
                    UnityEngine.Object sprite = _spriteProperty.GetValue(artwork, null) as UnityEngine.Object;
                    if (sprite == null) return;
                }

                _colorProperty.SetValue(artwork, Color.white, null);
            }
            catch (Exception)
            {
            }
        }
    }
}
