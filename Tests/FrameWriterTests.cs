using System;
using System.IO;
using System.Threading;
using HSVideoExport.Core;

internal static partial class Program
{
    private sealed class FailingStream : MemoryStream
    {
        private int _left;
        public FailingStream(int okWrites) { _left = okWrites; }
        public override void Write(byte[] buffer, int offset, int count)
        {
            if (_left-- <= 0) throw new IOException("pipe closed");
            base.Write(buffer, offset, count);
        }
    }

    private sealed class GateStream : MemoryStream
    {
        public readonly ManualResetEvent Gate = new ManualResetEvent(false);
        public int Writes;
        public override void Write(byte[] buffer, int offset, int count) { Gate.WaitOne(); Writes++; base.Write(buffer, offset, count); }
    }

    private static void TestFrameWriter()
    {
        // All frames arrive in order.
        var ms = new MemoryStream();
        var w = new FrameWriter(ms, 2);
        for (int i = 0; i < 10; i++) { byte[] b = w.Rent(3); b[0] = (byte)i; b[1] = 1; b[2] = 2; w.Enqueue(b, 3); }
        w.Finish();
        byte[] all = ms.ToArray();
        Check(all.Length == 30 && all[27] == 9 && !w.Failed, "frames written in order");

        // WriterUnblocksOnProcessExit: the pipe dies after 2 writes; producers must never block forever.
        var fw = new FrameWriter(new FailingStream(2), 2);
        bool finished = false;
        var t = new Thread(() =>
        {
            for (int i = 0; i < 20; i++) { byte[] b = fw.Rent(16); fw.Enqueue(b, 16); }
            fw.Finish();
            finished = true;
        });
        t.Start();
        Check(t.Join(3000) && finished, "WriterUnblocksOnProcessExit");
        Check(fw.Failed && fw.Error.Contains("pipe closed"), "failure reported");

        // Back-pressure: with the consumer stuck, the producer waits after capacity buffers instead of dropping.
        var gs = new GateStream();
        var bw = new FrameWriter(gs, 2);
        int produced = 0;
        var p = new Thread(() => { for (int i = 0; i < 6; i++) { byte[] b = bw.Rent(4); bw.Enqueue(b, 4); produced++; } });
        p.Start();
        Thread.Sleep(300);
        Check(produced <= 3, "producer blocks when queue full (" + produced + ")");
        gs.Gate.Set();
        Check(p.Join(3000), "producer resumes");
        bw.Finish();
        Check(gs.Writes == 6, "no frame dropped");

        // Rent grows a buffer for a bigger frame.
        var gw = new FrameWriter(new MemoryStream(), 1);
        byte[] small = gw.Rent(4); gw.Enqueue(small, 4);
        Check(gw.Rent(100).Length >= 100, "rent grows");
        gw.Finish();
    }
}
