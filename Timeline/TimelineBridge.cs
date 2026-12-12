using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HSVideoExport.Core;

namespace HSVideoExport.Timeline
{
    /// <summary>Read-only reflection view of the Timeline plugin (no compile-time reference). Never writes Timeline state except Play().</summary>
    internal static class TimelineBridge
    {
        private const BindingFlags Inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags Stat = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        public static bool Present;
        private static bool _tried;
        private static FieldInfo _self, _playbackTime, _duration, _isPlaying, _audioTracks, _audioEmbedded, _previewEnabled, _previewStart, _previewEnd;
        private static MethodInfo _play;
        private static PropertyInfo _audioFolder;

        public static bool Init()
        {
            if (_tried) return Present;
            _tried = true;
            try
            {
                Type t = Type.GetType("Timeline.Timeline, Timeline");
                if (ReferenceEquals(t, null)) return false;
                _self = t.GetField("_self", Stat);
                _playbackTime = t.GetField("_playbackTime", Inst);
                _duration = t.GetField("_duration", Inst);
                _isPlaying = t.GetField("_isPlaying", Inst);
                _audioTracks = t.GetField("_audioTracks", Inst);
                _audioEmbedded = t.GetField("_audioEmbedded", Inst);
                _previewEnabled = t.GetField("_previewEnabled", Inst);
                _previewStart = t.GetField("_previewStart", Inst);
                _previewEnd = t.GetField("_previewEnd", Inst);
                _audioFolder = t.GetProperty("AudioFolder", Stat);
                _play = t.GetMethod("Play", BindingFlags.Static | BindingFlags.Public, null, Type.EmptyTypes, null);
                Present = !ReferenceEquals(_self, null) && !ReferenceEquals(_playbackTime, null) && !ReferenceEquals(_duration, null);
                Log.Info("timeline", Present ? "found" + (ReferenceEquals(_audioTracks, null) ? " (no audio support)" : "") : "fields missing");
            }
            catch (Exception e) { Log.Error("timeline", e.ToString()); Present = false; }
            return Present;
        }

        private static object Self { get { return Present ? _self.GetValue(null) : null; } }

        private static float F(FieldInfo f, float def)
        {
            object s = Self;
            return s == null || ReferenceEquals(f, null) ? def : (float)f.GetValue(s);
        }

        public static bool Available { get { return Self != null; } }
        public static float PlaybackTime { get { return F(_playbackTime, 0f); } }
        public static float Duration { get { return F(_duration, 0f); } }
        public static bool IsPlaying { get { object s = Self; return s != null && !ReferenceEquals(_isPlaying, null) && (bool)_isPlaying.GetValue(s); } }

        public static bool PreviewActive
        {
            get
            {
                object s = Self;
                if (s == null || ReferenceEquals(_previewEnabled, null) || ReferenceEquals(_previewStart, null) || ReferenceEquals(_previewEnd, null)) return false;
                return (bool)_previewEnabled.GetValue(s) && F(_previewEnd, 0f) > F(_previewStart, 0f);
            }
        }

        /// <summary>Length of one loop as it plays: the preview range when it is on, else the whole timeline.</summary>
        public static float LoopLength { get { return PreviewActive ? F(_previewEnd, 0f) - F(_previewStart, 0f) : Duration; } }

        public static void Play()
        {
            if (Self != null && !ReferenceEquals(_play, null)) _play.Invoke(null, null);
        }

        public static string AudioFolder
        {
            get
            {
                try { if (!ReferenceEquals(_audioFolder, null)) return (string)_audioFolder.GetValue(null, null); }
                catch (Exception) { }
                return Path.Combine(Path.Combine(Ffmpeg.Paths.GameDir, "UserData"), "audio");
            }
        }

        private static readonly Dictionary<string, FieldInfo> _fieldCache = new Dictionary<string, FieldInfo>();

        private static object Get(object o, string name)
        {
            string key = o.GetType().FullName + "." + name;
            FieldInfo f;
            if (!_fieldCache.TryGetValue(key, out f))
                _fieldCache[key] = f = o.GetType().GetField(name, Inst);
            return ReferenceEquals(f, null) ? null : f.GetValue(o);
        }

        private static float GetF(object o, string name, float def) { object v = Get(o, name); return v is float ? (float)v : def; }

        /// <summary>Copies the audio tracks into plain classes (the recording can't be changed by later edits).</summary>
        public static List<MixTrack> SnapshotTracks(out Dictionary<string, byte[]> embedded)
        {
            List<MixTrack> list = new List<MixTrack>();
            embedded = new Dictionary<string, byte[]>();
            object s = Self;
            if (s == null || ReferenceEquals(_audioTracks, null)) return list;
            IEnumerable tracks = _audioTracks.GetValue(s) as IEnumerable;
            if (tracks == null) return list;
            foreach (object t in tracks)
            {
                MixTrack mt = new MixTrack { Volume = GetF(t, "Volume", 1f), Mute = Get(t, "Mute") is bool && (bool)Get(t, "Mute") };
                IEnumerable clips = Get(t, "Clips") as IEnumerable;
                if (clips != null)
                    foreach (object c in clips)
                        mt.Clips.Add(new MixClip
                        {
                            File = Get(c, "File") as string ?? "",
                            EmbedHash = Get(c, "EmbedHash") as string,
                            Start = GetF(c, "Start", 0f),
                            Offset = GetF(c, "Offset", 0f),
                            Length = GetF(c, "Length", 0f),
                            Volume = GetF(c, "Volume", 1f),
                            FadeIn = GetF(c, "FadeIn", 0f),
                            FadeOut = GetF(c, "FadeOut", 0f)
                        });
                list.Add(mt);
            }
            if (!ReferenceEquals(_audioEmbedded, null))
            {
                IDictionary d = _audioEmbedded.GetValue(s) as IDictionary;
                if (d != null)
                    foreach (DictionaryEntry e in d)
                        if (e.Key is string && e.Value is byte[]) embedded[(string)e.Key] = (byte[])e.Value;
            }
            return list;
        }

        /// <summary>Track and clip counts for the window's Sound card (cheap; call on change / ~1 s, not every frame).</summary>
        public static void Count(out int tracks, out int clips)
        {
            tracks = clips = 0;
            object s = Self;
            if (s == null || ReferenceEquals(_audioTracks, null)) return;
            IEnumerable ts = _audioTracks.GetValue(s) as IEnumerable;
            if (ts == null) return;
            foreach (object t in ts)
            {
                tracks++;
                ICollection cs = Get(t, "Clips") as ICollection;
                if (cs != null) clips += cs.Count;
            }
        }
    }
}
