using System;
using System.Collections.Generic;
using HSUIKit;
using HSVideoExport.Capture;
using HSVideoExport.Core;
using HSVideoExport.Ffmpeg;
using HSVideoExport.Recording;
using HSVideoExport.Timeline;
using UnityEngine;
using UnityEngine.EventSystems;

namespace HSVideoExport.UI
{
    /// <summary>Owns settings, capture sources, the recorder and the window.</summary>
    internal sealed class ExportRoot : MonoBehaviour
    {
        public static ExportRoot Instance;
        private const string TrayId = "mucski.hsvideoexport";

        public readonly RecordSettings Settings = new RecordSettings();
        public readonly List<ICaptureSource> Sources = new List<ICaptureSource>();
        public Recorder Recorder;
        public KeyValueConfig Config;
        public string FfmpegPath;
        public bool StartOnNextClick;

        private ExportWindow _window;
        private bool _sourcesReady, _trayDone, _probeStarted;
        private float _saveAt = -1f;

        public ICaptureSource CurrentSource
        {
            get { return Sources.Count == 0 ? null : Sources[Mathf.Clamp(Settings.Source, 0, Sources.Count - 1)]; }
        }

        private void Awake()
        {
            Instance = this;
            Config = new KeyValueConfig(Paths.Config);
            Settings.Load(Config);
            Recorder = gameObject.AddComponent<Recorder>();
            FfmpegPath = FfmpegLocator.Find(Settings.FfmpegOverride);
            Log.Info("", "ffmpeg: " + (FfmpegPath ?? "not found"));
        }

        /// <summary>Sources and Timeline are looked up once other plugins have started (first frames of Studio).</summary>
        private void EnsureSources()
        {
            if (_sourcesReady) return;
            _sourcesReady = true;
            TimelineBridge.Init();
            BuiltInSource builtIn = new BuiltInSource();
            builtIn.SetUiHidden = () => { if (_window != null && _window.Window.Visible) _window.Window.Hide(); };
            builtIn.SetUiShown = () => { if (_window != null && !_window.Window.Visible) _window.Window.Show(); };
            foreach (ICaptureSource s in new ICaptureSource[] { builtIn, new HoneyShotSource() })
            {
                try
                {
                    if (!s.Init()) continue;
                    s.Load(Config);
                    Sources.Add(s);
                }
                catch (Exception e) { Log.Error("capture", s.Name + ": " + e.Message); }
            }
        }

        public static void ToggleWindow()
        {
            if (Instance != null) Instance.Toggle();
        }

        private void EnsureWindow()
        {
            EnsureSources();
            if (_window != null) return;
            _window = new ExportWindow(this);
            _window.Build();
            if (!_probeStarted) Reprobe(false);
        }

        public void Toggle()
        {
            try
            {
                EnsureWindow();
                _window.Window.Toggle();
            }
            catch (Exception e) { Log.Error("ui", "window: " + e); }
        }

        public void Reprobe() { Reprobe(true); }

        private void Reprobe(bool force)
        {
            _probeStarted = true;
            if (FfmpegPath != null) EncoderProbe.Instance.Start(FfmpegPath, Config, SystemInfo.graphicsDeviceName, force);
            else EncoderProbe.Instance.Revision++;
        }

        public void FfmpegChanged()
        {
            string p = FfmpegLocator.Find(Settings.FfmpegOverride);
            if (p == FfmpegPath) return;
            FfmpegPath = p;
            Reprobe(false);
        }

        public void SaveSoon() { _saveAt = Time.unscaledTime + 1f; }

        private void SaveNow()
        {
            _saveAt = -1f;
            Settings.Save(Config);
            foreach (ICaptureSource s in Sources) s.Save(Config);
            Config.Save();
        }

        public void RecordOrStop()
        {
            if (Recorder.IsCapturing) { Recorder.Stop(); return; }
            if (Recorder.IsBusy) return;
            EnsureSources();
            if (FfmpegPath == null) { Recorder.Status = "ffmpeg not found."; return; }
            ICaptureSource src = CurrentSource;
            if (src == null) return;
            SaveNow();
            Recorder.StartRecording(Settings, src, FfmpegPath, Config);
        }

        private void Update()
        {
            if (!_trayDone && Time.frameCount > 10) RegisterTray();
            if (StartOnNextClick && Input.GetMouseButtonDown(0) && !Recorder.IsBusy)
            {
                EventSystem es = EventSystem.current;
                if (es == null || !es.IsPointerOverGameObject())
                {
                    StartOnNextClick = false;
                    RecordOrStop();
                }
            }
            if (_window != null && _window.Window.Visible) _window.Tick();
            if (_saveAt > 0f && Time.unscaledTime >= _saveAt) SaveNow();
        }

        private void RegisterTray()
        {
            _trayDone = true;
            try
            {
                EnsureWindow();
                KitTray.Register(TrayId, "Video Export", Plugin.PluginVersion, ToolbarButton.Icon().texture, "", _window.Window);
            }
            catch (Exception e) { Log.Info("ui", "tray not registered: " + e.Message); }
        }

        private void OnApplicationQuit()
        {
            if (_saveAt > 0f) SaveNow();
        }
    }
}
