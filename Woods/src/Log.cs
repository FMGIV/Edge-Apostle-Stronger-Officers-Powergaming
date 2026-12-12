using System;
using UnityEngine;

namespace JungleStudyCore
{
    internal static class Log
    {
        private const string Prefix = "[Woods] ";

        public static void Info(string msg)
        {
            try { Debug.Log(Prefix + msg); } catch { }
        }

        public static void Warn(string msg)
        {
            try { Debug.LogWarning(Prefix + msg); } catch { }
        }

        public static void Error(string msg)
        {
            try { Debug.LogError(Prefix + msg); } catch { }
        }

        public static void Error(string msg, Exception e)
        {
            try { Debug.LogError(Prefix + msg + " :: " + e); } catch { }
        }
    }
}
