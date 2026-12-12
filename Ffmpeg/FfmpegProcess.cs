using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace HSVideoExport.Ffmpeg
{
    /// <summary>One ffmpeg run: stdin optional, stdout either -progress text or raw bytes, stderr kept (last lines).</summary>
    internal sealed class FfmpegProcess : IDisposable
    {
        private Process _p;
        private Thread _outThread, _errThread;
        private readonly List<string> _errLines = new List<string>();
        private MemoryStream _stdoutBytes;

        public Stream Stdin;
        public volatile int ProgressFrame;

        public static FfmpegProcess Start(string exe, string args, bool stdinPipe, bool stdoutBinary)
        {
            Log.Info("ffmpeg", "\"" + exe + "\" " + args);
            FfmpegProcess f = new FfmpegProcess();
            f._p = new Process
            {
                StartInfo = new ProcessStartInfo(exe, args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = stdinPipe,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WorkingDirectory = Paths.DataDir
                }
            };
            Directory.CreateDirectory(Paths.DataDir);
            f._p.Start();
            if (stdinPipe) f.Stdin = f._p.StandardInput.BaseStream;
            if (stdoutBinary)
            {
                f._stdoutBytes = new MemoryStream();
                f._outThread = new Thread(f.ReadBinary) { IsBackground = true };
            }
            else f._outThread = new Thread(f.ReadProgress) { IsBackground = true };
            f._errThread = new Thread(f.ReadErr) { IsBackground = true };
            f._outThread.Start();
            f._errThread.Start();
            return f;
        }

        private void ReadBinary()
        {
            try
            {
                Stream s = _p.StandardOutput.BaseStream;
                byte[] buf = new byte[1 << 16];
                int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0) _stdoutBytes.Write(buf, 0, n);
            }
            catch (Exception) { }
        }

        private void ReadProgress()
        {
            try
            {
                string line;
                while ((line = _p.StandardOutput.ReadLine()) != null)
                {
                    int v;
                    if (line.StartsWith("frame=") && int.TryParse(line.Substring(6).Trim(), out v)) ProgressFrame = v;
                }
            }
            catch (Exception) { }
        }

        private void ReadErr()
        {
            try
            {
                string line;
                while ((line = _p.StandardError.ReadLine()) != null)
                    lock (_errLines)
                    {
                        _errLines.Add(line);
                        if (_errLines.Count > 20) _errLines.RemoveAt(0);
                    }
            }
            catch (Exception) { }
        }

        public bool HasExited { get { try { return _p.HasExited; } catch (Exception) { return true; } } }

        public int ExitCode { get { try { return _p.ExitCode; } catch (Exception) { return -1; } } }

        public string LastErrorLines { get { lock (_errLines) return string.Join("\n", _errLines.ToArray()); } }

        /// <summary>Waits for exit and the reader threads (call off the main thread for long runs).</summary>
        public void WaitForExit()
        {
            _p.WaitForExit();
            _outThread.Join();
            _errThread.Join();
        }

        public byte[] StdoutBytes() { return _stdoutBytes != null ? _stdoutBytes.ToArray() : new byte[0]; }

        public void Kill()
        {
            try { if (!_p.HasExited) _p.Kill(); } catch (Exception) { }
        }

        public void Dispose()
        {
            Kill();
            try { _p.Close(); } catch (Exception) { }
        }

        /// <summary>Runs to completion on the calling thread; returns the exit code (-1 if it could not start).</summary>
        public static int Run(string exe, string args, out string errors)
        {
            try
            {
                using (FfmpegProcess f = Start(exe, args, false, false))
                {
                    f.WaitForExit();
                    errors = f.LastErrorLines;
                    return f.ExitCode;
                }
            }
            catch (Exception e) { errors = e.Message; return -1; }
        }
    }
}
