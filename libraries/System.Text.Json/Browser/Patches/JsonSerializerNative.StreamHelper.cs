using NetJs;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Window;

namespace System.Text.Json
{
    public static partial class JsonSerializerNative
    {
        private static readonly Window.TextDecoder _utf8Decoder = new("utf-8");
        private static readonly Window.TextEncoder _utf8Encoder = new();

        private static string DecodeUtf8Bytes(byte[] buffer, int offset, int count)
        {
            if (count == 0) return string.Empty;

            var uint8 = new Uint8Array(buffer.As<Array>());
            if (offset != 0 || count != buffer.Length)
            {
                uint8 = uint8.subarray(offset, offset + count);
            }

            return _utf8Decoder.decode(uint8);
        }

        private static byte[] EncodeUtf8Bytes(string json)
        {
            if (json.Length == 0) return Array.Empty<byte>();
            var encoded = _utf8Encoder.encode(json);
            return Array.from(encoded).As<byte[]>();
        }

        private static string ReadStreamAsString(Stream stream)
        {
            if (stream is MemoryStream ms && ms.TryGetBuffer(out var segment))
            {
                int pos = (int)ms.Position;
                int remaining = segment.Count - pos;
                ms.Position = segment.Count;
                return DecodeUtf8Bytes(segment.Array!, segment.Offset + pos, remaining);
            }

            if (stream.CanSeek)
            {
                int remaining = (int)(stream.Length - stream.Position);
                if (remaining <= 0) return string.Empty;

                var buffer = new byte[remaining];
                int totalRead = 0;
                while (totalRead < remaining)
                {
                    int read = stream.Read(buffer, totalRead, remaining - totalRead);
                    if (read == 0) break;
                    totalRead += read;
                }
                return DecodeUtf8Bytes(buffer, 0, totalRead);
            }

            using var tempMs = new MemoryStream();
            stream.CopyTo(tempMs);
            if (tempMs.TryGetBuffer(out var copied))
            {
                return DecodeUtf8Bytes(copied.Array!, copied.Offset, copied.Count);
            }

            var arr = tempMs.ToArray();
            return DecodeUtf8Bytes(arr, 0, arr.Length);
        }

        private static async Task<string> ReadStreamAsStringAsync(Stream stream, CancellationToken cancellationToken = default)
        {
            if (stream is MemoryStream ms && ms.TryGetBuffer(out var segment))
            {
                int pos = (int)ms.Position;
                int remaining = segment.Count - pos;
                ms.Position = segment.Count;
                return DecodeUtf8Bytes(segment.Array!, segment.Offset + pos, remaining);
            }

            if (stream.CanSeek)
            {
                int remaining = (int)(stream.Length - stream.Position);
                if (remaining <= 0) return string.Empty;

                var buffer = new byte[remaining];
                int totalRead = 0;
                while (totalRead < remaining)
                {
                    int read = await stream.ReadAsync(buffer, totalRead, remaining - totalRead, cancellationToken);
                    if (read == 0) break;
                    totalRead += read;
                }
                return DecodeUtf8Bytes(buffer, 0, totalRead);
            }

            using var tempMs = new MemoryStream();
            await stream.CopyToAsync(tempMs, cancellationToken);
            if (tempMs.TryGetBuffer(out var copied))
            {
                return DecodeUtf8Bytes(copied.Array!, copied.Offset, copied.Count);
            }

            var arr = tempMs.ToArray();
            return DecodeUtf8Bytes(arr, 0, arr.Length);
        }

        private static string ReadSpanAsString(ReadOnlySpan<byte> utf8Json)
        {
            if (utf8Json.IsEmpty) return string.Empty;
            var arr = utf8Json.ToArray();
            return DecodeUtf8Bytes(arr, 0, arr.Length);
        }
    }
}
