using System.Threading;
using HSVideoExport.Core;

internal static partial class Program
{
    private static void TestReviewFixes()
    {
        // Stalled consumer: ffmpeg alive but not reading -> Rent gives up after the stall time instead of freezing the game.
        var gs = new GateStream();
        var w = new FrameWriter(gs, 1, 0.5f);
        bool done = false;
        var t = new Thread(() => { for (int i = 0; i < 4; i++) { byte[] b = w.Rent(4); w.Enqueue(b, 4); } done = true; });
        t.Start();
        Check(t.Join(4000) && done, "stalled writer releases the producer");
        Check(w.Failed && w.Error.Contains("stopped reading"), "stall reported");
        gs.Gate.Set();
        w.Finish();

        // Limit by Timeline counts game time, so speed changes the frame count.
        Check(FfmpegArgs.TimelineFrames(10f, 1f, 30, 1f) == 300, "timeline frames at speed 1");
        Check(FfmpegArgs.TimelineFrames(10f, 1f, 30, 0.5f) == 600, "half speed records the whole loop");
        Check(FfmpegArgs.TimelineFrames(10f, 1f, 30, 0f) == 300, "speed 0 falls back to 1");

        // '%' is legal in file names but is the image2 pattern character.
        Check(FfmpegArgs.EscapePattern("50%_") == "50%%_", "percent escaped in sequence patterns");
    }
}
