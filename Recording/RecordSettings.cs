using HSVideoExport.Core;

namespace HSVideoExport.Recording
{
    internal enum LimitMode { Frames, Seconds, Animation, Timeline }

    internal sealed class RecordSettings
    {
        public int Source; // index into the source list
        public int Fps = 60;
        public bool Limit = true;
        public LimitMode LimitBy = LimitMode.Timeline;
        public float LimitNumber = 1f; // frames / seconds / loops
        public int Prewarm = 1;
        public Container Container = Container.WebM;
        public string EncoderId = "vp9";
        public float Quality = 0.6f, Speed = 0.5f;
        public bool Resize;
        public int ResizeW = 1920, ResizeH = 1080;
        public int Rotation;
        public bool SideBySideAlpha;
        public bool Audio = true;
        public string MkvAudio = "libopus";
        public int AudioKbps = 160;
        public bool MuteGame = true;
        public string Prefix = "", Suffix = "";
        public string OutputFolder = "";
        public bool KeepFrames;
        public bool DynamicBonesEveryFrame;
        public bool CloseStudio;
        public string ExtraArgs = "";
        public string FfmpegOverride = "";

        public void Load(KeyValueConfig c)
        {
            Source = c.GetInt("source", Source);
            Fps = c.GetInt("fps", Fps);
            Limit = c.GetBool("limit", Limit);
            LimitBy = (LimitMode)c.GetInt("limitBy", (int)LimitBy);
            LimitNumber = c.GetFloat("limitNumber", LimitNumber);
            Prewarm = c.GetInt("prewarm", Prewarm);
            Container = (Container)c.GetInt("container", (int)Container);
            EncoderId = c.Get("encoder", EncoderId);
            Quality = c.GetFloat("quality", Quality);
            Speed = c.GetFloat("speed", Speed);
            Resize = c.GetBool("resize", Resize);
            ResizeW = c.GetInt("resizeW", ResizeW);
            ResizeH = c.GetInt("resizeH", ResizeH);
            Rotation = c.GetInt("rotation", Rotation);
            SideBySideAlpha = c.GetBool("sideBySideAlpha", SideBySideAlpha);
            Audio = c.GetBool("audio", Audio);
            MkvAudio = c.Get("mkvAudio", MkvAudio);
            AudioKbps = c.GetInt("audioKbps", AudioKbps);
            MuteGame = c.GetBool("muteGame", MuteGame);
            Prefix = c.Get("prefix", Prefix);
            Suffix = c.Get("suffix", Suffix);
            OutputFolder = c.Get("outputFolder", OutputFolder);
            KeepFrames = c.GetBool("keepFrames", KeepFrames);
            DynamicBonesEveryFrame = c.GetBool("dbEveryFrame", DynamicBonesEveryFrame);
            CloseStudio = false; // never remembered: a forgotten switch would close Studio after the next export
            ExtraArgs = c.Get("extraArgs", ExtraArgs);
            FfmpegOverride = c.Get("ffmpeg", FfmpegOverride);
            if (Fps < 1) Fps = 1;
            if ((int)LimitBy < 0 || (int)LimitBy > 3) LimitBy = LimitMode.Seconds;
            if ((int)Container < 0 || (int)Container > 5) Container = Container.WebM;
        }

        public void Save(KeyValueConfig c)
        {
            c.Set("source", Source); c.Set("fps", Fps); c.Set("limit", Limit); c.Set("limitBy", (int)LimitBy);
            c.Set("limitNumber", LimitNumber); c.Set("prewarm", Prewarm); c.Set("container", (int)Container);
            c.Set("encoder", EncoderId); c.Set("quality", Quality); c.Set("speed", Speed); c.Set("resize", Resize);
            c.Set("resizeW", ResizeW); c.Set("resizeH", ResizeH); c.Set("rotation", Rotation);
            c.Set("sideBySideAlpha", SideBySideAlpha); c.Set("audio", Audio); c.Set("mkvAudio", MkvAudio);
            c.Set("audioKbps", AudioKbps); c.Set("muteGame", MuteGame); c.Set("prefix", Prefix); c.Set("suffix", Suffix);
            c.Set("outputFolder", OutputFolder); c.Set("keepFrames", KeepFrames); c.Set("dbEveryFrame", DynamicBonesEveryFrame);
            c.Set("extraArgs", ExtraArgs); c.Set("ffmpeg", FfmpegOverride);
        }
    }
}
