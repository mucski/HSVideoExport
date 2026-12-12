using System;
using System.IO;

namespace HSVideoExport.Ffmpeg
{
    internal static class FfmpegLocator
    {
        /// <summary>Config override, then the plugin's own ffmpeg folder, then the old VideoExport's, then PATH. Null if none.</summary>
        public static string Find(string overridePath)
        {
            if (!string.IsNullOrEmpty(overridePath) && File.Exists(overridePath)) return overridePath;
            string plugins = Path.Combine(Paths.GameDir, "Plugins");
            string[] candidates =
            {
                Path.Combine(Paths.FfmpegDir, "ffmpeg.exe"),
                Path.Combine(Path.Combine(Path.Combine(Paths.AssemblyDir, "HSVideoExport"), "ffmpeg"), "ffmpeg.exe"),
                Path.Combine(Path.Combine(Path.Combine(plugins, "VideoExport"), "ffmpeg"), "ffmpeg.exe"),
            };
            foreach (string c in candidates)
                if (File.Exists(c)) return c;
            string path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in path.Split(';'))
            {
                try
                {
                    string d = dir.Trim().Trim('"');
                    if (d.Length == 0) continue;
                    string f = Path.Combine(d, "ffmpeg.exe");
                    if (File.Exists(f)) return f;
                }
                catch (ArgumentException) { }
            }
            return null;
        }
    }
}
