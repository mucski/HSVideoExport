using System;
using HSKitGuard;
using IllusionPlugin;
using UnityEngine;

namespace HSVideoExport
{
    public class Plugin : IEnhancedPlugin
    {
        public const string PluginVersion = "1.0.0";
        public string Name { get { return "HSVideoExport"; } }
        public string Version { get { return PluginVersion; } }
        public string[] Filter { get { return new[] { "StudioNEO_64", "StudioNEO_32" }; } }

        public void OnApplicationStart()
        {
            try
            {
                if (!KitGuard.Check("HSVideoExport", "1.8.1")) return;
                Start();
            }
            catch (Exception e) { Log.Error("", "OnApplicationStart: " + e); }
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void Start()
        {
            var go = new GameObject("HSVideoExport");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<UI.ExportRoot>();
            try { UI.ToolbarButton.Install(); } catch (Exception e) { Log.Error("", "toolbar: " + e.Message); }
            Log.Info("", "started " + PluginVersion);
        }

        public void OnApplicationQuit() { }
        public void OnLevelWasLoaded(int level) { }
        public void OnLevelWasInitialized(int level) { }
        public void OnFixedUpdate() { }
        public void OnLateUpdate() { }
        public void OnUpdate() { }
    }
}
