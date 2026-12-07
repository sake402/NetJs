//using NetJs;
//using System;
//using System.IO;
//using System.Text;
//using System.Text.Json.Nodes;
//using System.Threading;
//using System.Threading.Tasks;

//namespace System.Text.Json
//{
//    public static partial class JsonSerializerNative
//    {
//        public static object Convert(object obj, Type type)
//        {
//            return HydrateValue(obj, type)!;
//        }

//        static object? Convert(string json, Type type)
//        {
//            var obj = DeserializeImpl(json);
//            if (obj == null) return null;
//            return HydrateValue(obj, type);
//        }

//        static T Convert<T>(string json, Type? type = null)
//        {
//            return (T)Convert(json, type ?? typeof(T))!;
//        }

//        static T Convert<T>(object obj, Type? type = null)
//        {
//            return (T)Convert(obj, type ?? typeof(T))!;
//        }

//        static async Task<string> AsStringAsync(Stream utf8Json, CancellationToken cancellationToken)
//        {
//            var array = NetJs.Script.NewArray<byte>((int)utf8Json.Length);
//            Array.AddMetadata(array, typeof(byte));
//            await utf8Json.ReadAsync(array, 0, (int)utf8Json.Length, cancellationToken);
//            return Encoding.UTF8.GetString(array);
//        }

//        static string AsString(Stream utf8Json)
//        {
//            var array = NetJs.Script.NewArray<byte>((int)utf8Json.Length);
//            Array.AddMetadata(array, typeof(byte));
//            utf8Json.Read(array, 0, (int)utf8Json.Length);
//            return Encoding.UTF8.GetString(array);
//        }

//        static string AsString(ReadOnlySpan<byte> span)
//        {
//            return Encoding.UTF8.GetString(span.ToArray());
//        }

//        static string AsString(ReadOnlySpan<char> span)
//        {
//            int len = span.Length;
//            if (len == 0) return string.Empty;

//            if (len == 1)
//            {
//                return Script.Write<string>("String.fromCharCode({0})", span[0]);
//            }

//            var arr = span.ToArray();
//            var start = 0;
//            var end = start + span.Length;
//            var chunks = NetJs.Script.NewArray<string>();
//            for (var i = start; i < end; i += 32768)
//            {
//                var sliceEnd = Math.Min(i + 32768, end);
//                chunks.push(String.NativeFromCharCode(arr.slice(i, sliceEnd)));
//            }
//            return chunks.join("");
//        }

//        static string AsString(JsonDocument document)
//        {
//            return document.RootElement.GetRawText();
//        }

//        static string AsString(JsonElement element)
//        {
//            return element.GetRawText();
//        }

//        static string AsString(JsonNode node)
//        {
//            return node.ToJsonString();
//        }

//        static string SerializeToString(object? o, Type? type = null)
//        {
//            return SerializeImpl(PrepareForSerialize(o));
//        }

//        static void SerializeToStream(object? o, Stream utf8Json, Type? type = null)
//        {
//            var str = SerializeImpl(PrepareForSerialize(o));
//            var bytes = Encoding.UTF8.GetBytes(str);
//            utf8Json.Write(bytes, 0, bytes.Length);
//        }

//        static async Task SerializeToStreamAsync(object? o, Stream utf8Json, Type? type = null, CancellationToken cancellationToken = default)
//        {
//            var str = SerializeImpl(PrepareForSerialize(o));
//            var bytes = Encoding.UTF8.GetBytes(str);
//            await utf8Json.WriteAsync(bytes, 0, bytes.Length, cancellationToken);
//        }

//        static byte[] SerializeToBytes(object? o, Type? type = null)
//        {
//            var str = SerializeImpl(PrepareForSerialize(o));
//            return Encoding.UTF8.GetBytes(str);
//        }
//    }
//}
