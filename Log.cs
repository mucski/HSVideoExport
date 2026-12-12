using System;
using System.IO;
using UnityEngine;

namespace HSVideoExport
{
    // Writes into the shared Plugins/Logs/HSPlugins.debug.log (only when Plugins/Logs/enabled.txt exists),
    // like the other plugins in this project; Debug.Log output does not reach output_log.txt on this install.
    // Errors also go to Debug.LogError.
    internal static class Log
    {
        private const string LogDir = "Plugins/Logs";
        private const string LogPath = LogDir + "/HSPlugins.debug.log";
        private const string EnabledMarker = LogDir + "/enabled.txt";

        public static void Info(string tag, string msg) { Write(tag, msg); }

        public static void Error(string tag, string msg)
        {
            Write(tag, "ERROR " + msg);
            try { Debug.LogError("[HSVideoExport] " + msg); } catch (Exception) { }
        }

        private static void Write(string tag, string msg)
        {
            try
            {
                if (!File.Exists(EnabledMarker)) return;
                File.AppendAllText(LogPath, DateTime.Now.ToString("HH:mm:ss.fff") + "  [HSVideoExport]" + (tag.Length > 0 ? "[" + tag + "]  " : "  ") + msg + Environment.NewLine);
            }
            catch (Exception) { }
        }
    }
}
