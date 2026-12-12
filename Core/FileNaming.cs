using System;
using System.IO;
using System.Text;

namespace HSVideoExport.Core
{
    internal static class FileNaming
    {
        public static string Sanitize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder(s.Length);
            char[] bad = Path.GetInvalidFileNameChars();
            foreach (char c in s)
                if (Array.IndexOf(bad, c) < 0) sb.Append(c);
            return sb.ToString();
        }

        /// <summary>prefix + scene (or "video") + _yyyy-MM-dd_HH-mm-ss + suffix . ext</summary>
        public static string VideoName(string prefix, string sceneName, DateTime now, string suffix, string ext)
        {
            string scene = Sanitize(sceneName);
            if (scene.Length == 0) scene = "video";
            return Sanitize(prefix) + scene + "_" + now.ToString("yyyy-MM-dd_HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture) + Sanitize(suffix) + "." + ext;
        }
    }
}
