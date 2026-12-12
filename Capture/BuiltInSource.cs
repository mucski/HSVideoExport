using System;
using System.Runtime.InteropServices;
using HSUIKit;
using HSVideoExport.Core;
using UnityEngine;

namespace HSVideoExport.Capture
{
    /// <summary>
    /// Renders the main camera (Normal), reads its own target texture (Immediate) or copies the game window from the
    /// screen (Win32, includes UI). Transparent renders the camera twice on white and black and derives alpha from
    /// the difference (the method the old exporter used for PlayShot).
    /// </summary>
    internal sealed class BuiltInSource : ICaptureSource
    {
        private static readonly string[] ModeNames = { "Normal", "Immediate", "Win32" };
        private float _scale = 1f;
        private int _mode;
        private bool _transparent;

        private Texture2D _tex, _texBlack;
        private RenderTexture _immediateRt, _cachedTarget;
        private byte[] _rgba;
        private int _w, _h;
        public Action SetUiHidden; // Win32 hides the exporter window while capturing
        public Action SetUiShown;

        public string Name { get { return "Built-in"; } }
        public bool Init() { return true; }

        private bool Win32 { get { return _mode == 2; } }
        public bool AlphaOn { get { return _transparent && !Win32; } }

        public Vector2 OutputSize
        {
            get
            {
                int w, h;
                if (Win32) { Native.ClientSize(out w, out h); }
                else { w = Mathf.RoundToInt(Screen.width * _scale); h = Mathf.RoundToInt(Screen.height * _scale); }
                return new Vector2(w & ~1, h & ~1);
            }
        }

        public void BeginRecording()
        {
            Vector2 s = OutputSize;
            _w = (int)s.x; _h = (int)s.y;
            Camera cam = Camera.main;
            if (Win32) { Native.Begin(_w, _h); if (SetUiHidden != null) SetUiHidden(); return; }
            _tex = new Texture2D(_w, _h, TextureFormat.RGB24, false, false);
            if (AlphaOn)
            {
                _texBlack = new Texture2D(_w, _h, TextureFormat.RGB24, false, false);
                _rgba = new byte[_w * _h * 4];
            }
            else if (_mode == 1 && cam != null)
            {
                _cachedTarget = cam.targetTexture;
                _immediateRt = RenderTexture.GetTemporary(_w, _h, 24, RenderTextureFormat.ARGB32);
                cam.targetTexture = _immediateRt;
            }
        }

        private static void RenderInto(Camera cam, Texture2D tex, int w, int h)
        {
            RenderTexture prevTarget = cam.targetTexture;
            RenderTexture rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture prevActive = RenderTexture.active;
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
            RenderTexture.active = prevActive;
            cam.targetTexture = prevTarget;
            RenderTexture.ReleaseTemporary(rt);
        }

        public bool Capture(ref CapturedFrame f)
        {
            f.Width = _w; f.Height = _h; f.BottomUp = true; f.Encoded = null;
            if (Win32)
            {
                f.Raw = Native.Grab(); f.RawLength = _w * _h * 4; f.RawPixFmt = "bgra";
                return f.Raw != null;
            }
            Camera cam = Camera.main;
            if (cam == null) return false;
            if (AlphaOn)
            {
                Color bg = cam.backgroundColor;
                CameraClearFlags flags = cam.clearFlags;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.white;
                RenderInto(cam, _tex, _w, _h);
                cam.backgroundColor = Color.black;
                RenderInto(cam, _texBlack, _w, _h);
                cam.backgroundColor = bg;
                cam.clearFlags = flags;
                Unmix(_tex.GetRawTextureData(), _texBlack.GetRawTextureData(), _rgba);
                f.Raw = _rgba; f.RawLength = _rgba.Length; f.RawPixFmt = "rgba";
                return true;
            }
            if (_mode == 1 && _immediateRt != null)
            {
                RenderTexture prev = RenderTexture.active;
                RenderTexture.active = _immediateRt;
                _tex.ReadPixels(new Rect(0, 0, _w, _h), 0, 0, false);
                RenderTexture.active = prev;
            }
            else RenderInto(cam, _tex, _w, _h);
            f.Raw = _tex.GetRawTextureData(); f.RawLength = _w * _h * 3; f.RawPixFmt = "rgb24";
            return true;
        }

        /// <summary>alpha = 1 - (white - black); colour = black / alpha (premultiplied on black -> straight).</summary>
        private static void Unmix(byte[] white, byte[] black, byte[] rgba)
        {
            int n = rgba.Length / 4;
            for (int i = 0, j = 0; i < n; i++, j += 3)
            {
                int diff = (white[j] - black[j] + white[j + 1] - black[j + 1] + white[j + 2] - black[j + 2]) / 3;
                int a = 255 - (diff < 0 ? 0 : (diff > 255 ? 255 : diff));
                int o = i * 4;
                if (a == 0) { rgba[o] = rgba[o + 1] = rgba[o + 2] = rgba[o + 3] = 0; continue; }
                int r = black[j] * 255 / a, g = black[j + 1] * 255 / a, b = black[j + 2] * 255 / a;
                rgba[o] = (byte)(r > 255 ? 255 : r);
                rgba[o + 1] = (byte)(g > 255 ? 255 : g);
                rgba[o + 2] = (byte)(b > 255 ? 255 : b);
                rgba[o + 3] = (byte)a;
            }
        }

        public void EndRecording()
        {
            if (Win32) { Native.End(); if (SetUiShown != null) SetUiShown(); return; }
            Camera cam = Camera.main;
            if (_immediateRt != null)
            {
                if (cam != null && cam.targetTexture == _immediateRt) cam.targetTexture = _cachedTarget;
                RenderTexture.ReleaseTemporary(_immediateRt);
                _immediateRt = null;
            }
            if (_tex != null) UnityEngine.Object.Destroy(_tex);
            if (_texBlack != null) UnityEngine.Object.Destroy(_texBlack);
            _tex = _texBlack = null;
            _rgba = null;
        }

        public void BuildSettingsUI(Transform parent, VoidHandler onChanged)
        {
            KitSlider s = KitSlider.Create(parent, "Size multiplier", 1f, 4f, _scale, false, v => { _scale = v; onChanged(); });
            s.Format = "0.00";
            s.Suffix = "×";
            KitSegmented.Create(parent, ModeNames, _mode, i => { _mode = i; onChanged(); });
            KitSwitch.Create(parent, "Transparent background (Normal / Immediate)", _transparent, v => { _transparent = v; onChanged(); });
            KitLayout.Label(parent, "Normal renders the scene camera only. Immediate reads the camera's own image (keeps its screen effects). Win32 copies the game window, UI included.", TextRole.Small);
        }

        public void Load(KeyValueConfig c)
        {
            _scale = Mathf.Clamp(c.GetFloat("builtin.scale", 1f), 1f, 4f);
            _mode = Mathf.Clamp(c.GetInt("builtin.mode", 0), 0, 2);
            _transparent = c.GetBool("builtin.transparent", false);
        }

        public void Save(KeyValueConfig c)
        {
            c.Set("builtin.scale", _scale);
            c.Set("builtin.mode", _mode);
            c.Set("builtin.transparent", _transparent);
        }

        /// <summary>GDI screen copy of the game window's client area into a reused bottom-up BGRA buffer.</summary>
        private static class Native
        {
            [StructLayout(LayoutKind.Sequential)] private struct RECT { public int left, top, right, bottom; }
            [StructLayout(LayoutKind.Sequential)] private struct POINT { public int x, y; }
            [StructLayout(LayoutKind.Sequential)]
            private struct BITMAPINFOHEADER
            {
                public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
            }

            [DllImport("user32.dll")] private static extern IntPtr GetActiveWindow();
            [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hWnd, out RECT r);
            [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hWnd, ref POINT p);
            [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
            [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr dc);
            [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
            [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
            [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
            [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
            [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);
            [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);

            private static IntPtr _hwnd, _memDc, _bmp, _old, _bits;
            private static int _w, _h;
            private static byte[] _buf;

            private static IntPtr Window()
            {
                IntPtr h = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
                return h != IntPtr.Zero ? h : GetActiveWindow();
            }

            public static void ClientSize(out int w, out int h)
            {
                RECT r;
                if (!GetClientRect(Window(), out r)) { w = Screen.width; h = Screen.height; return; }
                w = r.right - r.left; h = r.bottom - r.top;
            }

            public static void Begin(int w, int h)
            {
                _hwnd = Window(); _w = w; _h = h;
                IntPtr screen = GetDC(IntPtr.Zero);
                _memDc = CreateCompatibleDC(screen);
                BITMAPINFOHEADER bi = new BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = h, biPlanes = 1, biBitCount = 32 };
                _bmp = CreateDIBSection(screen, ref bi, 0, out _bits, IntPtr.Zero, 0);
                _old = SelectObject(_memDc, _bmp);
                ReleaseDC(IntPtr.Zero, screen);
                _buf = new byte[w * h * 4];
            }

            public static byte[] Grab()
            {
                if (_bits == IntPtr.Zero) return null;
                POINT p = new POINT();
                ClientToScreen(_hwnd, ref p);
                IntPtr screen = GetDC(IntPtr.Zero);
                BitBlt(_memDc, 0, 0, _w, _h, screen, p.x, p.y, 0x00CC0020);
                ReleaseDC(IntPtr.Zero, screen);
                Marshal.Copy(_bits, _buf, 0, _buf.Length);
                return _buf;
            }

            public static void End()
            {
                if (_memDc != IntPtr.Zero) { SelectObject(_memDc, _old); DeleteDC(_memDc); }
                if (_bmp != IntPtr.Zero) DeleteObject(_bmp);
                _memDc = _bmp = _bits = IntPtr.Zero;
                _buf = null;
            }
        }
    }
}
