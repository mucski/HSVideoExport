using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace HSVideoExport.Core
{
    /// <summary>key=value lines, invariant culture; Save writes only when something changed.</summary>
    internal sealed class KeyValueConfig
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private readonly string _path;
        private readonly Dictionary<string, string> _values = new Dictionary<string, string>();
        private bool _dirty;

        public KeyValueConfig(string path)
        {
            _path = path;
            try
            {
                if (!File.Exists(path)) return;
                foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0 || line.StartsWith("#")) continue;
                    _values[line.Substring(0, eq).Trim()] = line.Substring(eq + 1);
                }
            }
            catch (Exception) { }
        }

        public string Get(string k, string def) { lock (_values) { string v; return _values.TryGetValue(k, out v) ? v : def; } }

        public int GetInt(string k, int def) { int v; return int.TryParse(Get(k, null), NumberStyles.Integer, Inv, out v) ? v : def; }

        public float GetFloat(string k, float def) { float v; return float.TryParse(Get(k, null), NumberStyles.Float, Inv, out v) ? v : def; }

        public bool GetBool(string k, bool def) { string v = Get(k, null); return v == null ? def : v == "true"; }

        public void Set(string k, object v)
        {
            string s = v is bool ? ((bool)v ? "true" : "false") : (v is IFormattable ? ((IFormattable)v).ToString(null, Inv) : (v == null ? "" : v.ToString()));
            s = s.Replace("\r", "").Replace("\n", " ");
            lock (_values)
            {
                string old;
                if (_values.TryGetValue(k, out old) && old == s) return;
                _values[k] = s;
                _dirty = true;
            }
        }

        /// <summary>Thread-safe (the encoder probe saves from its own thread).</summary>
        public void Save() { lock (_values) SaveLocked(); }

        private void SaveLocked()
        {
            if (!_dirty) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path));
                List<string> keys = new List<string>(_values.Keys);
                keys.Sort(StringComparer.Ordinal);
                StringBuilder sb = new StringBuilder();
                foreach (string k in keys) sb.Append(k).Append('=').Append(_values[k]).Append('\n');
                File.WriteAllText(_path, sb.ToString(), new UTF8Encoding(false));
                _dirty = false;
            }
            catch (Exception) { }
        }
    }
}
