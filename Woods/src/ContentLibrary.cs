using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using SecretHistories.Infrastructure.Modding;
using UnityEngine;

namespace JungleStudyCore
{
    /// <summary>
    /// 扫描各模组 content 目录下的 JSON 原文，建立
    ///   「配方 id -> 暗角参数」与「配方 id -> 雾气参数」两张表。
    /// 游戏用 Newtonsoft 反序列化时未知字段会被丢弃（日志里的 UNKNOWN PROPERTY），
    /// 所以自定义键必须由本模组自己读原文。
    /// </summary>
    internal static class ContentLibrary
    {
        private const string VignetteKeyword = "vignette";
        private const string FogKeyword = "fog";
        private const string FrostKeyword = "frost";
        private const string FlareKeyword = "flare";
        private const string SeaKeyword = "sea";
        private const string GlassKeyword = "glass";
        private const long MaxFileBytes = 16L * 1024 * 1024;

        private static readonly Dictionary<string, VignetteSpec> VignettesById =
            new Dictionary<string, VignetteSpec>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, FogSpec> FogsById =
            new Dictionary<string, FogSpec>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, FrostSpec> FrostsById =
            new Dictionary<string, FrostSpec>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, FlareSpec> FlaresById =
            new Dictionary<string, FlareSpec>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, SeaSpec> SeasById =
            new Dictionary<string, SeaSpec>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, GlassSpec> GlassesById =
            new Dictionary<string, GlassSpec>(StringComparer.OrdinalIgnoreCase);

        public static int VignetteCount { get { return VignettesById.Count; } }
        public static int FogCount { get { return FogsById.Count; } }
        public static int FrostCount { get { return FrostsById.Count; } }
        public static int FlareCount { get { return FlaresById.Count; } }
        public static int SeaCount { get { return SeasById.Count; } }
        public static int GlassCount { get { return GlassesById.Count; } }

        public static bool TryGetVignette(string recipeId, out VignetteSpec spec)
        {
            spec = null;
            if (string.IsNullOrEmpty(recipeId)) return false;
            return VignettesById.TryGetValue(recipeId.Trim(), out spec);
        }

        public static bool TryGetFog(string recipeId, out FogSpec spec)
        {
            spec = null;
            if (string.IsNullOrEmpty(recipeId)) return false;
            return FogsById.TryGetValue(recipeId.Trim(), out spec);
        }

        public static bool TryGetFrost(string recipeId, out FrostSpec spec)
        {
            spec = null;
            if (string.IsNullOrEmpty(recipeId)) return false;
            return FrostsById.TryGetValue(recipeId.Trim(), out spec);
        }

        public static bool TryGetFlare(string recipeId, out FlareSpec spec)
        {
            spec = null;
            if (string.IsNullOrEmpty(recipeId)) return false;
            return FlaresById.TryGetValue(recipeId.Trim(), out spec);
        }

        public static bool TryGetSea(string recipeId, out SeaSpec spec)
        {
            spec = null;
            if (string.IsNullOrEmpty(recipeId)) return false;
            return SeasById.TryGetValue(recipeId.Trim(), out spec);
        }

        public static bool TryGetGlass(string recipeId, out GlassSpec spec)
        {
            spec = null;
            if (string.IsNullOrEmpty(recipeId)) return false;
            return GlassesById.TryGetValue(recipeId.Trim(), out spec);
        }

        public static void Reload(Mod mod)
        {
            VignettesById.Clear();
            FogsById.Clear();
            FrostsById.Clear();
            FlaresById.Clear();
            SeasById.Clear();
            GlassesById.Clear();

            List<string> roots = CollectRoots(mod);
            int fileCount = 0;
            int vignetteHits = 0;
            int fogHits = 0;
            int frostHits = 0;
            int flareHits = 0;
            int seaHits = 0;
            int glassHits = 0;

            foreach (string root in roots)
            {
                string[] paths;
                try
                {
                    paths = Directory.GetFiles(root, "*.json", SearchOption.AllDirectories);
                }
                catch (Exception e)
                {
                    Log.Warn("scan failed for " + root + " :: " + e.Message);
                    continue;
                }

                foreach (string path in paths)
                {
                    if (path.IndexOf("\\examples\\", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (path.IndexOf("\\saves\\", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                    fileCount++;
                    try
                    {
                        int v, f, fr, fl, se, gl;
                        ScanFile(path, out v, out f, out fr, out fl, out se, out gl);
                        vignetteHits += v;
                        fogHits += f;
                        frostHits += fr;
                        flareHits += fl;
                        seaHits += se;
                        glassHits += gl;
                    }
                    catch (Exception e)
                    {
                        Log.Warn("skip " + path + " :: " + e.Message);
                    }
                }
            }

            Log.Info("scanned " + fileCount + " json file(s) under " + roots.Count + " root(s); " +
                     "vignette: " + VignettesById.Count + " recipe(s) from " + vignetteHits + " match(es); " +
                     "fog: " + FogsById.Count + " recipe(s) from " + fogHits + " match(es); " +
                     "frost: " + FrostsById.Count + " recipe(s) from " + frostHits + " match(es); " +
                     "flare: " + FlaresById.Count + " recipe(s) from " + flareHits + " match(es); " +
                     "sea: " + SeasById.Count + " recipe(s) from " + seaHits + " match(es); " +
                     "glass: " + GlassesById.Count + " recipe(s) from " + glassHits + " match(es).");

            foreach (KeyValuePair<string, VignetteSpec> kv in VignettesById)
            {
                Log.Info("  vignette '" + kv.Key + "' -> " + kv.Value);
            }

            foreach (KeyValuePair<string, FogSpec> kv in FogsById)
            {
                Log.Info("  fog      '" + kv.Key + "' -> " + kv.Value);
            }

            foreach (KeyValuePair<string, FrostSpec> kv in FrostsById)
            {
                Log.Info("  frost    '" + kv.Key + "' -> " + kv.Value);
            }

            foreach (KeyValuePair<string, GlassSpec> kv in GlassesById)
            {
                Log.Info("  glass    '" + kv.Key + "' -> " + kv.Value);
            }

            foreach (KeyValuePair<string, SeaSpec> kv in SeasById)
            {
                Log.Info("  sea      '" + kv.Key + "' -> " + kv.Value);
            }

            foreach (KeyValuePair<string, FlareSpec> kv in FlaresById)
            {
                Log.Info("  flare    '" + kv.Key + "' -> " + kv.Value);
            }
        }

        private static List<string> CollectRoots(Mod mod)
        {
            List<string> roots = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            Action<string> add = delegate(string p)
            {
                if (string.IsNullOrEmpty(p)) return;
                string full;
                try { full = Path.GetFullPath(p); } catch { return; }
                if (!Directory.Exists(full)) return;
                if (seen.Add(full)) roots.Add(full);
            };

            try
            {
                string persistent = Application.persistentDataPath;
                if (!string.IsNullOrEmpty(persistent))
                {
                    add(Path.Combine(persistent, "mods"));
                }
            }
            catch (Exception e)
            {
                Log.Warn("persistentDataPath unavailable :: " + e.Message);
            }

            try
            {
                if (mod != null && !string.IsNullOrEmpty(mod.ModRootFolder))
                {
                    add(mod.ModRootFolder);

                    DirectoryInfo dir = new DirectoryInfo(mod.ModRootFolder);
                    DirectoryInfo parent = dir.Parent;
                    if (parent != null && parent.Parent != null &&
                        string.Equals(parent.Parent.Name, "content", StringComparison.OrdinalIgnoreCase))
                    {
                        add(parent.FullName);
                    }
                }
            }
            catch (Exception e)
            {
                Log.Warn("ModRootFolder unavailable :: " + e.Message);
            }

            return roots;
        }

        private static void ScanFile(string path, out int vignettes, out int fogs, out int frosts, out int flares, out int seas, out int glasses)
        {
            vignettes = 0;
            fogs = 0;
            frosts = 0;
            flares = 0;
            seas = 0;
            glasses = 0;

            FileInfo info = new FileInfo(path);
            if (info.Length <= 0 || info.Length > MaxFileBytes) return;

            string text = File.ReadAllText(path);
            bool maybeVignette = text.IndexOf(VignetteKeyword, StringComparison.OrdinalIgnoreCase) >= 0;
            bool maybeFog = text.IndexOf(FogKeyword, StringComparison.OrdinalIgnoreCase) >= 0;
            bool maybeFrost = text.IndexOf(FrostKeyword, StringComparison.OrdinalIgnoreCase) >= 0;
            bool maybeFlare = text.IndexOf(FlareKeyword, StringComparison.OrdinalIgnoreCase) >= 0;
            bool maybeSea = text.IndexOf("\"" + SeaKeyword + "\"", StringComparison.OrdinalIgnoreCase) >= 0;
            bool maybeGlass = text.IndexOf("\"" + GlassKeyword + "\"", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!maybeVignette && !maybeFog && !maybeFrost && !maybeFlare && !maybeSea && !maybeGlass) return;

            JToken token;
            try
            {
                token = JToken.Parse(text);
            }
            catch (Exception)
            {
                return;
            }

            Walk(token, path, ref vignettes, ref fogs, ref frosts, ref flares, ref seas, ref glasses);
        }

        private static void Walk(JToken token, string path, ref int vignettes, ref int fogs, ref int frosts, ref int flares, ref int seas, ref int glasses)
        {
            JObject obj = token as JObject;
            if (obj == null)
            {
                JArray arr = token as JArray;
                if (arr == null) return;

                foreach (JToken child in arr)
                {
                    Walk(child, path, ref vignettes, ref fogs, ref frosts, ref flares, ref seas, ref glasses);
                }

                return;
            }

            string id = null;
            JToken vignetteToken = null;
            JToken fogToken = null;
            JToken frostToken = null;
            JToken flareToken = null;
            JToken seaToken = null;
            JToken glassToken = null;

            foreach (JProperty prop in obj.Properties())
            {
                if (string.Equals(prop.Name, "id", StringComparison.OrdinalIgnoreCase) &&
                    prop.Value.Type == JTokenType.String)
                {
                    id = (string)prop.Value;
                }
                else if (string.Equals(prop.Name, VignetteKeyword, StringComparison.OrdinalIgnoreCase))
                {
                    vignetteToken = prop.Value;
                }
                else if (string.Equals(prop.Name, FogKeyword, StringComparison.OrdinalIgnoreCase))
                {
                    fogToken = prop.Value;
                }
                else if (string.Equals(prop.Name, FrostKeyword, StringComparison.OrdinalIgnoreCase))
                {
                    frostToken = prop.Value;
                }
                else if (string.Equals(prop.Name, FlareKeyword, StringComparison.OrdinalIgnoreCase))
                {
                    flareToken = prop.Value;
                }
                else if (string.Equals(prop.Name, SeaKeyword, StringComparison.OrdinalIgnoreCase))
                {
                    seaToken = prop.Value;
                }
                else if (string.Equals(prop.Name, GlassKeyword, StringComparison.OrdinalIgnoreCase))
                {
                    glassToken = prop.Value;
                }
            }

            bool hasId = !string.IsNullOrEmpty(id);

            if (vignetteToken != null)
            {
                if (!hasId)
                {
                    Log.Warn("vignette found without a sibling \"id\" in " + path + " (ignored)");
                }
                else
                {
                    string error;
                    VignetteSpec spec = VignetteSpec.Parse(vignetteToken, out error);
                    if (spec != null)
                    {
                        VignettesById[id.Trim()] = spec;
                        vignettes++;
                    }
                    else
                    {
                        Log.Warn("vignette for '" + id + "' ignored (" + error + ") in " + path);
                    }
                }
            }

            if (fogToken != null)
            {
                if (!hasId)
                {
                    Log.Warn("fog found without a sibling \"id\" in " + path + " (ignored)");
                }
                else
                {
                    string error;
                    FogSpec spec = FogSpec.Parse(fogToken, out error);
                    if (spec != null)
                    {
                        FogsById[id.Trim()] = spec;
                        fogs++;
                    }
                    else
                    {
                        Log.Warn("fog for '" + id + "' ignored (" + error + ") in " + path);
                    }
                }
            }

            if (frostToken != null)
            {
                if (!hasId)
                {
                    Log.Warn("frost found without a sibling \"id\" in " + path + " (ignored)");
                }
                else
                {
                    string error;
                    FrostSpec spec = FrostSpec.Parse(frostToken, out error);
                    if (spec != null)
                    {
                        FrostsById[id.Trim()] = spec;
                        frosts++;
                    }
                    else
                    {
                        Log.Warn("frost for '" + id + "' ignored (" + error + ") in " + path);
                    }
                }
            }

            if (flareToken != null)
            {
                if (!hasId)
                {
                    Log.Warn("flare found without a sibling \"id\" in " + path + " (ignored)");
                }
                else
                {
                    string error;
                    FlareSpec spec = FlareSpec.Parse(flareToken, out error);
                    if (spec != null)
                    {
                        FlaresById[id.Trim()] = spec;
                        flares++;
                    }
                    else
                    {
                        Log.Warn("flare for '" + id + "' ignored (" + error + ") in " + path);
                    }
                }
            }

            if (seaToken != null)
            {
                if (!hasId)
                {
                    Log.Warn("sea found without a sibling \"id\" in " + path + " (ignored)");
                }
                else
                {
                    string error;
                    SeaSpec spec = SeaSpec.Parse(seaToken, out error);
                    if (spec != null)
                    {
                        SeasById[id.Trim()] = spec;
                        seas++;
                    }
                    else
                    {
                        Log.Warn("sea for '" + id + "' ignored (" + error + ") in " + path);
                    }
                }
            }

            if (glassToken != null)
            {
                if (!hasId)
                {
                    Log.Warn("glass found without a sibling \"id\" in " + path + " (ignored)");
                }
                else
                {
                    string error;
                    GlassSpec spec = GlassSpec.Parse(glassToken, out error);
                    if (spec != null)
                    {
                        GlassesById[id.Trim()] = spec;
                        glasses++;
                    }
                    else
                    {
                        Log.Warn("glass for '" + id + "' ignored (" + error + ") in " + path);
                    }
                }
            }

            foreach (JProperty prop in obj.Properties())
            {
                Walk(prop.Value, path, ref vignettes, ref fogs, ref frosts, ref flares, ref seas, ref glasses);
            }
        }
    }
}
