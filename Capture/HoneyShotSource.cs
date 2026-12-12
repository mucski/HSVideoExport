using System;
using System.Collections;
using System.Reflection;
using HSUIKit;
using HSVideoExport.Core;
using IllusionPlugin;
using UnityEngine;

namespace HSVideoExport.Capture
{
    /// <summary>HoneyShot's own supersampled capture (CaptureUsingCameras), found by reflection. Returns PNG or JPEG bytes.</summary>
    internal sealed class HoneyShotSource : ICaptureSource
    {
        private delegate byte[] CaptureFn();
        private CaptureFn _capture;

        public string Name { get { return "HoneyShot"; } }
        public bool AlphaOn { get { return false; } }

        public Vector2 OutputSize
        {
            get { return new Vector2(ModPrefs.GetInt("HoneyShot", "output_width", 0, false), ModPrefs.GetInt("HoneyShot", "output_height", 0, false)); }
        }

        public bool Init()
        {
            object plugin = FindPlugin("HoneyShotPlugin");
            if (plugin == null) return false;
            MethodInfo m = plugin.GetType().GetMethod("CaptureUsingCameras", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (ReferenceEquals(m, null) || m.ReturnType != typeof(byte[]) || m.GetParameters().Length != 0)
            {
                Log.Info("capture", "HoneyShot found but CaptureUsingCameras() is missing (different version)");
                return false;
            }
            _capture = (CaptureFn)Delegate.CreateDelegate(typeof(CaptureFn), plugin, m);
            return true;
        }

        internal static object FindPlugin(string name)
        {
            try
            {
                Type pm = Type.GetType("IllusionInjector.PluginManager, IllusionInjector");
                if (ReferenceEquals(pm, null)) return null;
                PropertyInfo p = pm.GetProperty("Plugins", BindingFlags.Static | BindingFlags.Public);
                IEnumerable list = ReferenceEquals(p, null) ? null : p.GetValue(null, null) as IEnumerable;
                if (list == null) return null;
                foreach (object o in list)
                {
                    IPlugin ip = o as IPlugin;
                    if (ip != null && ip.Name == name) return o;
                }
            }
            catch (Exception e) { Log.Error("capture", "plugin lookup: " + e.Message); }
            return null;
        }

        public void BeginRecording() { }

        public bool Capture(ref CapturedFrame f)
        {
            byte[] b = _capture();
            if (b == null || b.Length == 0) return false;
            f.Raw = null;
            f.Encoded = b;
            f.EncodedCodec = ModPrefs.GetBool("HoneyShot", "use_jpeg", false, false) ? "mjpeg" : "png";
            Vector2 s = OutputSize;
            f.Width = (int)s.x; f.Height = (int)s.y;
            return true;
        }

        public void EndRecording() { }

        public void BuildSettingsUI(Transform parent, VoidHandler onChanged)
        {
            KitLayout.Label(parent, "Size, supersampling and PNG/JPEG come from HoneyShot's own settings.", TextRole.Small);
        }

        public void Load(KeyValueConfig c) { }
        public void Save(KeyValueConfig c) { }
    }
}
