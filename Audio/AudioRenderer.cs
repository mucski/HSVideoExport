using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using HSVideoExport.Core;
using HSVideoExport.Ffmpeg;

namespace HSVideoExport.Audio
{
    internal sealed class AudioRenderResult
    {
        public bool Done, Ok, HasAudio;
        public string Warning = "", Error = "";
    }

    /// <summary>Decodes every clip's sound with ffmpeg, mixes over the recorded frame times and writes a float WAV (off the main thread).</summary>
    internal static class AudioRenderer
    {
        public static IEnumerator Render(string ffmpeg, float[] frameTimes, float[] timeScales, int fps, float duration, float loopLength,
            List<MixTrack> tracks, Dictionary<string, byte[]> embedded, string audioFolder, string tempDir, string wavOut, AudioRenderResult result)
        {
            Thread t = new Thread(() => Work(ffmpeg, frameTimes, timeScales, fps, duration, loopLength, tracks, embedded, audioFolder, tempDir, wavOut, result))
            { IsBackground = true, Name = "HSVideoExport audio" };
            t.Start();
            while (!result.Done) yield return null;
        }

        private static void Work(string ffmpeg, float[] frameTimes, float[] timeScales, int fps, float duration, float loopLength,
            List<MixTrack> tracks, Dictionary<string, byte[]> embedded, string audioFolder, string tempDir, string wavOut, AudioRenderResult result)
        {
            try
            {
                Dictionary<string, PcmSource> byPath = new Dictionary<string, PcmSource>(StringComparer.OrdinalIgnoreCase);
                Dictionary<MixClip, PcmSource> byClip = new Dictionary<MixClip, PcmSource>();
                List<string> missing = new List<string>();
                foreach (MixTrack tr in tracks)
                {
                    if (tr.Mute) continue;
                    foreach (MixClip c in tr.Clips)
                    {
                        string path = null;
                        string file = Path.Combine(audioFolder, (c.File ?? "").Replace('/', Path.DirectorySeparatorChar));
                        byte[] bytes;
                        if (!string.IsNullOrEmpty(c.File) && File.Exists(file)) path = file;
                        else if (!string.IsNullOrEmpty(c.EmbedHash) && embedded.TryGetValue(c.EmbedHash, out bytes))
                        {
                            Directory.CreateDirectory(tempDir);
                            path = Path.Combine(tempDir, "embed_" + c.EmbedHash + Path.GetExtension(c.File ?? ""));
                            if (!File.Exists(path)) File.WriteAllBytes(path, bytes);
                        }
                        if (path == null) { if (!missing.Contains(c.File)) missing.Add(c.File); continue; }
                        PcmSource src;
                        if (!byPath.TryGetValue(path, out src))
                        {
                            src = Decode(ffmpeg, path);
                            byPath[path] = src;
                            if (src == null && !missing.Contains(c.File)) missing.Add(c.File + " (could not decode)");
                        }
                        if (src != null) byClip[c] = src;
                    }
                }
                if (missing.Count != 0) result.Warning = "Silent (missing): " + string.Join(", ", missing.ToArray());
                result.HasAudio = byClip.Count != 0;
                if (result.HasAudio)
                {
                    float[] mix = AudioMix.Render(frameTimes, fps, duration, loopLength, timeScales, tracks, c => { PcmSource s; return byClip.TryGetValue(c, out s) ? s : null; });
                    WavWriter.WriteFloatStereo(wavOut, mix, AudioMix.Rate);
                }
                result.Ok = true;
            }
            catch (Exception e)
            {
                result.Error = e.Message;
                Log.Error("audio", e.ToString());
            }
            finally { result.Done = true; }
        }

        private static PcmSource Decode(string ffmpeg, string path)
        {
            using (FfmpegProcess p = FfmpegProcess.Start(ffmpeg, FfmpegArgs.Decode(path), false, true))
            {
                p.WaitForExit();
                if (p.ExitCode != 0) { Log.Error("audio", "decode failed: " + path + "\n" + p.LastErrorLines); return null; }
                byte[] raw = p.StdoutBytes();
                float[] f = new float[raw.Length / 4];
                Buffer.BlockCopy(raw, 0, f, 0, f.Length * 4);
                return new PcmSource { Interleaved = f };
            }
        }
    }
}
