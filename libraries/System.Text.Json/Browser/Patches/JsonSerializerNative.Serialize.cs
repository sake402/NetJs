using System;
using System.IO;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;

namespace System.Text.Json
{
    public static partial class JsonSerializerNative
    {
        public static string Serialize<TValue>(TValue value, JsonSerializerOptions? options = null)
        {
            if (!UseNative) return JsonSerializer.Serialize(value, options);
            return SerializeImpl(Dehydrate(value, typeof(TValue)));
        }

        public static string Serialize(object? value, Type inputType, JsonSerializerOptions? options = null)
        {
            if (!UseNative) return JsonSerializer.Serialize(value, inputType, options);
            return SerializeImpl(Dehydrate(value, inputType));
        }

        public static string Serialize<TValue>(TValue value, JsonTypeInfo<TValue> jsonTypeInfo)
        {
            if (!UseNative) return JsonSerializer.Serialize(value, jsonTypeInfo);
            return SerializeImpl(Dehydrate(value, typeof(TValue)));
        }

        public static string Serialize(object? value, Type inputType, JsonSerializerContext context)
        {
            if (!UseNative) return JsonSerializer.Serialize(value, inputType, context);
            return SerializeImpl(Dehydrate(value, inputType));
        }

        public static byte[] SerializeToUtf8Bytes<TValue>(TValue value, JsonSerializerOptions? options = null)
        {
            if (!UseNative) return JsonSerializer.SerializeToUtf8Bytes(value, options);
            return EncodeUtf8Bytes(SerializeImpl(Dehydrate(value, typeof(TValue))));
        }

        public static byte[] SerializeToUtf8Bytes(object? value, Type inputType, JsonSerializerOptions? options = null)
        {
            if (!UseNative) return JsonSerializer.SerializeToUtf8Bytes(value, inputType, options);
            return EncodeUtf8Bytes(SerializeImpl(Dehydrate(value, inputType)));
        }

        public static byte[] SerializeToUtf8Bytes<TValue>(TValue value, JsonTypeInfo<TValue> jsonTypeInfo)
        {
            if (!UseNative) return JsonSerializer.SerializeToUtf8Bytes(value, jsonTypeInfo);
            return EncodeUtf8Bytes(SerializeImpl(Dehydrate(value, typeof(TValue))));
        }

        public static byte[] SerializeToUtf8Bytes(object? value, Type inputType, JsonSerializerContext context)
        {
            if (!UseNative) return JsonSerializer.SerializeToUtf8Bytes(value, inputType, context);
            return EncodeUtf8Bytes(SerializeImpl(Dehydrate(value, inputType)));
        }

        public static void Serialize<TValue>(Stream utf8Json, TValue value, JsonSerializerOptions? options = null)
        {
            if (!UseNative) { JsonSerializer.Serialize(utf8Json, value, options); return; }
            var bytes = EncodeUtf8Bytes(SerializeImpl(Dehydrate(value, typeof(TValue))));
            utf8Json.Write(bytes, 0, bytes.Length);
        }

        public static void Serialize(Stream utf8Json, object? value, Type inputType, JsonSerializerOptions? options = null)
        {
            if (!UseNative) { JsonSerializer.Serialize(utf8Json, value, inputType, options); return; }
            var bytes = EncodeUtf8Bytes(SerializeImpl(Dehydrate(value, inputType)));
            utf8Json.Write(bytes, 0, bytes.Length);
        }

        public static void Serialize<TValue>(Stream utf8Json, TValue value, JsonTypeInfo<TValue> jsonTypeInfo)
        {
            if (!UseNative) { JsonSerializer.Serialize(utf8Json, value, jsonTypeInfo); return; }
            var bytes = EncodeUtf8Bytes(SerializeImpl(Dehydrate(value, typeof(TValue))));
            utf8Json.Write(bytes, 0, bytes.Length);
        }

        public static void Serialize(Stream utf8Json, object? value, Type inputType, JsonSerializerContext context)
        {
            if (!UseNative) { JsonSerializer.Serialize(utf8Json, value, inputType, context); return; }
            var bytes = EncodeUtf8Bytes(SerializeImpl(Dehydrate(value, inputType)));
            utf8Json.Write(bytes, 0, bytes.Length);
        }

        public static Task SerializeAsync<TValue>(Stream utf8Json, TValue value, JsonSerializerOptions? options = null, CancellationToken cancellationToken = default)
        {
            if (!UseNative) return JsonSerializer.SerializeAsync(utf8Json, value, options, cancellationToken);
            var bytes = EncodeUtf8Bytes(SerializeImpl(Dehydrate(value, typeof(TValue))));
            utf8Json.Write(bytes, 0, bytes.Length);
            return Task.CompletedTask;
        }

        public static Task SerializeAsync(Stream utf8Json, object? value, Type inputType, JsonSerializerOptions? options = null, CancellationToken cancellationToken = default)
        {
            if (!UseNative) return JsonSerializer.SerializeAsync(utf8Json, value, inputType, options, cancellationToken);
            var bytes = EncodeUtf8Bytes(SerializeImpl(Dehydrate(value, inputType)));
            utf8Json.Write(bytes, 0, bytes.Length);
            return Task.CompletedTask;
        }

        public static Task SerializeAsync<TValue>(Stream utf8Json, TValue value, JsonTypeInfo<TValue> jsonTypeInfo, CancellationToken cancellationToken = default)
        {
            if (!UseNative) return JsonSerializer.SerializeAsync(utf8Json, value, jsonTypeInfo, cancellationToken);
            var bytes = EncodeUtf8Bytes(SerializeImpl(Dehydrate(value, typeof(TValue))));
            utf8Json.Write(bytes, 0, bytes.Length);
            return Task.CompletedTask;
        }

        public static Task SerializeAsync(Stream utf8Json, object? value, Type inputType, JsonSerializerContext context, CancellationToken cancellationToken = default)
        {
            if (!UseNative) return JsonSerializer.SerializeAsync(utf8Json, value, inputType, context, cancellationToken);
            var bytes = EncodeUtf8Bytes(SerializeImpl(Dehydrate(value, inputType)));
            utf8Json.Write(bytes, 0, bytes.Length);
            return Task.CompletedTask;
        }

        public static JsonDocument SerializeToDocument<TValue>(TValue value, JsonSerializerOptions? options = null)
            => JsonDocument.Parse(Serialize(value, options));

        public static JsonDocument SerializeToDocument(object? value, Type inputType, JsonSerializerOptions? options = null)
            => JsonDocument.Parse(Serialize(value, inputType, options));

        public static JsonElement SerializeToElement<TValue>(TValue value, JsonSerializerOptions? options = null)
            => SerializeToDocument(value, options).RootElement.Clone();

        public static JsonElement SerializeToElement(object? value, Type inputType, JsonSerializerOptions? options = null)
            => SerializeToDocument(value, inputType, options).RootElement.Clone();

        public static JsonNode? SerializeToNode<TValue>(TValue value, JsonSerializerOptions? options = null)
            => JsonNode.Parse(Serialize(value, options));

        public static JsonNode? SerializeToNode(object? value, Type inputType, JsonSerializerOptions? options = null)
            => JsonNode.Parse(Serialize(value, inputType, options));
    }
}
