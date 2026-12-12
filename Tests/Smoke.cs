using System;
using System.Diagnostics;
using System.IO;
using HSVideoExport.Core;

// Not part of the normal run: `HSVideoExport.Tests.exe smoke <ffmpeg.exe> <outDir>` encodes 2 s of generated frames
// with every encoder the given ffmpeg lists, muxes a generated tone, and reports ffmpeg's exit code per encoder.
internal static partial class Program
{
    private static int RunFfmpeg(string exe, string args, byte[][] frames, out string err)
    {
        var p = new Process { StartInfo = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = frames != null, RedirectStandardError = true, RedirectStandardOutput = true } };
        p.Start();
        string e = "";
        var t = new System.Threading.Thread(() => { e = p.StandardError.ReadToEnd(); }); t.Start();
        var t2 = new System.Threading.Thread(() => { p.StandardOutput.ReadToEnd(); }); t2.Start();
        if (frames != null)
        {
            try { foreach (var f in frames) p.StandardInput.BaseStream.Write(f, 0, f.Length); } catch (IOException) { }
            try { p.StandardInput.Close(); } catch (IOException) { }
        }
        p.WaitForExit(); t.Join(); t2.Join();
        err = e.Trim();
        return p.ExitCode;
    }

    internal static int Smoke(string ffmpeg, string outDir)
    {
        Directory.CreateDirectory(outDir);
        int w = 320, h = 240, fps = 30, n = 60;
        var frames = new byte[n][];
        for (int i = 0; i < n; i++)
        {
            var b = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int o = (y * w + x) * 4;
                    b[o] = (byte)(x + i * 4); b[o + 1] = (byte)y; b[o + 2] = (byte)(i * 4); b[o + 3] = (byte)(x < w / 2 ? 255 : 80);
                }
            frames[i] = b;
        }
        var tone = new float[AudioMix.SampleOf(n, fps) * 2];
        for (int i = 0; i < tone.Length / 2; i++) tone[i * 2] = tone[i * 2 + 1] = 0.2f * (float)Math.Sin(i * 2 * Math.PI * 440 / 48000);
        string wav = Path.Combine(outDir, "tone.wav");
        WavWriter.WriteFloatStereo(wav, tone, 48000);

        string listErr;
        var psi = new Process { StartInfo = new ProcessStartInfo(ffmpeg, "-hide_banner -encoders") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true } };
        psi.Start(); var available = ProbeParse.Encoders(psi.StandardOutput.ReadToEnd()); psi.WaitForExit();

        int bad = 0;
        foreach (Container c in Enum.GetValues(typeof(Container)))
            foreach (var e in EncoderCatalog.For(c, available, false))
            {
                foreach (bool sbs in new[] { false, true })
                {
                    if (sbs && (c == Container.GIF || c == Container.PngSequence || e.Id != "vp9" && e.Id != "x264")) continue;
                    foreach (bool alpha in new[] { false, true })
                    {
                        if (alpha && (!e.SupportsAlpha || sbs)) continue;
                        string name = c + "_" + e.Id + (alpha ? "_alpha" : "") + (sbs ? "_sbs" : "");
                        string ext = FfmpegArgs.Extension(c);
                        string final = c == Container.PngSequence ? Path.Combine(outDir, name + "_%05d.png") : Path.Combine(outDir, name + "." + ext);
                        string audioCodec = EncoderCatalog.AudioCodecFor(c, "libopus");
                        string video = audioCodec != null ? Path.Combine(outDir, name + ".video." + ext) : final;
                        var o = new OutputSpec { Container = c, Encoder = e, Alpha = alpha, SideBySideAlpha = sbs, OutputPath = video, Resize = true, ResizeW = 256, ResizeH = 192, Rotation = 0 };
                        var input = new InputSpec { Raw = true, RawPixFmt = "rgba", Width = w, Height = h, BottomUp = true, Fps = fps };
                        string err;
                        var sw = Stopwatch.StartNew();
                        int code = RunFfmpeg(ffmpeg, FfmpegArgs.Video(input, o, null, null, 0), frames, out err);
                        if (code == 0 && audioCodec != null)
                        {
                            code = RunFfmpeg(ffmpeg, FfmpegArgs.Mux(video, wav, audioCodec, 128, final), null, out err);
                            File.Delete(video);
                        }
                        Console.WriteLine((code == 0 ? "ok   " : "FAIL ") + name + " (" + sw.ElapsedMilliseconds + " ms)" + (code == 0 ? "" : "  " + err.Replace('\n', ' ')));
                        if (code != 0) bad++;
                    }
                }
            }
        Console.WriteLine(bad + " failed");
        return bad == 0 ? 0 : 1;
    }
}
