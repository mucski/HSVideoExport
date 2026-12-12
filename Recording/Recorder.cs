using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using HSVideoExport.Audio;
using HSVideoExport.Capture;
using HSVideoExport.Core;
using HSVideoExport.Ffmpeg;
using HSVideoExport.Timeline;
using UnityEngine;

namespace HSVideoExport.Recording
{
    internal enum RecState { Idle, Prewarm, Capturing, Encoding, Done, Failed }

    /// <summary>
    /// Offline recording: Time.captureFramerate makes every rendered frame exactly 1/fps of game time, however long it
    /// takes in real time. Frames go straight into ffmpeg (or, with Keep frames / PNG output, into a PNG sequence first);
    /// the per-frame Timeline time is recorded so the audio can be mixed over exactly what was captured.
    /// </summary>
    internal sealed class Recorder : MonoBehaviour
    {
        public RecState State;
        public float Progress;
        public string Status = "";
        public string Warning = "";
        public string LastOutput;
        public bool IsBusy { get { return State == RecState.Prewarm || State == RecState.Capturing || State == RecState.Encoding; } }
        public bool IsCapturing { get { return State == RecState.Prewarm || State == RecState.Capturing; } }

        private bool _stop;
        private const float StallSeconds = 60f;

        public void StartRecording(RecordSettings s, ICaptureSource src, string ffmpeg, KeyValueConfig cfg)
        {
            if (IsBusy) return;
            _stop = false;
            StartCoroutine(Guarded(Run(s, src, ffmpeg)));
        }

        // Game state changed for the take; restored by RestoreGame on every exit path (including exceptions).
        private bool _gameModified, _muted, _sourceStarted;
        private int _cachedCaptureFramerate;
        private float _cachedVolume;
        private ICaptureSource _src;
        private readonly List<KeyValuePair<DynamicBone, float>> _db1 = new List<KeyValuePair<DynamicBone, float>>();
        private readonly List<KeyValuePair<DynamicBone_Ver02, float>> _db2 = new List<KeyValuePair<DynamicBone_Ver02, float>>();
        private FfmpegProcess _proc;

        /// <summary>Runs the recording and turns any unexpected exception into a Failed state with the game restored.</summary>
        private IEnumerator Guarded(IEnumerator inner)
        {
            while (true)
            {
                object cur;
                try
                {
                    if (!inner.MoveNext()) break;
                    cur = inner.Current;
                }
                catch (Exception e)
                {
                    Log.Error("rec", e.ToString());
                    RestoreGame();
                    if (_proc != null) { try { if (!_proc.HasExited) _proc.Kill(); } catch (Exception) { } }
                    Fail("Recording stopped by an error: " + e.Message);
                    yield break;
                }
                yield return cur;
            }
            RestoreGame();
            if (IsBusy) Fail("Recording ended unexpectedly.");
        }

        private void RestoreGame()
        {
            if (_sourceStarted)
            {
                _sourceStarted = false;
                try { _src.EndRecording(); } catch (Exception e) { Log.Error("rec", "EndRecording: " + e); }
            }
            if (!_gameModified) return;
            _gameModified = false;
            Time.captureFramerate = _cachedCaptureFramerate;
            foreach (var p in _db1) if (p.Key != null) p.Key.m_UpdateRate = p.Value;
            foreach (var p in _db2) if (p.Key != null) p.Key.UpdateRate = p.Value;
            _db1.Clear(); _db2.Clear();
            if (_muted) { AudioListener.volume = _cachedVolume; _muted = false; }
        }

        public void Stop() { _stop = true; }

        private void Fail(string msg)
        {
            State = RecState.Failed;
            Status = msg;
            Log.Error("rec", msg);
        }

        private void SetStatus(string s) { if (Status != s) Status = s; }

        /// <summary>Frames to record for the current settings (-1 = until Stop).</summary>
        public static int FrameLimit(RecordSettings s, Animator anim)
        {
            if (!s.Limit) return -1;
            switch (s.LimitBy)
            {
                case LimitMode.Frames: return Math.Max(1, (int)Math.Round(s.LimitNumber));
                case LimitMode.Seconds: return Math.Max(1, (int)Math.Round(s.LimitNumber * s.Fps));
                case LimitMode.Animation:
                    if (anim == null) return -1;
                    return Math.Max(1, Mathf.RoundToInt(anim.GetCurrentAnimatorStateInfo(0).length * s.LimitNumber * s.Fps));
                default:
                    if (!TimelineBridge.Available) return -1;
                    return FfmpegArgs.TimelineFrames(TimelineBridge.LoopLength, s.LimitNumber, s.Fps, Time.timeScale);
            }
        }

        private IEnumerator Run(RecordSettings s, ICaptureSource src, string ffmpeg)
        {
            State = RecState.Prewarm;
            Progress = 0f;
            Warning = "";
            LastOutput = null;
            EncoderDef enc = EncoderCatalog.ById(s.EncoderId);
            if (enc == null || !enc.In(s.Container)) { Fail("Pick an encoder for this format."); yield break; }

            DateTime now = DateTime.Now;
            string outDir = string.IsNullOrEmpty(s.OutputFolder) ? Paths.DefaultOutput : s.OutputFolder;
            string stamp = now.ToString("yyyy-MM-dd_HH-mm-ss");
            string takeTemp = Path.Combine(Paths.Frames, stamp);
            string ext = FfmpegArgs.Extension(s.Container);
            string baseName = FileNaming.VideoName(s.Prefix, "", now, s.Suffix, ext);
            string stem = Path.GetFileNameWithoutExtension(baseName);
            try
            {
                Directory.CreateDirectory(outDir);
                Directory.CreateDirectory(takeTemp);
            }
            catch (Exception e) { Fail("Can't create the output folder: " + e.Message); yield break; }

            bool pngOut = s.Container == Container.PngSequence;
            bool disk = s.KeepFrames || pngOut;
            string seqDir = pngOut ? Path.Combine(outDir, stem) : Path.Combine(takeTemp, "frames");
            string seqPattern = Path.Combine(seqDir, FfmpegArgs.EscapePattern(FileNaming.Sanitize(s.Prefix)) + "%05d" + FfmpegArgs.EscapePattern(FileNaming.Sanitize(s.Suffix)) + ".png");
            string finalPath = Path.Combine(outDir, baseName);
            string audioCodec = EncoderCatalog.AudioCodecFor(s.Container, s.MkvAudio);
            int tracksN, clipsN;
            TimelineBridge.Count(out tracksN, out clipsN);
            bool wantAudio = s.Audio && audioCodec != null && TimelineBridge.Available && clipsN > 0;
            List<MixTrack> tracks = null;
            Dictionary<string, byte[]> embedded = null;
            if (wantAudio) tracks = TimelineBridge.SnapshotTracks(out embedded);
            float duration = TimelineBridge.Available ? TimelineBridge.Duration : 0f;
            float loopLength = TimelineBridge.Available ? TimelineBridge.LoopLength : 0f;
            string videoPath = disk ? null : (wantAudio ? Path.Combine(outDir, stem + ".video." + ext) : finalPath);
            if (disk) try { Directory.CreateDirectory(seqDir); } catch (Exception e) { Fail("Can't create the frames folder: " + e.Message); yield break; }

            Animator anim = StudioHelper.SelectedAnimator();
            if (s.Limit && s.LimitBy == LimitMode.Animation && anim == null) { Fail("Select an animated character or item first (Limit by Animation)."); yield break; }
            if (s.Limit && s.LimitBy == LimitMode.Timeline && !TimelineBridge.Available) { Fail("Timeline isn't loaded (Limit by Timeline)."); yield break; }

            // ---- game state for offline capture
            _gameModified = true;
            _cachedCaptureFramerate = Time.captureFramerate;
            Time.captureFramerate = s.Fps;
            _db1.Clear(); _db2.Clear();
            if (s.DynamicBonesEveryFrame)
            {
                foreach (DynamicBone b in Resources.FindObjectsOfTypeAll<DynamicBone>()) { _db1.Add(new KeyValuePair<DynamicBone, float>(b, b.m_UpdateRate)); b.m_UpdateRate = -1f; }
                foreach (DynamicBone_Ver02 b in Resources.FindObjectsOfTypeAll<DynamicBone_Ver02>()) { _db2.Add(new KeyValuePair<DynamicBone_Ver02, float>(b, b.UpdateRate)); b.UpdateRate = -1f; }
            }
            _cachedVolume = AudioListener.volume;
            if (s.MuteGame) { AudioListener.volume = 0f; _muted = true; }

            FfmpegProcess proc = null;
            _proc = null;
            FrameWriter writer = null;
            List<float> times = new List<float>(1024), scales = new List<float>(1024);
            int frames = 0, limit = -1;
            string error = null;
            float nextUi = 0f;
            DateTime start = DateTime.Now;
            _src = src;
            try
            {
                src.BeginRecording();
                _sourceStarted = true;
            }
            catch (Exception e) { error = "Capture couldn't start: " + e.Message; }

            // ---- prewarm
            if (error == null && s.Limit && s.Prewarm > 0 && (s.LimitBy == LimitMode.Animation || s.LimitBy == LimitMode.Timeline))
            {
                if (s.LimitBy == LimitMode.Timeline && !TimelineBridge.IsPlaying) TimelineBridge.Play();
                int loops = 0;
                float last = s.LimitBy == LimitMode.Timeline ? TimelineBridge.PlaybackTime : anim.GetCurrentAnimatorStateInfo(0).normalizedTime % 1f;
                while (loops < s.Prewarm && !_stop)
                {
                    yield return new WaitForEndOfFrame();
                    float now01;
                    if (s.LimitBy == LimitMode.Timeline)
                    {
                        float t = TimelineBridge.PlaybackTime;
                        if (t < last) loops++;
                        last = t;
                        now01 = loopLength > 0f ? t / Math.Max(loopLength, duration) : 0f;
                    }
                    else
                    {
                        float t = anim.GetCurrentAnimatorStateInfo(0).normalizedTime % 1f;
                        if (last > 0.5f && t < last) loops++;
                        last = t;
                        now01 = t;
                    }
                    Progress = now01;
                    if (Time.unscaledTime >= nextUi) { nextUi = Time.unscaledTime + 0.25f; SetStatus("Warming up " + Math.Min(loops + 1, s.Prewarm) + "/" + s.Prewarm); }
                }
            }
            else if (error == null && s.Limit && s.LimitBy == LimitMode.Timeline && !TimelineBridge.IsPlaying)
                TimelineBridge.Play();

            // ---- capture
            State = RecState.Capturing;
            limit = FrameLimit(s, anim);
            start = DateTime.Now;
            int gcEvery = 30;
            while (error == null && !_stop && (limit < 0 || frames < limit))
            {
                yield return new WaitForEndOfFrame();
                CapturedFrame f = new CapturedFrame();
                bool ok;
                try { ok = src.Capture(ref f); }
                catch (Exception e) { error = "Capture failed: " + e.Message; break; }
                if (!ok) { error = "Capture returned no image (is the camera active?)"; break; }
                times.Add(TimelineBridge.Available ? TimelineBridge.PlaybackTime : frames / (float)s.Fps);
                scales.Add(Time.timeScale);

                int len = f.Raw != null ? f.RawLength : f.Encoded.Length;
                if (proc == null)
                {
                    InputSpec input = f.Raw != null
                        ? new InputSpec { Raw = true, RawPixFmt = f.RawPixFmt, Width = f.Width, Height = f.Height, BottomUp = f.BottomUp, Fps = s.Fps }
                        : new InputSpec { ImageCodec = f.EncodedCodec, Fps = s.Fps };
                    OutputSpec o = disk
                        ? new OutputSpec { Container = Container.PngSequence, Encoder = EncoderCatalog.ById("png"), Alpha = src.AlphaOn, OutputPath = seqPattern }
                        : MakeOutput(s, enc, src.AlphaOn, videoPath);
                    if (disk && pngOut) { o.Resize = s.Resize; o.ResizeW = s.ResizeW; o.ResizeH = s.ResizeH; o.Rotation = s.Rotation; }
                    try
                    {
                        proc = _proc = FfmpegProcess.Start(ffmpeg, FfmpegArgs.Video(input, o, null, null, 0), true, false);
                        writer = new FrameWriter(proc.Stdin, 3, StallSeconds);
                    }
                    catch (Exception e) { error = "ffmpeg couldn't start: " + e.Message; break; }
                    gcEvery = Math.Max(1, (64 << 20) / Math.Max(1, len));
                }
                byte[] buf = writer.Rent(len);
                Buffer.BlockCopy(f.Raw ?? f.Encoded, 0, buf, 0, len);
                writer.Enqueue(buf, len);
                frames++;
                if (writer.Failed || proc.HasExited) { error = "ffmpeg stopped: " + LastLine(proc.LastErrorLines, writer.Error); break; }
                if (frames % gcEvery == 0) GC.Collect();

                if (Time.unscaledTime >= nextUi)
                {
                    nextUi = Time.unscaledTime + 0.25f;
                    TimeSpan el = DateTime.Now - start;
                    if (limit > 0)
                    {
                        Progress = frames / (float)limit;
                        TimeSpan eta = TimeSpan.FromSeconds((limit - frames) * el.TotalSeconds / frames);
                        SetStatus("Capturing " + frames + "/" + limit + " · ETA " + Clock(eta));
                    }
                    else
                    {
                        Progress = (frames % s.Fps) / (float)s.Fps;
                        SetStatus("Capturing " + frames + " frames (" + Clock(el) + ") · press Stop to finish");
                    }
                }
            }

            // ---- restore game state (also done by Guarded on an exception)
            RestoreGame();
            Log.Info("rec", "captured " + frames + " frames in " + Clock(DateTime.Now - start));

            // ---- finish the first ffmpeg run
            State = RecState.Encoding;
            if (writer != null)
            {
                SetStatus("Finishing the encode…");
                FrameWriter w = writer;
                bool finished = false;
                new Thread(() => { w.Finish(); finished = true; }) { IsBackground = true }.Start();
                long lastFrame = -1;
                float lastMove = Time.realtimeSinceStartup;
                while (!finished || !proc.HasExited)
                {
                    long pf = proc.ProgressFrame;
                    if (pf != lastFrame) { lastFrame = pf; lastMove = Time.realtimeSinceStartup; }
                    else if (Time.realtimeSinceStartup - lastMove > StallSeconds)
                    {
                        if (error == null) error = "ffmpeg stopped responding (no progress for " + (int)StallSeconds + " s)";
                        try { proc.Kill(); } catch (Exception) { }
                        while (!finished) yield return null;
                        break;
                    }
                    if (frames > 0) Progress = Mathf.Clamp01(pf / (float)frames);
                    yield return null;
                }
                if (error == null && proc.ExitCode != 0) error = "ffmpeg failed: " + LastLine(proc.LastErrorLines, "exit code " + proc.ExitCode);
                proc.Dispose();
            }
            if (error == null && frames == 0) error = "No frames were captured.";
            if (error != null) { Fail(error); Cleanup(takeTemp, s.KeepFrames ? Path.Combine(takeTemp, "frames") : null); yield break; }

            // ---- audio
            string wav = null;
            if (wantAudio)
            {
                SetStatus("Mixing Timeline audio…");
                AudioRenderResult ar = new AudioRenderResult();
                string wavPath = Path.Combine(takeTemp, "audio.wav");
                yield return StartCoroutine(AudioRenderer.Render(ffmpeg, times.ToArray(), scales.ToArray(), s.Fps, duration, loopLength,
                    tracks, embedded, TimelineBridge.AudioFolder, takeTemp, wavPath, ar));
                Warning = ar.Warning;
                if (!ar.Ok) Warning = "Audio skipped: " + ar.Error;
                else if (ar.HasAudio) wav = wavPath;
            }

            // ---- second pass
            if (disk && !pngOut)
            {
                SetStatus("Encoding the video…");
                InputSpec seq = new InputSpec { SequencePattern = seqPattern, Fps = s.Fps };
                FfmpegProcess p2 = null;
                try { p2 = FfmpegProcess.Start(ffmpeg, FfmpegArgs.Video(seq, MakeOutput(s, enc, src.AlphaOn, finalPath), wav, audioCodec, s.AudioKbps), false, false); }
                catch (Exception e) { error = "ffmpeg couldn't start: " + e.Message; }
                if (p2 != null)
                {
                    long last2 = -1;
                    float move2 = Time.realtimeSinceStartup;
                    while (!p2.HasExited)
                    {
                        long pf = p2.ProgressFrame;
                        if (pf != last2) { last2 = pf; move2 = Time.realtimeSinceStartup; }
                        else if (Time.realtimeSinceStartup - move2 > StallSeconds) { try { p2.Kill(); } catch (Exception) { } break; }
                        Progress = Mathf.Clamp01(pf / (float)frames);
                        yield return null;
                    }
                    p2.WaitForExit();
                    if (p2.ExitCode != 0) error = "ffmpeg failed: " + LastLine(p2.LastErrorLines, "exit code " + p2.ExitCode);
                    p2.Dispose();
                }
            }
            else if (!disk && wantAudio)
            {
                if (wav != null)
                {
                    SetStatus("Adding sound…");
                    string args = FfmpegArgs.Mux(videoPath, wav, audioCodec, s.AudioKbps, finalPath);
                    int code = -1;
                    string errs = "";
                    bool done = false;
                    new Thread(() => { code = FfmpegProcess.Run(ffmpeg, args, out errs); done = true; }) { IsBackground = true }.Start();
                    while (!done) yield return null;
                    if (code != 0) error = "Adding sound failed: " + LastLine(errs, "exit code " + code) + " (the silent video was kept)";
                    else TryDelete(videoPath);
                }
                else
                {
                    try { File.Move(videoPath, finalPath); } catch (Exception e) { error = "Couldn't rename the video: " + e.Message; }
                }
            }

            Cleanup(takeTemp, s.KeepFrames ? Path.Combine(takeTemp, "frames") : null);
            if (error != null) { Fail(error); yield break; }
            LastOutput = pngOut ? seqDir : finalPath;
            Progress = 1f;
            State = RecState.Done;
            Status = "Done: " + Path.GetFileName(LastOutput) + (wav != null ? " (with sound)" : "");
            Log.Info("rec", Status);
            if (s.CloseStudio) Singleton<Manager.Scene>.Instance.GameEnd(false);
        }

        private static OutputSpec MakeOutput(RecordSettings s, EncoderDef enc, bool alpha, string path)
        {
            return new OutputSpec
            {
                Container = s.Container, Encoder = enc, Quality01 = s.Quality, Speed01 = s.Speed,
                Alpha = alpha, SideBySideAlpha = alpha && s.SideBySideAlpha, Resize = s.Resize, ResizeW = s.ResizeW, ResizeH = s.ResizeH,
                Rotation = s.Rotation, ExtraArgs = s.ExtraArgs, OutputPath = path
            };
        }

        /// <summary>Deletes the take's temp folder, except keepDir (kept frames) when given.</summary>
        private static void Cleanup(string takeTemp, string keepDir)
        {
            try
            {
                if (!Directory.Exists(takeTemp)) return;
                if (keepDir == null) { Directory.Delete(takeTemp, true); return; }
                foreach (string f in Directory.GetFiles(takeTemp)) TryDelete(f);
            }
            catch (Exception e) { Log.Error("rec", "cleanup: " + e.Message); }
        }

        private static void TryDelete(string f) { try { if (File.Exists(f)) File.Delete(f); } catch (Exception) { } }

        private static string LastLine(string lines, string fallback)
        {
            if (string.IsNullOrEmpty(lines)) return fallback;
            string[] all = lines.Split('\n');
            for (int i = all.Length - 1; i >= 0; i--)
                if (all[i].Trim().Length != 0) return all[i].Trim();
            return fallback;
        }

        public static string Clock(TimeSpan t) { return (int)t.TotalHours + ":" + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00"); }
    }

    internal static class StudioHelper
    {
        /// <summary>Animator of the object selected in Studio's tree, or null.</summary>
        public static Animator SelectedAnimator()
        {
            try
            {
                Studio.Studio st = Singleton<Studio.Studio>.Instance;
                if (st == null || st.treeNodeCtrl == null) return null;
                Studio.TreeNodeObject node = st.treeNodeCtrl.selectNode;
                Studio.ObjectCtrlInfo info;
                if (node == null || !st.dicInfo.TryGetValue(node, out info) || info.guideObject == null) return null;
                return info.guideObject.transformTarget.GetComponentInChildren<Animator>();
            }
            catch (Exception) { return null; }
        }
    }
}
