using System;
using System.Collections.Generic;

namespace HSVideoExport.Core
{
    /// <summary>One placed sound, copied from Timeline's AudioClipData.</summary>
    internal sealed class MixClip
    {
        public string File = "", EmbedHash;
        public float Start, Offset, Length, Volume = 1f, FadeIn, FadeOut;
    }

    internal sealed class MixTrack
    {
        public float Volume = 1f;
        public bool Mute;
        public List<MixClip> Clips = new List<MixClip>();
    }

    /// <summary>Decoded sound: stereo interleaved, 48000 Hz.</summary>
    internal sealed class PcmSource
    {
        public float[] Interleaved;
    }

    internal delegate PcmSource SourceLookup(MixClip c);

    /// <summary>
    /// Mixes Timeline audio over the recorded frames. Frame i was captured at timeline time times[i]; its audio covers
    /// times[i] .. times[i] + step, spread over the frame's output samples, so loops, seeks, speed changes and a
    /// non-zero start all follow what was actually recorded.
    /// </summary>
    internal static class AudioMix
    {
        public const int Rate = 48000;

        // Same behaviour as Timeline's AudioMath.ClipTimeAt / FadeGain.
        public static bool ClipTimeAt(MixClip c, float t, float duration, out float fileTime)
        {
            fileTime = t - c.Start + c.Offset;
            return t >= c.Start && t < c.Start + c.Length && t < duration;
        }

        public static float FadeGain(MixClip c, float t)
        {
            float x = t - c.Start;
            if (x <= 0f || x >= c.Length)
                return 0f;
            float half = c.Length * 0.5f;
            float fin = Math.Min(c.FadeIn, half), fout = Math.Min(c.FadeOut, half);
            float g = 1f;
            if (fin > 0f && x < fin)
                g = Math.Min(g, x / fin);
            float left = c.Length - x;
            if (fout > 0f && left < fout)
                g = Math.Min(g, left / fout);
            return g;
        }

        /// <summary>Timeline seconds covered by frame i; 0 = silent (paused, stopped or a seek).</summary>
        public static float StepFor(float[] times, int i, int fps, float[] timeScales, float loopLength)
        {
            int n = times.Length;
            float scale = Math.Max(1f, timeScales[i]);
            float max = 4f * scale / fps;
            float d;
            if (n < 2) d = timeScales[i] / fps;
            else if (i < n - 1) d = times[i + 1] - times[i];
            else d = times[i] - times[i - 1];
            if (d < 0f && loopLength > 0f && d + loopLength >= 0f && d + loopLength <= max)
                d += loopLength;
            return d <= 0f || d > max ? 0f : d;
        }

        public static long SampleOf(int frame, int fps) { return (long)frame * Rate / fps; }

        public static float[] Render(float[] frameTimes, int fps, float duration, float loopLength, float[] timeScales, IList<MixTrack> tracks, SourceLookup lookup)
        {
            int n = frameTimes.Length;
            long total = SampleOf(n, fps);
            float[] outBuf = new float[total * 2];

            List<MixClip> clips = new List<MixClip>();
            List<PcmSource> sources = new List<PcmSource>();
            List<float> gains = new List<float>();
            foreach (MixTrack t in tracks)
            {
                if (t.Mute) continue;
                foreach (MixClip c in t.Clips)
                {
                    PcmSource s = lookup(c);
                    if (s == null || s.Interleaved == null || s.Interleaved.Length < 4) continue;
                    clips.Add(c);
                    sources.Add(s);
                    gains.Add(c.Volume * t.Volume);
                }
            }
            if (clips.Count == 0) return outBuf;

            for (int i = 0; i < n; i++)
            {
                float d = StepFor(frameTimes, i, fps, timeScales, loopLength);
                if (d == 0f) continue;
                long start = SampleOf(i, fps), end = SampleOf(i + 1, fps);
                float span = end - start;
                for (long k = start; k < end; k++)
                {
                    float tau = frameTimes[i] + d * (k - start) / span;
                    float l = 0f, r = 0f;
                    for (int ci = 0; ci < clips.Count; ci++)
                    {
                        MixClip c = clips[ci];
                        float ft;
                        if (!ClipTimeAt(c, tau, duration, out ft) || ft < 0f) continue;
                        float[] src = sources[ci].Interleaved;
                        int frames = src.Length / 2;
                        double pos = ft * (double)Rate;
                        int idx = (int)pos;
                        if (idx >= frames) continue;
                        float frac = (float)(pos - idx);
                        int nxt = idx + 1 < frames ? idx + 1 : idx;
                        float g = gains[ci] * FadeGain(c, tau);
                        l += (src[idx * 2] + (src[nxt * 2] - src[idx * 2]) * frac) * g;
                        r += (src[idx * 2 + 1] + (src[nxt * 2 + 1] - src[idx * 2 + 1]) * frac) * g;
                    }
                    outBuf[k * 2] = SoftClip(l);
                    outBuf[k * 2 + 1] = SoftClip(r);
                }
            }
            return outBuf;
        }

        private static float SoftClip(float x)
        {
            float a = Math.Abs(x);
            if (a <= 0.9f) return x;
            float y = 0.9f + 0.1f * (float)Math.Tanh((a - 0.9f) / 0.1f);
            return x < 0f ? -y : y;
        }
    }
}
