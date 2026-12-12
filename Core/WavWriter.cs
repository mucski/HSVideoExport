using System.IO;

namespace HSVideoExport.Core
{
    internal static class WavWriter
    {
        /// <summary>32-bit IEEE float stereo WAV (format tag 3, with the fact chunk non-PCM files need).</summary>
        public static void WriteFloatStereo(string path, float[] interleaved, int rate)
        {
            int dataBytes = interleaved.Length * 4;
            using (BinaryWriter w = new BinaryWriter(File.Create(path)))
            {
                w.Write(new[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' });
                w.Write(4 + 26 + 12 + 8 + dataBytes);
                w.Write(new[] { (byte)'W', (byte)'A', (byte)'V', (byte)'E' });
                w.Write(new[] { (byte)'f', (byte)'m', (byte)'t', (byte)' ' });
                w.Write(18);
                w.Write((short)3);
                w.Write((short)2);
                w.Write(rate);
                w.Write(rate * 8);
                w.Write((short)8);
                w.Write((short)32);
                w.Write((short)0);
                w.Write(new[] { (byte)'f', (byte)'a', (byte)'c', (byte)'t' });
                w.Write(4);
                w.Write(interleaved.Length / 2);
                w.Write(new[] { (byte)'d', (byte)'a', (byte)'t', (byte)'a' });
                w.Write(dataBytes);
                byte[] buf = new byte[65536];
                int pos = 0;
                while (pos < interleaved.Length)
                {
                    int count = System.Math.Min(buf.Length / 4, interleaved.Length - pos);
                    System.Buffer.BlockCopy(interleaved, pos * 4, buf, 0, count * 4);
                    w.Write(buf, 0, count * 4);
                    pos += count;
                }
            }
        }
    }
}
