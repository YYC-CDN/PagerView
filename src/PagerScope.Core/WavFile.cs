// Produced by MrBungle
// 2026-12-10

namespace PagerScope.Core;

// Minimal WAV reader/writer: PCM 8/16/24/32-bit or 32-bit float, any channel count (the first channel is used).
public static class WavFile
{
    public static float[] Read(string path, out int sampleRate)
    {
        using var br = new BinaryReader(File.OpenRead(path));
        if (new string(br.ReadChars(4)) != "RIFF")
        {
            throw new InvalidDataException("Not a RIFF/WAV file");
        }
        br.ReadInt32();
        if (new string(br.ReadChars(4)) != "WAVE")
        {
            throw new InvalidDataException("Not a WAVE file");
        }
        int format = 0;
        int channels = 1;
        int bits = 16;
        sampleRate = 0;
        while (br.BaseStream.Position + 8 <= br.BaseStream.Length)
        {
            string id = new string(br.ReadChars(4));
            int size = br.ReadInt32();
            if (id == "fmt ")
            {
                format = br.ReadInt16();
                channels = br.ReadInt16();
                sampleRate = br.ReadInt32();
                br.ReadInt32();
                br.ReadInt16();
                bits = br.ReadInt16();
                br.BaseStream.Seek(size - 16, SeekOrigin.Current);
                if (format == 0xFFFE)
                {
                    format = bits == 32 ? 3 : 1; // WAVE_FORMAT_EXTENSIBLE: assume PCM, or float at 32 bits
                }
            }
            else if (id == "data")
            {
                long available = br.BaseStream.Length - br.BaseStream.Position;
                if (size <= 0 || size > available)
                {
                    size = (int)available;
                }
                byte[] data = br.ReadBytes(size);
                return Convert(data, format, channels, bits);
            }
            else
            {
                br.BaseStream.Seek(size + (size & 1), SeekOrigin.Current);
            }
        }
        throw new InvalidDataException("No data chunk");
    }

    private static float[] Convert(byte[] data, int format, int channels, int bits)
    {
        int bytes = bits / 8;
        int frame = bytes * channels;
        int n = data.Length / frame;
        var result = new float[n];
        for (int i = 0; i < n; i++)
        {
            int o = i * frame;
            result[i] = (format, bits) switch
            {
                (3, 32) => BitConverter.ToSingle(data, o),
                (1, 8) => (data[o] - 128) / 128f,
                (1, 16) => BitConverter.ToInt16(data, o) / 32768f,
                (1, 24) => ((data[o] << 8 | data[o + 1] << 16 | data[o + 2] << 24) >> 8) / 8388608f,
                (1, 32) => BitConverter.ToInt32(data, o) / 2147483648f,
                _ => throw new InvalidDataException($"Unsupported WAV format {format}, {bits} bits")
            };
        }
        return result;
    }

    public static void Write16(string path, ReadOnlySpan<float> samples, int sampleRate)
    {
        using var bw = new BinaryWriter(File.Create(path));
        int dataBytes = samples.Length * 2;
        bw.Write("RIFF"u8.ToArray());
        bw.Write(36 + dataBytes);
        bw.Write("WAVE"u8.ToArray());
        bw.Write("fmt "u8.ToArray());
        bw.Write(16);
        bw.Write((short)1);
        bw.Write((short)1);
        bw.Write(sampleRate);
        bw.Write(sampleRate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write("data"u8.ToArray());
        bw.Write(dataBytes);
        foreach (float s in samples)
        {
            bw.Write((short)Math.Clamp(Math.Round(s * 32767), -32768, 32767));
        }
    }
}
