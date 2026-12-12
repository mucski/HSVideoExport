using System;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace HSVideoExport.Ffmpeg
{
    internal static class Paths
    {
        /// <summary>Game folder (the one holding Plugins and UserData).</summary>
        public static readonly string GameDir = Path.GetDirectoryName(Application.dataPath);

        public static readonly string DataDir = Path.Combine(Path.Combine(GameDir, "Plugins"), "HSVideoExport");

        /// <summary>Folder the DLL was loaded from (can differ from GameDir\Plugins when another launcher loads it).</summary>
        public static string AssemblyDir
        {
            get
            {
                try { return Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location); }
                catch (Exception) { return Path.Combine(GameDir, "Plugins"); }
            }
        }

        public static string Config { get { return Path.Combine(DataDir, "config.txt"); } }
        public static string DefaultOutput { get { return Path.Combine(DataDir, "Output"); } }
        public static string Frames { get { return Path.Combine(DataDir, "Frames"); } }
        public static string FfmpegDir { get { return Path.Combine(DataDir, "ffmpeg"); } }
    }
}
