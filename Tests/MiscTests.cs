using System;
using System.IO;
using HSVideoExport.Core;

internal static partial class Program
{
    private static void TestMisc()
    {
        string sample = "Encoders:\n V..... = Video\n ------\n V....D av1_nvenc            NVIDIA NVENC av1 encoder (codec av1)\n V..... libx264              libx264 H.264\n A....D aac                  AAC (Advanced Audio Coding)\n";
        var enc = ProbeParse.Encoders(sample);
        Check(enc.Contains("av1_nvenc") && enc.Contains("libx264") && enc.Contains("aac"), "encoders parsed");
        Check(!enc.Contains("=") && !enc.Contains("------"), "header lines skipped");
        Check(ProbeParse.Version("ffmpeg version 9.0-full_build-www.gyan.dev Copyright (c) 2000-2026") == "9.0-full_build-www.gyan.dev", "version");
        Check(ProbeParse.Version("garbage") == "", "version unknown");

        Check(FileNaming.VideoName("a<", "", new DateTime(2026, 12, 12, 14, 3, 5), "", "webm") == "avideo_2026-12-12_14-03-05.webm", "video name default scene");
        Check(FileNaming.VideoName("", "intro", new DateTime(2026, 1, 2, 3, 4, 5), "_x", "mp4") == "intro_2026-01-02_03-04-05_x.mp4", "video name scene + suffix");
        Check(FileNaming.Sanitize("a/b:c?") == "abc", "sanitize");

        string path = Path.Combine(Path.GetTempPath(), "hsve_cfg.txt");
        if (File.Exists(path)) File.Delete(path);
        var cfg = new KeyValueConfig(path);
        cfg.Set("fps", 60); cfg.Set("q", 0.65f); cfg.Set("on", true); cfg.Set("name", "a=b");
        cfg.Save();
        var back = new KeyValueConfig(path);
        Check(back.GetInt("fps", 0) == 60 && Near(back.GetFloat("q", 0f), 0.65f) && back.GetBool("on", false) && back.Get("name", "") == "a=b", "config round trip");
        Check(back.GetInt("missing", 7) == 7, "config default");
        File.Delete(path);
    }
}
