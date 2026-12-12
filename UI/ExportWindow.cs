using System;
using System.Collections.Generic;
using System.IO;
using HSUIKit;
using HSVideoExport.Capture;
using HSVideoExport.Core;
using HSVideoExport.Ffmpeg;
using HSVideoExport.Recording;
using HSVideoExport.Timeline;
using UnityEngine;
using UnityEngine.UI;

namespace HSVideoExport.UI
{
    /// <summary>The exporter's HSUIKit window. Structural changes (source, format, limit mode, presets) rebuild the content.</summary>
    internal sealed class ExportWindow
    {
        private static readonly string[] ContainerNames = { "WebM", "MP4", "MKV", "MOV", "GIF", "PNG images" };
        private static readonly string[] LimitNames = { "Frames", "Seconds", "Animation", "Timeline" };
        private static readonly string[] RotationNames = { "None", "90° CW", "180°", "90° CCW" };
        private static readonly int[] RotationValues = { 0, 90, 180, 270 };
        private static readonly string[] MkvAudioNames = { "Opus", "AAC", "FLAC", "PCM" };
        private static readonly string[] MkvAudioCodecs = { "libopus", "aac", "flac", "pcm_s16le" };
        private static readonly int[] Bitrates = { 96, 128, 160, 192, 256 };

        private readonly ExportRoot _root;
        public KitWindow Window;
        private RectTransform _content;
        private CanvasGroup _settingsGroup;
        private bool _showAdvanced;
        private bool _rebuildQueued;

        // live widgets
        private KitText _size, _estimate, _sound, _status, _warning, _ffmpegInfo, _example, _qualityValue, _encoderHint;
        private KitButton _record, _openOutput;
        private KitDropdown _encoder;
        private List<EncoderDef> _encoderList = new List<EncoderDef>();
        private RectTransform _barFill;
        private KitSwitch _nextClick;
        private int _probeRevision = -1;
        private float _nextSlow;
        private float _lastProgress = -1f;
        private string _lastSize, _lastEstimate, _lastSound;
        private RecState _lastState = (RecState)(-1);

        public ExportWindow(ExportRoot root) { _root = root; }

        private RecordSettings S { get { return _root.Settings; } }

        public void Build()
        {
            Window = KitWindow.Create("Video Export", 460f, 760f)
                .Resizable(new Vector2(400f, 360f), new Vector2(900f, 1600f))
                .Remember("HSVideoExport");
            Window.VisibilityChanged += v => ToolbarButton.SetOn(v);
            _content = KitScroll.Create(Window.Content).Content;
            Fill();
        }

        public void QueueRebuild() { _rebuildQueued = true; }

        private void Rebuild()
        {
            _rebuildQueued = false;
            for (int i = _content.childCount - 1; i >= 0; i--)
            {
                GameObject g = _content.GetChild(i).gameObject;
                g.SetActive(false);
                UnityEngine.Object.Destroy(g);
            }
            _probeRevision = -1;
            _lastSize = _lastEstimate = _lastSound = null;
            _lastProgress = -1f;
            _lastState = (RecState)(-1);
            Fill();
        }

        private void Changed() { _root.SaveSoon(); _lastEstimate = null; _lastSize = null; }

        private void Fill()
        {
            RectTransform settings = Kit.Rect(_content, "Settings");
            VerticalLayoutGroup v = settings.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = 10f; v.childForceExpandHeight = false;
            _settingsGroup = settings.gameObject.AddComponent<CanvasGroup>();
            Transform c = settings;

            // ---- Capture
            KitLayout.Header(c, "Capture");
            KitCard cap = KitCard.Create(c, 14, 8f);
            List<ICaptureSource> sources = _root.Sources;
            if (S.Source < 0 || S.Source >= sources.Count) S.Source = 0;
            if (sources.Count > 1)
            {
                string[] names = new string[sources.Count];
                for (int i = 0; i < names.Length; i++) names[i] = sources[i].Name;
                KitSegmented.Create(cap.Content, names, S.Source, i => { S.Source = i; Changed(); QueueRebuild(); });
            }
            ICaptureSource src = sources[S.Source];
            src.BuildSettingsUI(cap.Content, () => { Changed(); QueueRebuild(); });
            _size = KitLayout.Label(cap.Content, "", TextRole.Small);

            // ---- Length
            KitLayout.Header(c, "Length");
            KitCard len = KitCard.Create(c, 14, 8f);
            KitNumberField.Create(len.Content, "Frames per second", S.Fps, true, f => { S.Fps = Mathf.Clamp(Mathf.RoundToInt(f), 1, 240); Changed(); });
            KitSwitch.Create(len.Content, "Stop automatically", S.Limit, b => { S.Limit = b; Changed(); QueueRebuild(); });
            if (S.Limit)
            {
                KitSegmented.Create(len.Content, LimitNames, (int)S.LimitBy, i => { S.LimitBy = (LimitMode)i; FixLimitNumber(); Changed(); QueueRebuild(); });
                string what = S.LimitBy == LimitMode.Frames ? "Frames" : S.LimitBy == LimitMode.Seconds ? "Seconds" : "Loops to record";
                KitNumberField.Create(len.Content, what, S.LimitNumber, S.LimitBy == LimitMode.Frames, f => { S.LimitNumber = Mathf.Max(S.LimitBy == LimitMode.Frames ? 1f : 0.001f, f); Changed(); });
                if (S.LimitBy == LimitMode.Animation || S.LimitBy == LimitMode.Timeline)
                    KitNumberField.Create(len.Content, "Warm-up loops", S.Prewarm, true, f => { S.Prewarm = Mathf.Clamp(Mathf.RoundToInt(f), 0, 50); Changed(); });
            }
            _estimate = KitLayout.Label(len.Content, "", TextRole.Small);

            // ---- Output
            KitLayout.Header(c, "Output");
            KitCard o = KitCard.Create(c, 14, 8f);
            RectTransform fmtRow = KitLayout.Row(o.Content, 8f);
            RowLabel(fmtRow, "Format");
            Grow(KitDropdown.Create(fmtRow, ContainerNames, (int)S.Container, i => { S.Container = (Container)i; Changed(); QueueRebuild(); }));
            RectTransform encRow = KitLayout.Row(o.Content, 8f);
            RowLabel(encRow, "Encoder");
            _encoder = KitDropdown.Create(encRow, new[] { "Checking encoders…" }, 0, OnEncoderPicked);
            Grow(_encoder);
            _encoderHint = KitLayout.Label(o.Content, "", TextRole.Small);
            EncoderDef enc = EncoderCatalog.ById(S.EncoderId);
            bool rated = enc != null && enc.Rate != RateKind.None && enc.Rate != RateKind.ProRes && enc.Rate != RateKind.Lossless;
            if (S.Container != Container.PngSequence && S.Container != Container.GIF)
            {
                KitSlider q = KitSlider.Create(o.Content, "Quality (smaller file → better picture)", 0f, 1f, S.Quality, false, f => { S.Quality = f; Changed(); UpdateQualityValue(); });
                q.Format = "0%"; SetInteractable(q, rated);
                _qualityValue = KitLayout.Label(o.Content, "", TextRole.Small);
                KitSlider sp = KitSlider.Create(o.Content, "Speed (smaller file → faster encode)", 0f, 1f, S.Speed, false, f => { S.Speed = f; Changed(); UpdateQualityValue(); });
                sp.Format = "0%"; SetInteractable(sp, enc != null && enc.Speed != SpeedKind.None);
                UpdateQualityValue();
            }
            KitSwitch.Create(o.Content, "Resize", S.Resize, b => { S.Resize = b; Changed(); QueueRebuild(); });
            if (S.Resize)
            {
                RectTransform r = KitLayout.Row(o.Content, 8f);
                Grow(KitNumberField.Create(r, "Width", S.ResizeW, true, f => { S.ResizeW = Even(f); Changed(); }));
                Grow(KitNumberField.Create(r, "Height", S.ResizeH, true, f => { S.ResizeH = Even(f); Changed(); }));
            }
            KitLayout.Label(o.Content, "Rotation", TextRole.Small);
            KitSegmented.Create(o.Content, RotationNames, Mathf.Max(0, Array.IndexOf(RotationValues, S.Rotation)), i => { S.Rotation = RotationValues[i]; Changed(); });
            if (src.AlphaOn && S.Container != Container.GIF && S.Container != Container.PngSequence)
            {
                KitSwitch sbs = KitSwitch.Create(o.Content, "Side-by-side transparency", S.SideBySideAlpha, b => { S.SideBySideAlpha = b; Changed(); QueueRebuild(); });
                KitTooltip.Attach(sbs.gameObject, "Picture on the left, transparency mask on the right. For players that can't read transparent video, e.g. Ren'Py (side_mask).");
            }
            KitButton preset = KitButton.Create(o.Content, "Small WebM preset (VP9 · Opus)", ButtonStyle.Secondary, () =>
            {
                S.Container = Container.WebM; S.EncoderId = "vp9"; S.Quality = 0.6f; S.Speed = 0.5f; S.Audio = true;
                Changed(); QueueRebuild();
            });
            KitTooltip.Attach(preset.gameObject, "Small, widely supported video: plays in browsers, Discord and visual-novel engines such as Ren'Py.");

            // ---- Sound
            if (EncoderCatalog.AudioCodecFor(S.Container, S.MkvAudio) != null)
            {
                KitLayout.Header(c, "Sound");
                KitCard snd = KitCard.Create(c, 14, 8f);
                KitSwitch.Create(snd.Content, "Include Timeline audio", S.Audio, b => { S.Audio = b; Changed(); });
                _sound = KitLayout.Label(snd.Content, "", TextRole.Small);
                if (S.Container == Container.MKV)
                {
                    RectTransform ar = KitLayout.Row(snd.Content, 8f);
                    RowLabel(ar, "Audio codec");
                    Grow(KitDropdown.Create(ar, MkvAudioNames, Mathf.Max(0, Array.IndexOf(MkvAudioCodecs, S.MkvAudio)), i => { S.MkvAudio = MkvAudioCodecs[i]; Changed(); }));
                }
                RectTransform br = KitLayout.Row(snd.Content, 8f);
                RowLabel(br, "Bitrate");
                string[] bn = new string[Bitrates.Length];
                for (int i = 0; i < bn.Length; i++) bn[i] = Bitrates[i] + " kbps";
                Grow(KitDropdown.Create(br, bn, Mathf.Max(0, Array.IndexOf(Bitrates, S.AudioKbps)), i => { S.AudioKbps = Bitrates[i]; Changed(); }));
                KitSwitch.Create(snd.Content, "Mute game sound while recording", S.MuteGame, b => { S.MuteGame = b; Changed(); });
            }

            // ---- Files
            KitLayout.Header(c, "Files");
            KitCard files = KitCard.Create(c, 14, 8f);
            RectTransform folderRow = KitLayout.Row(files.Content, 8f);
            Grow(KitLayout.Label(folderRow, Shorten(OutputFolder), TextRole.Small));
            KitLayout.Flexible(folderRow);
            KitButton.Create(folderRow, "Open", ButtonStyle.Ghost, () => OpenFolder(OutputFolder, null));
            KitInput.Create(files.Content, "Output folder (empty = default)", S.OutputFolder, t => { S.OutputFolder = t.Trim(); Changed(); });
            RectTransform pr = KitLayout.Row(files.Content, 8f);
            Grow(KitInput.Create(pr, "Prefix", S.Prefix, t => { S.Prefix = FileNaming.Sanitize(t); Changed(); UpdateExample(); }));
            Grow(KitInput.Create(pr, "Suffix", S.Suffix, t => { S.Suffix = FileNaming.Sanitize(t); Changed(); UpdateExample(); }));
            _example = KitLayout.Label(files.Content, "", TextRole.Small);
            UpdateExample();
            if (S.Container != Container.PngSequence)
                KitSwitch.Create(files.Content, "Keep frames as PNG images", S.KeepFrames, b => { S.KeepFrames = b; Changed(); });

            // ---- Advanced
            KitSwitch.Create(c, "Show advanced options", _showAdvanced, b => { _showAdvanced = b; QueueRebuild(); });
            if (_showAdvanced)
            {
                KitCard adv = KitCard.Create(c, 14, 8f);
                _ffmpegInfo = KitLayout.Label(adv.Content, "", TextRole.Small);
                KitInput.Create(adv.Content, "ffmpeg.exe path (empty = automatic)", S.FfmpegOverride, t => { S.FfmpegOverride = t.Trim().Trim('"'); Changed(); _root.FfmpegChanged(); });
                RectTransform fr = KitLayout.Row(adv.Content, 8f);
                Grow(KitButton.Create(fr, "Re-check encoders", ButtonStyle.Secondary, () => _root.Reprobe()));
                KitButton.Create(fr, "Open ffmpeg folder", ButtonStyle.Ghost, () => { Directory.CreateDirectory(Paths.FfmpegDir); OpenFolder(Paths.FfmpegDir, null); });
                KitInput.Create(adv.Content, "Extra ffmpeg options (before the output file)", S.ExtraArgs, t => { S.ExtraArgs = t; Changed(); });
                KitSwitch.Create(adv.Content, "Dynamic bones update every frame", S.DynamicBonesEveryFrame, b => { S.DynamicBonesEveryFrame = b; Changed(); });
                KitSwitch.Create(adv.Content, "Close Studio when done", S.CloseStudio, b => { S.CloseStudio = b; });
            }

            // ---- Record (stays usable while recording)
            KitCard rec = KitCard.Create(_content, 14, 8f);
            _nextClick = KitSwitch.Create(rec.Content, "Start recording on next click in the scene", _root.StartOnNextClick, b => { _root.StartOnNextClick = b; });
            _record = KitButton.Create(rec.Content, "Record", ButtonStyle.Primary, () => _root.RecordOrStop());
            RectTransform bar = Kit.Rect(rec.Content, "Progress");
            Kit.Layout(bar.gameObject, -1f, 8f);
            Kit.Image(bar, "Track", Sprites.Rounded(4), Theme.Track).rectTransform.anchorMin = Vector2.zero;
            Kit.Fill((RectTransform)bar.GetChild(0));
            Image fill = Kit.Image(bar, "Fill", Sprites.Rounded(4), Theme.Accent);
            _barFill = fill.rectTransform;
            _barFill.anchorMin = Vector2.zero; _barFill.anchorMax = new Vector2(0f, 1f); _barFill.offsetMin = _barFill.offsetMax = Vector2.zero;
            _status = KitLayout.Label(rec.Content, "", TextRole.Body);
            _warning = KitLayout.Label(rec.Content, "", TextRole.Small);
            _openOutput = KitButton.Create(rec.Content, "Show the file", ButtonStyle.Ghost, () => { if (_root.Recorder.LastOutput != null) OpenFolder(Path.GetDirectoryName(_root.Recorder.LastOutput), _root.Recorder.LastOutput); });
            _openOutput.gameObject.SetActive(false);
        }

        private void FixLimitNumber()
        {
            if (S.LimitBy == LimitMode.Frames && S.LimitNumber < 1f) S.LimitNumber = 60f;
            if ((S.LimitBy == LimitMode.Animation || S.LimitBy == LimitMode.Timeline) && S.LimitNumber > 20f) S.LimitNumber = 1f;
        }

        /// <summary>Fields inside a kit Row take the remaining width (rows do not force-expand children).</summary>
        private static void Grow(Component c)
        {
            LayoutElement le = c.GetComponent<LayoutElement>() ?? c.gameObject.AddComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.minWidth = 60f;
        }

        private static void RowLabel(Transform row, string text)
        {
            KitText t = KitLayout.Label(row, text);
            Kit.Layout(t.gameObject, 96f, -1f);
        }

        private static int Even(float f) { return Mathf.Max(2, Mathf.RoundToInt(f) & ~1); }

        private string OutputFolder { get { return string.IsNullOrEmpty(S.OutputFolder) ? Paths.DefaultOutput : S.OutputFolder; } }

        private static string Shorten(string p) { return p.Length <= 52 ? p : "…" + p.Substring(p.Length - 51); }

        private void UpdateExample()
        {
            if (_example == null) return;
            string ext = FfmpegArgs.Extension(S.Container);
            _example.Value = S.Container == Container.PngSequence
                ? "→ " + FileNaming.Sanitize(S.Prefix) + "video_<date>" + FileNaming.Sanitize(S.Suffix) + "\\" + S.Prefix + "00000" + S.Suffix + ".png"
                : "→ " + FileNaming.VideoName(S.Prefix, "", DateTime.Now, S.Suffix, ext);
        }

        private void UpdateQualityValue()
        {
            if (_qualityValue == null) return;
            EncoderDef e = EncoderCatalog.ById(S.EncoderId);
            if (e == null) { _qualityValue.Value = ""; return; }
            string q;
            switch (e.Rate)
            {
                case RateKind.Crf: q = "CRF " + EncoderCatalog.MapQuality(e, S.Quality); break;
                case RateKind.NvencCq: q = "CQ " + EncoderCatalog.MapQuality(e, S.Quality); break;
                case RateKind.QsvGlobalQuality: q = "quality " + EncoderCatalog.MapQuality(e, S.Quality); break;
                case RateKind.AmfQp: q = "QP " + EncoderCatalog.MapQuality(e, S.Quality); break;
                case RateKind.ProRes: q = "ProRes has a fixed quality"; break;
                case RateKind.Lossless: q = "Lossless"; break;
                default: q = ""; break;
            }
            string sp = EncoderCatalog.MapSpeedArgs(e, S.Speed);
            _qualityValue.Value = q + (sp.Length != 0 ? " · " + sp : "");
        }

        private void OnEncoderPicked(int i)
        {
            if (i < 0 || i >= _encoderList.Count) return;
            bool structural = EncoderCatalog.ById(S.EncoderId) != _encoderList[i];
            S.EncoderId = _encoderList[i].Id;
            Changed();
            if (structural) QueueRebuild();
        }

        private void RefreshEncoders()
        {
            EncoderProbe p = EncoderProbe.Instance;
            if (_root.FfmpegPath == null)
            {
                _encoder.SetOptions(new[] { "ffmpeg not found" }, 0);
                _encoderList.Clear();
                return;
            }
            if (!p.Done) { _encoder.SetOptions(new[] { "Checking encoders…" }, 0); _encoderList.Clear(); return; }
            _encoderList = EncoderCatalog.For(S.Container, p.Available, false);
            if (_encoderList.Count == 0) { _encoder.SetOptions(new[] { "No encoder available for this format" }, 0); return; }
            int sel = 0;
            string[] names = new string[_encoderList.Count];
            for (int i = 0; i < names.Length; i++)
            {
                names[i] = _encoderList[i].Label;
                if (_encoderList[i].Id == S.EncoderId) sel = i;
            }
            _encoder.SetOptions(names, sel);
            if (S.EncoderId != _encoderList[sel].Id)
            {
                S.EncoderId = _encoderList[sel].Id;
                Changed();
                QueueRebuild();
            }
            EncoderDef e = _encoderList[sel];
            ICaptureSource src = _root.CurrentSource;
            string hint = "";
            if (src != null && src.AlphaOn && !e.SupportsAlpha && !S.SideBySideAlpha && S.Container != Container.GIF)
                hint = "This encoder can't keep transparency (VP9, ProRes 4444, FFV1, PNG and GIF can, or use side-by-side alpha).";
            if (e.Hardware) hint += (hint.Length != 0 ? " " : "") + "Hardware encoder (GPU).";
            _encoderHint.Value = hint;
        }

        /// <summary>Per frame while the window is visible; everything compares before it writes.</summary>
        public void Tick()
        {
            if (_rebuildQueued) Rebuild();
            Recorder r = _root.Recorder;
            if (_probeRevision != EncoderProbe.Instance.Revision || (_probeRevision == -1))
            {
                _probeRevision = EncoderProbe.Instance.Revision;
                RefreshEncoders();
                if (_ffmpegInfo != null)
                    _ffmpegInfo.Value = _root.FfmpegPath == null
                        ? "ffmpeg not found. Put ffmpeg.exe in " + Paths.FfmpegDir + " (or set a path here)."
                        : "ffmpeg: " + _root.FfmpegPath + (EncoderProbe.Instance.FfmpegVersion.Length != 0 ? "  (" + EncoderProbe.Instance.FfmpegVersion + ")" : "");
            }
            if (r.Progress != _lastProgress)
            {
                _lastProgress = r.Progress;
                _barFill.anchorMax = new Vector2(Mathf.Clamp01(r.Progress), 1f);
            }
            if (_status.Value != r.Status) _status.Value = r.Status;
            if (_warning.Value != r.Warning) _warning.Value = r.Warning;
            if (r.State != _lastState)
            {
                _lastState = r.State;
                _settingsGroup.interactable = !r.IsBusy;
                _settingsGroup.alpha = r.IsBusy ? 0.55f : 1f;
                _record.Label = r.IsCapturing ? "Stop" : r.IsBusy ? "Encoding…" : "Record";
                _record.Interactable = !(r.IsBusy && !r.IsCapturing) && _root.FfmpegPath != null;
                _openOutput.gameObject.SetActive(r.State == RecState.Done && r.LastOutput != null);
                _status.Text.color = r.State == RecState.Failed ? Theme.Error : r.State == RecState.Done ? Theme.Success : Theme.Text;
            }
            if (_nextClick.Value != _root.StartOnNextClick) _nextClick.SetValue(_root.StartOnNextClick, false, false);

            if (Time.unscaledTime < _nextSlow) return;
            _nextSlow = Time.unscaledTime + 0.5f;
            ICaptureSource src = _root.CurrentSource;
            if (src != null)
            {
                Vector2 sz = src.OutputSize;
                string s = "Captured size: " + (int)sz.x + " × " + (int)sz.y + (src.AlphaOn ? " · transparent" : "");
                if (s != _lastSize) { _lastSize = s; _size.Value = s; }
            }
            string est = Estimate();
            if (est != _lastEstimate) { _lastEstimate = est; _estimate.Value = est; }
            if (_sound != null)
            {
                string snd = SoundLine();
                if (snd != _lastSound) { _lastSound = snd; _sound.Value = snd; }
            }
        }

        private string Estimate()
        {
            if (!S.Limit) return "Records until you press Stop.";
            Animator anim = S.LimitBy == LimitMode.Animation ? StudioHelper.SelectedAnimator() : null;
            if (S.LimitBy == LimitMode.Animation && anim == null) return "Select an animated character or item.";
            if (S.LimitBy == LimitMode.Timeline && !TimelineBridge.Available) return "Timeline isn't loaded.";
            int n = Recorder.FrameLimit(S, anim);
            return "≈ " + (n / (float)S.Fps).ToString("0.00") + " s, " + n + " frames"
                + (S.LimitBy == LimitMode.Timeline && TimelineBridge.PreviewActive ? " (preview range)" : "");
        }

        private string SoundLine()
        {
            if (!TimelineBridge.Available) return "Timeline isn't loaded: the video will be silent.";
            int t, c;
            TimelineBridge.Count(out t, out c);
            if (c == 0) return "This scene's Timeline has no audio clips: the video will be silent.";
            return "Timeline audio: " + t + (t == 1 ? " track, " : " tracks, ") + c + (c == 1 ? " clip" : " clips") + ". Mixed over the recorded range.";
        }

        private static void SetInteractable(Component control, bool on)
        {
            CanvasGroup g = control.GetComponent<CanvasGroup>();
            if (g == null) g = control.gameObject.AddComponent<CanvasGroup>();
            g.alpha = on ? 1f : 0.45f;
            g.interactable = on;
            g.blocksRaycasts = on;
        }

        internal static void OpenFolder(string folder, string selectFile)
        {
            try
            {
                Directory.CreateDirectory(folder);
                string args = selectFile != null && File.Exists(selectFile) ? "/select,\"" + selectFile + "\"" : "\"" + folder + "\"";
                System.Diagnostics.Process.Start("explorer.exe", args);
            }
            catch (Exception e) { Log.Error("ui", "open folder: " + e.Message); }
        }
    }
}
