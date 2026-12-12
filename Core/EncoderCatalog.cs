using System;
using System.Collections.Generic;

namespace HSVideoExport.Core
{
    internal enum Container { WebM, MP4, MKV, MOV, GIF, PngSequence }

    internal enum RateKind { Crf, NvencCq, QsvGlobalQuality, AmfQp, ProRes, Lossless, None }

    internal enum SpeedKind { X26x, Svt, Nvenc, Vp9, Qsv, Amf, None }

    internal sealed class EncoderDef
    {
        public string Id, FfmpegName, Label;
        public bool Hardware, SupportsAlpha;
        public Container[] Containers;
        public RateKind Rate;
        public SpeedKind Speed;
        /// <summary>Quality value at slider 0 (smallest file) and slider 1 (best picture).</summary>
        public int QualityWorst, QualityBest;

        public bool In(Container c)
        {
            for (int i = 0; i < Containers.Length; i++)
                if (Containers[i] == c) return true;
            return false;
        }
    }

    /// <summary>Every encoder the exporter knows, and how its quality / speed sliders map to ffmpeg options.</summary>
    internal static class EncoderCatalog
    {
        private static readonly Container[] WebMMkv = { Container.WebM, Container.MKV };
        private static readonly Container[] Av1 = { Container.WebM, Container.MP4, Container.MKV };
        private static readonly Container[] Mp4MkvMov = { Container.MP4, Container.MKV, Container.MOV };

        public static readonly IList<EncoderDef> All = new List<EncoderDef>
        {
            E("vp9", "libvpx-vp9", "VP9", false, true, WebMMkv, RateKind.Crf, SpeedKind.Vp9, 45, 18),
            E("svtav1", "libsvtav1", "AV1 (SVT, CPU)", false, false, Av1, RateKind.Crf, SpeedKind.Svt, 50, 20),
            E("av1_nvenc", "av1_nvenc", "AV1 (NVIDIA)", true, false, Av1, RateKind.NvencCq, SpeedKind.Nvenc, 40, 16),
            E("av1_qsv", "av1_qsv", "AV1 (Intel)", true, false, Av1, RateKind.QsvGlobalQuality, SpeedKind.Qsv, 38, 16),
            E("av1_amf", "av1_amf", "AV1 (AMD)", true, false, Av1, RateKind.AmfQp, SpeedKind.Amf, 38, 16),
            E("x264", "libx264", "H.264 (x264, CPU)", false, false, Mp4MkvMov, RateKind.Crf, SpeedKind.X26x, 30, 14),
            E("h264_nvenc", "h264_nvenc", "H.264 (NVIDIA)", true, false, Mp4MkvMov, RateKind.NvencCq, SpeedKind.Nvenc, 40, 16),
            E("h264_qsv", "h264_qsv", "H.264 (Intel)", true, false, Mp4MkvMov, RateKind.QsvGlobalQuality, SpeedKind.Qsv, 38, 16),
            E("h264_amf", "h264_amf", "H.264 (AMD)", true, false, Mp4MkvMov, RateKind.AmfQp, SpeedKind.Amf, 38, 16),
            E("x265", "libx265", "HEVC (x265, CPU)", false, false, Mp4MkvMov, RateKind.Crf, SpeedKind.X26x, 32, 16),
            E("hevc_nvenc", "hevc_nvenc", "HEVC (NVIDIA)", true, false, Mp4MkvMov, RateKind.NvencCq, SpeedKind.Nvenc, 40, 16),
            E("hevc_qsv", "hevc_qsv", "HEVC (Intel)", true, false, Mp4MkvMov, RateKind.QsvGlobalQuality, SpeedKind.Qsv, 38, 16),
            E("hevc_amf", "hevc_amf", "HEVC (AMD)", true, false, Mp4MkvMov, RateKind.AmfQp, SpeedKind.Amf, 38, 16),
            E("prores_hq", "prores_ks", "ProRes 422 HQ", false, false, new[] { Container.MOV }, RateKind.ProRes, SpeedKind.None, 0, 0),
            E("prores_4444", "prores_ks", "ProRes 4444 (alpha)", false, true, new[] { Container.MOV }, RateKind.ProRes, SpeedKind.None, 0, 0),
            E("ffv1", "ffv1", "FFV1 (lossless)", false, true, new[] { Container.MKV }, RateKind.Lossless, SpeedKind.None, 0, 0),
            E("x264_lossless", "libx264", "H.264 lossless", false, false, new[] { Container.MKV }, RateKind.Lossless, SpeedKind.X26x, 0, 0),
            E("gif", "gif", "GIF", false, true, new[] { Container.GIF }, RateKind.None, SpeedKind.None, 0, 0),
            E("png", "png", "PNG images", false, true, new[] { Container.PngSequence }, RateKind.None, SpeedKind.None, 0, 0),
        };

        private static EncoderDef E(string id, string ff, string label, bool hw, bool alpha, Container[] c, RateKind r, SpeedKind s, int worst, int best)
        {
            return new EncoderDef { Id = id, FfmpegName = ff, Label = label, Hardware = hw, SupportsAlpha = alpha, Containers = c, Rate = r, Speed = s, QualityWorst = worst, QualityBest = best };
        }

        public static EncoderDef ById(string id)
        {
            for (int i = 0; i < All.Count; i++)
                if (All[i].Id == id) return All[i];
            return null;
        }

        /// <summary>Encoders for a container whose ffmpeg encoder is available (gif/png always are), in catalog order.</summary>
        public static List<EncoderDef> For(Container c, ICollection<string> available, bool needAlpha)
        {
            List<EncoderDef> list = new List<EncoderDef>();
            for (int i = 0; i < All.Count; i++)
            {
                EncoderDef e = All[i];
                if (!e.In(c) || (needAlpha && !e.SupportsAlpha)) continue;
                if (available != null && !available.Contains(e.FfmpegName)) continue;
                list.Add(e);
            }
            return list;
        }

        private static float Clamp01(float v) { return v < 0f ? 0f : (v > 1f ? 1f : v); }

        private static int Lerp(int a, int b, float t) { return (int)Math.Round(a + (b - a) * Clamp01(t), MidpointRounding.AwayFromZero); }

        public static int MapQuality(EncoderDef e, float q01) { return Lerp(e.QualityWorst, e.QualityBest, q01); }

        private static readonly string[] X26xPresets = { "veryslow", "slower", "slow", "medium", "fast", "faster", "veryfast" };

        private static string Pick(string[] options, float s01)
        {
            int i = (int)Math.Round(Clamp01(s01) * (options.Length - 1), MidpointRounding.AwayFromZero);
            return options[i];
        }

        public static string MapSpeedArgs(EncoderDef e, float s01)
        {
            switch (e.Speed)
            {
                case SpeedKind.X26x: return "-preset " + Pick(X26xPresets, s01);
                case SpeedKind.Qsv: return "-preset " + Pick(X26xPresets, s01);
                case SpeedKind.Svt: return "-preset " + Lerp(4, 10, s01);
                case SpeedKind.Nvenc: return "-preset p" + Lerp(7, 1, s01);
                case SpeedKind.Vp9: return "-deadline good -cpu-used " + Lerp(1, 5, s01);
                case SpeedKind.Amf: return "-quality " + Pick(new[] { "quality", "balanced", "speed" }, s01);
                default: return "";
            }
        }

        public static string AudioCodecFor(Container c, string mkvPick)
        {
            switch (c)
            {
                case Container.WebM: return "libopus";
                case Container.MP4:
                case Container.MOV: return "aac";
                case Container.MKV: return mkvPick;
                default: return null;
            }
        }
    }
}
