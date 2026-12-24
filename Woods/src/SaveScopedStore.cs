using System;
using System.IO;
using System.Text;
using Newtonsoft.Json.Linq;

namespace JungleStudyCore
{
    /// <summary>
    /// 存档级持久化：一个存档一个 sidecar 文件，存放在模组目录的 saves\ 下。
    /// 键取存档文件名（不含扩展名）；不写入游戏存档本体。
    /// 备份目录（Backups）下的路径一律忽略，避免生成孤儿文件。
    /// </summary>
    internal static class SaveScopedStore
    {
        private const string FolderName = "saves";

        private static string _directory;

        public static string Directory_ { get { return _directory; } }

        public static void Init(string modRoot)
        {
            try
            {
                if (string.IsNullOrEmpty(modRoot))
                {
                    Log.Warn("save store: no mod root folder; per-save persistence disabled");
                    return;
                }

                _directory = Path.Combine(modRoot, FolderName);
                System.IO.Directory.CreateDirectory(_directory);
                Log.Info("save store: " + _directory);
            }
            catch (Exception e)
            {
                Log.Warn("save store: init failed :: " + e.Message);
                _directory = null;
            }
        }

        /// <summary>
        /// 从存档路径推导键名；返回 null 表示该路径不参与记录（空、备份目录等）。
        /// </summary>
        public static string KeyFromPath(string saveFilePath)
        {
            if (string.IsNullOrEmpty(saveFilePath)) return null;

            string normalised = saveFilePath.Replace('/', '\\');
            if (normalised.IndexOf("\\Backups\\", StringComparison.OrdinalIgnoreCase) >= 0) return null;

            string name;
            try
            {
                name = Path.GetFileNameWithoutExtension(saveFilePath);
            }
            catch (Exception)
            {
                return null;
            }

            if (string.IsNullOrEmpty(name)) return null;

            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder(name.Length);

            foreach (char c in name)
            {
                bool bad = false;
                foreach (char i in invalid)
                {
                    if (c == i) { bad = true; break; }
                }
                sb.Append(bad ? '_' : c);
            }

            string key = sb.ToString().Trim();
            return string.IsNullOrEmpty(key) ? null : key;
        }

        public static void Save(string key)
        {
            if (string.IsNullOrEmpty(_directory) || string.IsNullOrEmpty(key)) return;

            try
            {
                JToken vignette = VignetteState.Snapshot();
                JToken fog = FogState.Snapshot();
                JToken frost = FrostState.Snapshot();
                JToken flare = FlareState.Snapshot();
                JToken sea = SeaState.Snapshot();
                JToken glass = GlassState.Snapshot();

                JObject obj = new JObject
                {
                    { "vignette", vignette ?? (JToken)JValue.CreateNull() },
                    { "fog", fog ?? (JToken)JValue.CreateNull() },
                    { "frost", frost ?? (JToken)JValue.CreateNull() },
                    { "flare", flare ?? (JToken)JValue.CreateNull() },
                    { "sea", sea ?? (JToken)JValue.CreateNull() },
                    { "glass", glass ?? (JToken)JValue.CreateNull() }
                };

                File.WriteAllText(Path.Combine(_directory, key + ".json"), obj.ToString());

                Log.Info("save store: wrote '" + key + "' (vignette=" +
                         (VignetteState.HasEffect ? "on" : "off") + ", fog=" +
                         (FogState.HasEffect ? "on" : "off") + ")");
            }
            catch (Exception e)
            {
                Log.Warn("save store: write failed :: " + e.Message);
            }
        }

        public static void Load(string key)
        {
            if (string.IsNullOrEmpty(_directory) || string.IsNullOrEmpty(key))
            {
                ClearRuntime();
                return;
            }

            string path = Path.Combine(_directory, key + ".json");

            if (!File.Exists(path))
            {
                ClearRuntime();
                Log.Info("save store: no record for '" + key + "' -> clean state");
                return;
            }

            try
            {
                JObject obj = JObject.Parse(File.ReadAllText(path));
                VignetteState.Restore(obj["vignette"]);
                FogState.Restore(obj["fog"]);
                FrostState.Restore(obj["frost"]);
                FlareState.Restore(obj["flare"]);
                SeaState.Restore(obj["sea"]);
                GlassState.Restore(obj["glass"]);

                Log.Info("save store: loaded '" + key + "'");
            }
            catch (Exception e)
            {
                Log.Warn("save store: read failed (" + e.Message + ") -> clean state");
                ClearRuntime();
            }
        }

        public static void ClearRuntime()
        {
            VignetteState.Reset();
            FogState.Reset();
            FrostState.Reset();
            FlareState.Reset();
            SeaState.Reset();
            GlassState.Reset();
        }
    }
}
