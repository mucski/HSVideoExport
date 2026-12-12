using HSUIKit;
using HSVideoExport.Core;
using UnityEngine;

namespace HSVideoExport.Capture
{
    /// <summary>One captured frame: raw pixels (fast path, piped as rawvideo) or an encoded image (png / mjpeg).</summary>
    internal struct CapturedFrame
    {
        public byte[] Raw;
        public int RawLength;
        public int Width, Height;
        public bool BottomUp;
        public string RawPixFmt;
        public byte[] Encoded;
        public string EncodedCodec;
    }

    /// <summary>A way of grabbing frames. New capture plugins plug in here.</summary>
    internal interface ICaptureSource
    {
        string Name { get; }
        /// <summary>False when the backing plugin isn't installed; the source is then not listed.</summary>
        bool Init();
        Vector2 OutputSize { get; }
        /// <summary>The frames will carry real transparency.</summary>
        bool AlphaOn { get; }
        void BeginRecording();
        bool Capture(ref CapturedFrame frame);
        void EndRecording();
        void BuildSettingsUI(Transform parent, VoidHandler onChanged);
        void Load(KeyValueConfig c);
        void Save(KeyValueConfig c);
    }
}
