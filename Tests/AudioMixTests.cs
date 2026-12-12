using System;
using System.Collections.Generic;
using System.IO;
using HSVideoExport.Core;

internal static partial class Program
{
    private static float[] Seq(float start, float step, int n) { var a = new float[n]; for (int i = 0; i < n; i++) a[i] = start + step * i; return a; }
    private static float[] Repeat(float v, int n) { var a = new float[n]; for (int i = 0; i < n; i++) a[i] = v; return a; }
    private static float[] Ones(int n) { return Repeat(1f, n); }
    private static bool AllZero(float[] a) { foreach (float v in a) if (v != 0f) return false; return true; }

    private static List<MixTrack> OneClip(float start, float len)
    {
        return new List<MixTrack> { new MixTrack { Clips = new List<MixClip> { new MixClip { File = "a.wav", Start = start, Length = len } } } };
    }

    private static List<MixTrack> MutedTrack() { var t = OneClip(0, 1); t[0].Mute = true; return t; }

    private static List<MixTrack> TwoClips(float vol)
    {
        var t = OneClip(0, 1);
        t[0].Clips[0].Volume = vol;
        t[0].Clips.Add(new MixClip { File = "a.wav", Start = 0, Length = 1, Volume = vol });
        return t;
    }

    private static SourceLookup Const(float v, float seconds)
    {
        var src = new PcmSource { Interleaved = Repeat(v, (int)(48000 * seconds) * 2) };
        return c => src;
    }

    private static void TestAudioMix()
    {
        var t = Seq(0f, 0.1f, 10);
        float[] o = AudioMix.Render(t, 10, 5f, 5f, Ones(10), OneClip(0, 1), Const(0.5f, 2f));
        Check(o.Length == 48000 * 2, "length = frames/fps seconds stereo");
        Check(Near(o[24000 * 2], 0.5f) && Near(o[24000 * 2 + 1], 0.5f), "plays at volume 1");

        float[] ns = AudioMix.Render(Seq(2f, 0.1f, 10), 10, 5f, 5f, Ones(10), OneClip(2.5f, 1), Const(0.5f, 2f));
        Check(Near(ns[1000], 0f) && Near(ns[30000 * 2], 0.5f), "NonZeroStart");

        Check(AllZero(AudioMix.Render(Repeat(1f, 10), 10, 5f, 5f, Ones(10), OneClip(0, 5), Const(0.5f, 5f))), "PausedIsSilent");
        Check(Near(AudioMix.StepFor(new[] { 0.8f, 0.9f, 0f, 0.1f }, 1, 10, Ones(4), 1f), 0.1f), "WrapIsNormalStep");
        Check(Near(AudioMix.StepFor(new[] { 0f, 0.2f, 0.4f }, 0, 10, new[] { 2f, 2f, 2f }, 5f), 0.2f), "DoubleSpeedSpansTwoSteps");
        Check(Near(AudioMix.StepFor(new[] { 0f, 0.1f, 0.2f }, 2, 10, Ones(3), 5f), 0.1f), "last frame reuses previous step");
        Check(AudioMix.StepFor(new[] { 0f, 3f }, 0, 10, Ones(2), 5f) == 0f, "seek silent");
        Check(AllZero(AudioMix.Render(t, 10, 5f, 5f, Ones(10), OneClip(0, 1), c => null)), "MissingSourceIsSilent");
        Check(AllZero(AudioMix.Render(t, 10, 5f, 5f, Ones(10), MutedTrack(), Const(0.5f, 2f))), "muted track silent");
        Check(Near(AudioMix.FadeGain(new MixClip { Start = 0, Length = 2, FadeIn = 1 }, 0.5f), 0.5f), "fade in half");
        Check(Near(AudioMix.FadeGain(new MixClip { Start = 0, Length = 2, FadeOut = 1 }, 1.5f), 0.5f), "fade out half");
        float[] loud = AudioMix.Render(t, 10, 5f, 5f, Ones(10), TwoClips(0.6f), Const(1f, 2f));
        Check(loud[24000 * 2] < 1f && loud[24000 * 2] > 0.9f, "soft clip");
        float[] quiet = AudioMix.Render(t, 10, 5f, 5f, Ones(10), TwoClips(0.4f), Const(1f, 2f));
        Check(Near(quiet[24000 * 2], 0.8f), "no clip below 0.9");

        // Offset (trim): file sample at fileTime = t - start + offset. Ramp source: value = sample index / 48000 (seconds).
        var ramp = new float[48000 * 4 * 2];
        for (int i = 0; i < ramp.Length / 2; i++) ramp[i * 2] = ramp[i * 2 + 1] = i / 480000f; // seconds / 10, stays under the 0.9 soft-clip knee
        var trimmed = OneClip(0, 1); trimmed[0].Clips[0].Offset = 2f;
        float[] tr = AudioMix.Render(t, 10, 5f, 5f, Ones(10), trimmed, c => new PcmSource { Interleaved = ramp });
        Check(Near(tr[24000 * 2], 0.25f, 0.001f), "offset trims the file start " + tr[24000 * 2]);
        // Double speed: frame spans 0.2 s of timeline -> plays file twice as fast.
        float[] ds = AudioMix.Render(Seq(0f, 0.2f, 5), 10, 5f, 5f, Repeat(2f, 5), OneClip(0, 3), c => new PcmSource { Interleaved = ramp });
        Check(ds.Length == 24000 * 2 && Near(ds[12000 * 2], 0.05f, 0.001f), "double speed pitch");
        // Clip past the timeline duration is cut.
        Check(AllZero(AudioMix.Render(Seq(3f, 0.1f, 10), 10, 3f, 3f, Ones(10), OneClip(2, 5), Const(0.5f, 6f))), "after duration silent");

        string tmp = Path.Combine(Path.GetTempPath(), "hsve_test.wav");
        WavWriter.WriteFloatStereo(tmp, new float[4], 48000);
        Check(new FileInfo(tmp).Length == 44 + 16 + 14, "wav size (WAVE_FORMAT_EXTENSIBLE-free float header with fact chunk)");
        File.Delete(tmp);
    }
}
