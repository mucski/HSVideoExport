using HSVideoExport.Core;

internal static partial class Program
{
    private static EncoderDef Def(string id) { return EncoderCatalog.ById(id); }

    private static void TestCatalog()
    {
        Check(EncoderCatalog.MapQuality(Def("x264"), 0f) == 30 && EncoderCatalog.MapQuality(Def("x264"), 1f) == 14, "x264 crf range");
        Check(EncoderCatalog.MapQuality(Def("vp9"), 1f) == 18, "vp9 best");
        Check(EncoderCatalog.MapQuality(Def("svtav1"), 0f) == 50, "svt worst");
        Check(EncoderCatalog.MapQuality(Def("h264_nvenc"), 1f) == 16, "nvenc best");
        var webm = EncoderCatalog.For(Container.WebM, new[] { "libvpx-vp9", "libsvtav1", "av1_nvenc" }, false);
        Check(webm.Count == 3 && webm[0].Id == "vp9", "webm list order");
        Check(EncoderCatalog.For(Container.WebM, new[] { "libvpx-vp9", "libsvtav1" }, true).Count == 1, "webm alpha = vp9 only");
        Check(EncoderCatalog.For(Container.MP4, new[] { "libx264" }, false).Count == 1, "unavailable hidden");
        Check(EncoderCatalog.For(Container.MKV, new[] { "libx264" }, false).Count == 2, "mkv x264 + x264 lossless share ffmpeg name");
        Check(EncoderCatalog.MapSpeedArgs(Def("h264_nvenc"), 0f).Contains("p7"), "nvenc slowest p7");
        Check(EncoderCatalog.MapSpeedArgs(Def("h264_nvenc"), 1f).Contains("p1"), "nvenc fastest p1");
        Check(EncoderCatalog.MapSpeedArgs(Def("x264"), 0f).Contains("veryslow"), "x264 slowest");
        Check(EncoderCatalog.MapSpeedArgs(Def("x264"), 1f).Contains("veryfast"), "x264 fastest");
        Check(EncoderCatalog.MapSpeedArgs(Def("svtav1"), 0.5f).Contains("-preset 7"), "svt mid preset 7");
        Check(EncoderCatalog.MapSpeedArgs(Def("vp9"), 0f).Contains("-cpu-used 1") && EncoderCatalog.MapSpeedArgs(Def("vp9"), 0f).Contains("-deadline good"), "vp9 speed");
        Check(EncoderCatalog.AudioCodecFor(Container.WebM, "flac") == "libopus", "webm opus");
        Check(EncoderCatalog.AudioCodecFor(Container.MP4, "flac") == "aac", "mp4 aac");
        Check(EncoderCatalog.AudioCodecFor(Container.MKV, "flac") == "flac", "mkv pick");
        Check(EncoderCatalog.AudioCodecFor(Container.GIF, "flac") == null, "gif none");
        Check(Def("gif").Containers.Length == 1 && Def("png").SupportsAlpha, "gif/png defs");
    }
}
