using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace HSVideoExport.Core
{
    internal static class ProbeParse
    {
        private static readonly Regex Line = new Regex(@"^\s[VAS][\.FSXBD]{5}\s+(\S+)", RegexOptions.Multiline);

        /// <summary>Encoder names from `ffmpeg -encoders`.</summary>
        public static HashSet<string> Encoders(string output)
        {
            HashSet<string> set = new HashSet<string>();
            foreach (Match m in Line.Matches(output ?? ""))
            {
                string name = m.Groups[1].Value;
                if (name != "=") set.Add(name);
            }
            return set;
        }

        public static string Version(string output)
        {
            const string key = "ffmpeg version ";
            int i = (output ?? "").IndexOf(key);
            if (i < 0) return "";
            int s = i + key.Length, e = output.IndexOf(' ', s);
            return e < 0 ? output.Substring(s).Trim() : output.Substring(s, e - s);
        }
    }
}
