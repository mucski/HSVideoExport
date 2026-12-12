using HSVideoExport.Core;

internal static partial class Program
{
    private static InputSpec RawIn(int w, int h, bool bottomUp, int fps)
    {
        return new InputSpec { Raw = true, RawPixFmt = "rgba", Width = w, Height = h, BottomUp = bottomUp, Fps = fps };
    }

    private static InputSpec SeqIn(string pattern, int fps) { return new InputSpec { SequencePattern = pattern, ImageCodec = "png", Fps = fps }; }

    private static OutputSpec Out(Container c, string enc, bool alpha = false, bool sideBySide = false, int rotation = 0, string path = @"D:\o\out.x")
    {
        return new OutputSpec { Container = c, Encoder = EncoderCatalog.ById(enc), Quality01 = 0.5f, Speed01 = 0.5f, Alpha = alpha, SideBySideAlpha = sideBySide, Rotation = rotation, OutputPath = path };
    }

    private static void TestArgs()
    {
        var vp9 = FfmpegArgs.Video(RawIn(1920, 1080, true, 60), Out(Container.WebM, "vp9", path: @"D:\a b\c.webm"), null, null, 0);
        Check(vp9.Contains("-f rawvideo -pix_fmt rgba -s 1920x1080 -r 60 -i -"), "raw input");
        Check(vp9.Contains("vflip"), "bottom-up flipped");
        Check(vp9.Contains("-auto-alt-ref 1") && vp9.Contains("-row-mt 1") && vp9.Contains("-b:v 0") && vp9.Contains("-crf 32"), "vp9 flags");
        Check(!vp9.Contains("alpha_mode") && vp9.Contains("-pix_fmt yuv420p"), "no alpha metadata when opaque");
        Check(vp9.EndsWith("\"D:\\a b\\c.webm\""), "ArgsQuotePathsWithSpaces");
        Check(vp9.Contains("-progress pipe:1") && vp9.StartsWith("-y "), "common flags");
        var vp9a = FfmpegArgs.Video(RawIn(64, 64, false, 30), Out(Container.WebM, "vp9", alpha: true), null, null, 0);
        Check(vp9a.Contains("yuva420p") && vp9a.Contains("alpha_mode=1") && !vp9a.Contains("vflip"), "vp9 alpha");
        var withAudio = FfmpegArgs.Video(SeqIn(@"D:\f\%d.png", 30), Out(Container.MP4, "x264", path: @"D:\o\o.mp4"), @"D:\t\a.wav", "aac", 192);
        Check(withAudio.Contains("-f image2 -r 30 -i \"D:\\f\\%d.png\""), "sequence input");
        Check(withAudio.Contains("-i \"D:\\t\\a.wav\"") && withAudio.Contains("-c:a aac -b:a 192k") && withAudio.Contains("+faststart"), "disk route audio");
        Check(withAudio.Contains("-map 0:v") && withAudio.Contains("-map 1:a"), "maps streams");
        var pipe = FfmpegArgs.Video(new InputSpec { ImageCodec = "png", Fps = 60 }, Out(Container.MP4, "h264_nvenc"), null, null, 0);
        Check(pipe.Contains("-f image2pipe -c:v png -r 60 -i -"), "encoded stdin input");
        Check(pipe.Contains("-rc vbr -cq 28 -b:v 0") && pipe.Contains("-preset p4") && pipe.Contains("-spatial-aq 1"), "nvenc flags");
        var mux = FfmpegArgs.Mux(@"v.webm", @"a.wav", "libopus", 128, @"o.webm");
        Check(mux.Contains("-c:v copy") && mux.Contains("-c:a libopus -b:a 128k") && mux.EndsWith("\"o.webm\""), "mux copies video");
        Check(FfmpegArgs.Mux(@"v.mp4", @"a.wav", "aac", 128, @"o.mp4").Contains("+faststart"), "mux mp4 faststart");
        var sbs = FfmpegArgs.Video(RawIn(100, 100, false, 30), Out(Container.WebM, "vp9", sideBySide: true), null, null, 0);
        Check(sbs.Contains("alphaextract") && sbs.Contains("hstack") && sbs.Contains("yuv420p") && !sbs.Contains("yuva"), "side-by-side alpha opaque");
        Check(FfmpegArgs.Video(RawIn(10, 10, false, 30), Out(Container.MP4, "x264", rotation: 90), null, null, 0).Contains("transpose=1"), "rotation 90");
        Check(FfmpegArgs.Video(RawIn(10, 10, false, 30), Out(Container.MP4, "x264", rotation: 270), null, null, 0).Contains("transpose=2"), "rotation 270");
        var resize = Out(Container.MP4, "x264"); resize.Resize = true; resize.ResizeW = 1280; resize.ResizeH = 720;
        Check(FfmpegArgs.Video(RawIn(10, 10, true, 30), resize, null, null, 0).Contains("vflip,scale=1280:720:flags=lanczos"), "filter order");
        Check(FfmpegArgs.Video(RawIn(10, 10, false, 30), Out(Container.MOV, "prores_4444", alpha: true), null, null, 0).Contains("-profile:v 4 -pix_fmt yuva444p10le"), "prores 4444");
        Check(FfmpegArgs.Video(RawIn(10, 10, false, 30), Out(Container.MKV, "x264_lossless"), null, null, 0).Contains("-qp 0"), "x264 lossless");
        var gif = FfmpegArgs.Video(RawIn(10, 10, false, 30), Out(Container.GIF, "gif"), null, null, 0);
        Check(gif.Contains("palettegen") && gif.Contains("paletteuse"), "gif palette");
        var png = FfmpegArgs.Video(RawIn(10, 10, false, 30), Out(Container.PngSequence, "png", path: @"D:\seq\shot_%05d.png"), null, null, 0);
        Check(png.Contains("-c:v png") && png.Contains("rgb24") && png.EndsWith("\"D:\\seq\\shot_%05d.png\""), "png sequence");
        var extra = Out(Container.MP4, "x264"); extra.ExtraArgs = "-tune animation";
        Check(FfmpegArgs.Video(RawIn(10, 10, false, 30), extra, null, null, 0).Contains("-tune animation \"D:\\o\\out.x\""), "extra args before output");
        Check(FfmpegArgs.Decode(@"C:\x y.mp3") == "-v error -i \"C:\\x y.mp3\" -f f32le -ac 2 -ar 48000 -", "decode");
        Check(FfmpegArgs.ProbeEncode("av1_nvenc").Contains("-c:v av1_nvenc -f null -"), "probe");
        Check(FfmpegArgs.Extension(Container.WebM) == "webm" && FfmpegArgs.Extension(Container.MOV) == "mov", "extensions");
        Check(FfmpegArgs.Video(RawIn(10, 10, false, 30), Out(Container.WebM, "svtav1"), null, null, 0).Contains("-c:v libsvtav1 -crf 35 -preset 7"), "svt flags");
    }
}
