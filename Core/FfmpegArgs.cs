using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace HSVideoExport.Core
{
    /// <summary>Where frames come from: raw pixels or encoded images on stdin, or an image sequence on disk.</summary>
    internal sealed class InputSpec
    {
        public bool Raw;
        public string RawPixFmt = "rgba";
        public int Width, Height;
        public bool BottomUp;
        public string ImageCodec = "png";
        public string SequencePattern;
        public int Fps = 60;
    }

    internal sealed class OutputSpec
    {
        public Container Container;
        public EncoderDef Encoder;
        public float Quality01 = 0.6f, Speed01 = 0.5f;
        public bool Alpha, SideBySideAlpha;
        public bool Resize;
        public int ResizeW, ResizeH;
        public int Rotation;
        public string ExtraArgs;
        public string OutputPath;
    }

    /// <summary>Builds ffmpeg command lines (arguments only, no exe).</summary>
    internal static class FfmpegArgs
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static string Quote(string path) { return "\"" + path + "\""; }

        /// <summary>image2 treats % as a pattern character; a literal % must be doubled.</summary>
        public static string EscapePattern(string s) { return s.Replace("%", "%%"); }

        /// <summary>Frames for N Timeline loops: Timeline time runs at timeScale, so slower playback needs more frames.</summary>
        public static int TimelineFrames(float loopLength, float loops, int fps, float timeScale)
        {
            if (timeScale <= 0f) timeScale = 1f;
            return System.Math.Max(1, (int)System.Math.Round(loopLength * loops * fps / timeScale));
        }

        public static string Extension(Container c)
        {
            switch (c)
            {
                case Container.WebM: return "webm";
                case Container.MP4: return "mp4";
                case Container.MKV: return "mkv";
                case Container.MOV: return "mov";
                case Container.GIF: return "gif";
                default: return "png";
            }
        }

        private static bool NeedsFaststart(string path)
        {
            string p = path.ToLowerInvariant();
            return p.EndsWith(".mp4") || p.EndsWith(".mov");
        }

        private static void AudioOut(StringBuilder sb, string codec, int kbps)
        {
            sb.Append("-c:a ").Append(codec).Append(' ');
            if (codec != "flac" && !codec.StartsWith("pcm_") && kbps > 0)
                sb.Append("-b:a ").Append(kbps.ToString(Inv)).Append("k ");
        }

        public static string Video(InputSpec i, OutputSpec o, string audioWavOrNull, string audioCodec, int audioKbps)
        {
            StringBuilder sb = new StringBuilder(512);
            sb.Append("-y -hide_banner -loglevel error -nostats -progress pipe:1 ");
            if (i.Raw)
                sb.Append("-f rawvideo -pix_fmt ").Append(i.RawPixFmt).Append(" -s ").Append(i.Width).Append('x').Append(i.Height)
                  .Append(" -r ").Append(i.Fps).Append(" -i - ");
            else if (i.SequencePattern != null)
                sb.Append("-f image2 -r ").Append(i.Fps).Append(" -i ").Append(Quote(i.SequencePattern)).Append(' ');
            else
                sb.Append("-f image2pipe -c:v ").Append(i.ImageCodec).Append(" -r ").Append(i.Fps).Append(" -i - ");
            bool audio = audioWavOrNull != null && audioCodec != null;
            if (audio)
                sb.Append("-i ").Append(Quote(audioWavOrNull)).Append(' ');

            List<string> chain = new List<string>();
            if (i.Raw && i.BottomUp) chain.Add("vflip");
            if (o.Resize && o.ResizeW > 0 && o.ResizeH > 0) chain.Add("scale=" + o.ResizeW + ":" + o.ResizeH + ":flags=lanczos");
            if (o.Rotation == 90) chain.Add("transpose=1");
            else if (o.Rotation == 180) chain.Add("transpose=1,transpose=1");
            else if (o.Rotation == 270) chain.Add("transpose=2");
            string pre = chain.Count == 0 ? "" : string.Join(",", chain.ToArray()) + ",";

            EncoderDef e = o.Encoder;
            bool sideBySide = o.SideBySideAlpha && o.Container != Container.GIF && o.Container != Container.PngSequence;
            bool alpha = o.Alpha && !sideBySide && e.SupportsAlpha;
            if (sideBySide)
                sb.Append("-filter_complex \"[0:v]").Append(pre)
                  .Append("format=rgba,split[c][a];[a]alphaextract,format=rgb24[m];[c]format=rgb24[cc];[cc][m]hstack[v]\" -map \"[v]\" ");
            else if (o.Container == Container.GIF)
                sb.Append("-filter_complex \"[0:v]").Append(pre).Append("split[a][b];[a]palettegen=reserve_transparent=")
                  .Append(alpha ? '1' : '0').Append("[p];[b][p]paletteuse=dither=sierra2_4a[v]\" -map \"[v]\" ");
            else
            {
                if (chain.Count != 0) sb.Append("-vf ").Append(string.Join(",", chain.ToArray())).Append(' ');
                if (audio) sb.Append("-map 0:v ");
            }
            if (audio) sb.Append("-map 1:a ");

            AppendEncoder(sb, o, e, alpha);
            if (audio) AudioOut(sb, audioCodec, audioKbps);
            if (NeedsFaststart(o.OutputPath)) sb.Append("-movflags +faststart ");
            if (!string.IsNullOrEmpty(o.ExtraArgs)) sb.Append(o.ExtraArgs.Trim()).Append(' ');
            sb.Append(Quote(o.OutputPath));
            return sb.ToString();
        }

        private static void AppendEncoder(StringBuilder sb, OutputSpec o, EncoderDef e, bool alpha)
        {
            int q = EncoderCatalog.MapQuality(e, o.Quality01);
            string speed = EncoderCatalog.MapSpeedArgs(e, o.Speed01);
            switch (e.Id)
            {
                case "vp9":
                    sb.Append("-c:v libvpx-vp9 -b:v 0 -crf ").Append(q).Append(" -row-mt 1 -tile-columns 2 -auto-alt-ref 1 -lag-in-frames 25 ")
                      .Append(speed).Append(alpha ? " -pix_fmt yuva420p -metadata:s:v:0 alpha_mode=1 " : " -pix_fmt yuv420p ");
                    return;
                case "svtav1":
                    sb.Append("-c:v libsvtav1 -crf ").Append(q).Append(' ').Append(speed).Append(" -pix_fmt yuv420p10le ");
                    return;
                case "prores_hq":
                    sb.Append("-c:v prores_ks -profile:v 3 -pix_fmt yuv422p10le ");
                    return;
                case "prores_4444":
                    sb.Append("-c:v prores_ks -profile:v 4 -pix_fmt ").Append(alpha ? "yuva444p10le " : "yuv444p10le ");
                    return;
                case "ffv1":
                    sb.Append("-c:v ffv1 -level 3 -pix_fmt ").Append(alpha ? "bgra " : "yuv444p ");
                    return;
                case "x264_lossless":
                    sb.Append("-c:v libx264 -qp 0 ").Append(speed).Append(" -pix_fmt yuv444p ");
                    return;
                case "gif":
                    return;
                case "png":
                    sb.Append("-c:v png -pix_fmt ").Append(alpha ? "rgba " : "rgb24 ");
                    return;
            }
            sb.Append("-c:v ").Append(e.FfmpegName).Append(' ');
            switch (e.Rate)
            {
                case RateKind.Crf: sb.Append("-crf ").Append(q).Append(' ').Append(speed); break;
                case RateKind.NvencCq: sb.Append("-rc vbr -cq ").Append(q).Append(" -b:v 0 -tune hq -multipass fullres -spatial-aq 1 ").Append(speed); break;
                case RateKind.QsvGlobalQuality: sb.Append("-global_quality ").Append(q).Append(' ').Append(speed); break;
                case RateKind.AmfQp: sb.Append("-rc cqp -qp_i ").Append(q).Append(" -qp_p ").Append(q).Append(' ').Append(speed); break;
            }
            sb.Append(" -pix_fmt yuv420p ");
        }

        public static string Mux(string videoPath, string wavPath, string audioCodec, int audioKbps, string outPath)
        {
            StringBuilder sb = new StringBuilder(256);
            sb.Append("-y -hide_banner -loglevel error -i ").Append(Quote(videoPath)).Append(" -i ").Append(Quote(wavPath))
              .Append(" -map 0:v -map 1:a -c:v copy ");
            AudioOut(sb, audioCodec, audioKbps);
            if (NeedsFaststart(outPath)) sb.Append("-movflags +faststart ");
            sb.Append(Quote(outPath));
            return sb.ToString();
        }

        public static string Decode(string inPath) { return "-v error -i " + Quote(inPath) + " -f f32le -ac 2 -ar 48000 -"; }

        public static string ProbeEncode(string ffmpegName)
        {
            return "-v error -f lavfi -i testsrc=size=256x256:rate=30 -t 1 -pix_fmt yuv420p -c:v " + ffmpegName + " -f null -";
        }
    }
}
