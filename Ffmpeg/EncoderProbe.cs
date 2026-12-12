using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using HSVideoExport.Core;

namespace HSVideoExport.Ffmpeg
{
    /// <summary>
    /// Which encoders really work here: software ones as ffmpeg lists them, hardware ones only after a 1 s test encode
    /// succeeds (ffmpeg lists NVENC/QSV/AMF even without the hardware). Cached by ffmpeg path + write time + GPU name.
    /// </summary>
    internal sealed class EncoderProbe
    {
        public static readonly EncoderProbe Instance = new EncoderProbe();

        public volatile bool Done, Running;
        public HashSet<string> Available = new HashSet<string>();
        public string FfmpegVersion = "";
        /// <summary>Bumped whenever Available changes, so the UI can rebuild its dropdown.</summary>
        public volatile int Revision;

        public void Start(string exe, KeyValueConfig cfg, string gpuName, bool force)
        {
            if (Running || exe == null) return;
            string key = exe + "|" + File.GetLastWriteTimeUtc(exe).Ticks + "|" + gpuName;
            if (!force && cfg.Get("probe.key", "") == key)
            {
                Available = new HashSet<string>(cfg.Get("probe.list", "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
                FfmpegVersion = cfg.Get("probe.version", "");
                Done = true;
                Revision++;
                return;
            }
            Running = true;
            Done = false;
            Thread t = new Thread(() => Probe(exe, cfg, key)) { IsBackground = true, Name = "HSVideoExport probe" };
            t.Start();
        }

        private static string RunText(string exe, string args)
        {
            Process p = new Process { StartInfo = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true } };
            p.Start();
            string err = "";
            Thread et = new Thread(() => { err = p.StandardError.ReadToEnd(); }) { IsBackground = true };
            et.Start();
            string o = "";
            Thread ot = new Thread(() => { o = p.StandardOutput.ReadToEnd(); }) { IsBackground = true };
            ot.Start();
            if (!p.WaitForExit(15000)) { try { p.Kill(); } catch (Exception) { } throw new TimeoutException("ffmpeg did not answer " + args); }
            ot.Join(2000); et.Join(2000);
            return o + err;
        }

        private static bool TestEncode(string exe, string name)
        {
            Process p = new Process { StartInfo = new ProcessStartInfo(exe, FfmpegArgs.ProbeEncode(name)) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true } };
            p.Start();
            Thread a = new Thread(() => { try { p.StandardOutput.ReadToEnd(); } catch (Exception) { } }) { IsBackground = true };
            Thread b = new Thread(() => { try { p.StandardError.ReadToEnd(); } catch (Exception) { } }) { IsBackground = true };
            a.Start(); b.Start();
            if (!p.WaitForExit(15000)) { try { p.Kill(); } catch (Exception) { } return false; }
            return p.ExitCode == 0;
        }

        private void Probe(string exe, KeyValueConfig cfg, string key)
        {
            HashSet<string> ok = new HashSet<string>();
            string version = "";
            bool failed = false;
            try
            {
                version = ProbeParse.Version(RunText(exe, "-hide_banner -version"));
                HashSet<string> listed = ProbeParse.Encoders(RunText(exe, "-hide_banner -encoders"));
                foreach (EncoderDef e in EncoderCatalog.All)
                {
                    if (!listed.Contains(e.FfmpegName) || ok.Contains(e.FfmpegName)) continue;
                    if (!e.Hardware || TestEncode(exe, e.FfmpegName)) ok.Add(e.FfmpegName);
                }
                foreach (string a in new[] { "libopus", "aac", "flac", "pcm_s16le" })
                    if (listed.Contains(a)) ok.Add(a);
                Log.Info("probe", "ffmpeg " + version + ": " + string.Join(",", new List<string>(ok).ToArray()));
            }
            catch (Exception e) { failed = true; Log.Error("probe", e.ToString()); }
            Available = ok;
            FfmpegVersion = version;
            if (!failed) // a failed probe is not cached, so the next start tries again
            {
                cfg.Set("probe.key", key);
                cfg.Set("probe.list", string.Join(",", new List<string>(ok).ToArray()));
                cfg.Set("probe.version", version);
                cfg.Save();
            }
            Done = true;
            Running = false;
            Revision++;
        }
    }
}
