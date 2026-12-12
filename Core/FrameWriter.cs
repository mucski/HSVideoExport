using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace HSVideoExport.Core
{
    /// <summary>
    /// Feeds frames to ffmpeg's stdin on its own thread through a small bounded queue. The producer (main thread) waits
    /// when every buffer is in flight, so frames are never dropped; if the pipe breaks, every wait is released and
    /// Failed / Error tell the recorder to stop.
    /// </summary>
    internal sealed class FrameWriter : IDisposable
    {
        private struct Item { public byte[] Buf; public int Count; }

        private readonly Stream _out;
        private readonly object _lock = new object();
        private readonly Queue<byte[]> _free = new Queue<byte[]>();
        private readonly Queue<Item> _pending = new Queue<Item>();
        private readonly Thread _thread;
        private bool _finishing, _closed;

        public volatile bool Failed;
        public string Error = "";
        public long FramesWritten;

        private readonly int _stallMs;

        /// <summary>stallSeconds: if ffmpeg reads nothing for this long while the producer waits, give up (Failed).</summary>
        public FrameWriter(Stream stdin, int capacity = 4, float stallSeconds = 30f)
        {
            _out = stdin;
            _stallMs = Math.Max(1, (int)(stallSeconds * 1000f));
            for (int i = 0; i < Math.Max(1, capacity); i++) _free.Enqueue(null);
            _thread = new Thread(Run) { IsBackground = true, Name = "HSVideoExport frame writer" };
            _thread.Start();
        }

        /// <summary>A buffer of at least minBytes; waits while all buffers are queued.</summary>
        public byte[] Rent(int minBytes)
        {
            byte[] b;
            lock (_lock)
            {
                long seen = FramesWritten;
                DateTime since = DateTime.UtcNow;
                while (_free.Count == 0 && !Failed)
                {
                    Monitor.Wait(_lock, 250);
                    if (FramesWritten != seen) { seen = FramesWritten; since = DateTime.UtcNow; }
                    else if ((DateTime.UtcNow - since).TotalMilliseconds >= _stallMs)
                    {
                        Error = "ffmpeg stopped reading frames (stalled for " + (_stallMs / 1000) + " s)";
                        Failed = true;
                    }
                }
                b = _free.Count != 0 ? _free.Dequeue() : null;
            }
            return b == null || b.Length < minBytes ? new byte[minBytes] : b;
        }

        public void Enqueue(byte[] buf, int count)
        {
            lock (_lock)
            {
                if (Failed) _free.Enqueue(buf);
                else _pending.Enqueue(new Item { Buf = buf, Count = count });
                Monitor.PulseAll(_lock);
            }
        }

        private void Run()
        {
            while (true)
            {
                Item it;
                lock (_lock)
                {
                    while (_pending.Count == 0 && !_finishing) Monitor.Wait(_lock);
                    if (_pending.Count == 0) return;
                    it = _pending.Dequeue();
                }
                try
                {
                    _out.Write(it.Buf, 0, it.Count);
                    Interlocked.Increment(ref FramesWritten);
                }
                catch (Exception e)
                {
                    lock (_lock)
                    {
                        Error = e.Message;
                        Failed = true;
                        _free.Enqueue(it.Buf);
                        while (_pending.Count != 0) _free.Enqueue(_pending.Dequeue().Buf);
                        Monitor.PulseAll(_lock);
                    }
                    return;
                }
                lock (_lock)
                {
                    _free.Enqueue(it.Buf);
                    Monitor.PulseAll(_lock);
                }
            }
        }

        /// <summary>Writes what is queued, then closes stdin so ffmpeg finishes the file.</summary>
        public void Finish()
        {
            lock (_lock)
            {
                if (_closed) return;
                _finishing = true;
                Monitor.PulseAll(_lock);
            }
            _thread.Join();
            lock (_lock) _closed = true;
            try { _out.Flush(); } catch (Exception) { }
            try { _out.Close(); } catch (Exception) { }
        }

        public void Dispose() { Finish(); }
    }
}
