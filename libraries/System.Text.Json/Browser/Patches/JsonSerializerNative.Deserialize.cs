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
        public static TValue? Deserialize<TValue>(string json, JsonSerializerOptions? options = null)
        {
            if (!UseNative) return JsonSerializer.Deserialize<TValue>(json, options);
            var raw = DeserializeImpl(json);
            return (TValue?)Hydrate(raw, typeof(TValue));
        }

        public static object? Deserialize(string json, Type returnType, JsonSerializerOptions? options = null)
        {
            if (!UseNative) return JsonSerializer.Deserialize(json, returnType, options);
            var raw = DeserializeImpl(json);
            return Hydrate(raw, returnType);
        }

        public static TValue? Deserialize<TValue>(string json, JsonTypeInfo<TValue> jsonTypeInfo)
        {
            if (!UseNative) return JsonSerializer.Deserialize(json, jsonTypeInfo);
            var raw = DeserializeImpl(json);
            return (TValue?)Hydrate(raw, typeof(TValue));
        }

        public static object? Deserialize(string json, Type returnType, JsonSerializerContext context)
        {
            if (!UseNative) return JsonSerializer.Deserialize(json, returnType, context);
            var raw = DeserializeImpl(json);
            return Hydrate(raw, returnType);
        }

        public static TValue? Deserialize<TValue>(ReadOnlySpan<char> json, JsonSerializerOptions? options = null)
        {
            if (!UseNative) return JsonSerializer.Deserialize<TValue>(json, options);
            var raw = DeserializeImpl(json.ToString());
            return (TValue?)Hydrate(raw, typeof(TValue));
        }

        public static object? Deserialize(ReadOnlySpan<char> json, Type returnType, JsonSerializerOptions? options = null)
        {
            if (!UseNative) return JsonSerializer.Deserialize(json, returnType, options);
            var raw = DeserializeImpl(json.ToString());
            return Hydrate(raw, returnType);
        }

        public static TValue? Deserialize<TValue>(ReadOnlySpan<byte> utf8Json, JsonSerializerOptions? options = null)
        {
            if (!UseNative) return JsonSerializer.Deserialize<TValue>(utf8Json, options);
            var raw = DeserializeImpl(ReadSpanAsString(utf8Json));
            return (TValue?)Hydrate(raw, typeof(TValue));
        }

        public static object? Deserialize(ReadOnlySpan<byte> utf8Json, Type returnType, JsonSerializerOptions? options = null)
        {
            if (!UseNative) return JsonSerializer.Deserialize(utf8Json, returnType, options);
            var raw = DeserializeImpl(ReadSpanAsString(utf8Json));
            return Hydrate(raw, returnType);
        }

        public static TValue? Deserialize<TValue>(ReadOnlySpan<byte> utf8Json, JsonTypeInfo<TValue> jsonTypeInfo)
        {
            if (!UseNative) return JsonSerializer.Deserialize(utf8Json, jsonTypeInfo);
            var raw = DeserializeImpl(ReadSpanAsString(utf8Json));
            return (TValue?)Hydrate(raw, typeof(TValue));
        }

        public static object? Deserialize(ReadOnlySpan<byte> utf8Json, Type returnType, JsonSerializerContext context)
        {
            if (!UseNative) return JsonSerializer.Deserialize(utf8Json, returnType, context);
            var raw = DeserializeImpl(ReadSpanAsString(utf8Json));
            return Hydrate(raw, returnType);
        }

        public static TValue? Deserialize<TValue>(Stream utf8Json, JsonSerializerOptions? options = null)
        {
            if (!UseNative) return JsonSerializer.Deserialize<TValue>(utf8Json, options);
            var raw = DeserializeImpl(ReadStreamAsString(utf8Json));
            return (TValue?)Hydrate(raw, typeof(TValue));
        }

        public static object? Deserialize(Stream utf8Json, Type returnType, JsonSerializerOptions? options = null)
        {
            if (!UseNative) return JsonSerializer.Deserialize(utf8Json, returnType, options);
            var raw = DeserializeImpl(ReadStreamAsString(utf8Json));
            return Hydrate(raw, returnType);
        }

        public static TValue? Deserialize<TValue>(Stream utf8Json, JsonTypeInfo<TValue> jsonTypeInfo)
        {
            if (!UseNative) return JsonSerializer.Deserialize(utf8Json, jsonTypeInfo);
            var raw = DeserializeImpl(ReadStreamAsString(utf8Json));
            return (TValue?)Hydrate(raw, typeof(TValue));
        }

        public static object? Deserialize(Stream utf8Json, Type returnType, JsonSerializerContext context)
        {
            if (!UseNative) return JsonSerializer.Deserialize(utf8Json, returnType, context);
            var raw = DeserializeImpl(ReadStreamAsString(utf8Json));
            return Hydrate(raw, returnType);
        }

        public static async ValueTask<TValue?> DeserializeAsync<TValue>(Stream utf8Json, JsonSerializerOptions? options = null, CancellationToken cancellationToken = default)
        {
            if (!UseNative) return await JsonSerializer.DeserializeAsync<TValue>(utf8Json, options, cancellationToken);
            var raw = DeserializeImpl(await ReadStreamAsStringAsync(utf8Json, cancellationToken));
            return (TValue?)Hydrate(raw, typeof(TValue));
        }

        public static async ValueTask<object?> DeserializeAsync(Stream utf8Json, Type returnType, JsonSerializerOptions? options = null, CancellationToken cancellationToken = default)
        {
            if (!UseNative) return await JsonSerializer.DeserializeAsync(utf8Json, returnType, options, cancellationToken);
            var raw = DeserializeImpl(await ReadStreamAsStringAsync(utf8Json, cancellationToken));
            return Hydrate(raw, returnType);
        }

        public static async ValueTask<TValue?> DeserializeAsync<TValue>(Stream utf8Json, JsonTypeInfo<TValue> jsonTypeInfo, CancellationToken cancellationToken = default)
        {
            if (!UseNative) return await JsonSerializer.DeserializeAsync(utf8Json, jsonTypeInfo, cancellationToken);
            var raw = DeserializeImpl(await ReadStreamAsStringAsync(utf8Json, cancellationToken));
            return (TValue?)Hydrate(raw, typeof(TValue));
        }

        public static async ValueTask<object?> DeserializeAsync(Stream utf8Json, Type returnType, JsonSerializerContext context, CancellationToken cancellationToken = default)
        {
            if (!UseNative) return await JsonSerializer.DeserializeAsync(utf8Json, returnType, context, cancellationToken);
            var raw = DeserializeImpl(await ReadStreamAsStringAsync(utf8Json, cancellationToken));
            return Hydrate(raw, returnType);
        }

        public static TValue? Deserialize<TValue>(JsonElement element, JsonSerializerOptions? options = null)
            => Deserialize<TValue>(element.GetRawText(), options);

        public static object? Deserialize(JsonElement element, Type returnType, JsonSerializerOptions? options = null)
            => Deserialize(element.GetRawText(), returnType, options);

        public static TValue? Deserialize<TValue>(JsonDocument document, JsonSerializerOptions? options = null)
            => Deserialize<TValue>(document.RootElement.GetRawText(), options);

        public static object? Deserialize(JsonDocument document, Type returnType, JsonSerializerOptions? options = null)
            => Deserialize(document.RootElement.GetRawText(), returnType, options);

        public static TValue? Deserialize<TValue>(JsonNode? node, JsonSerializerOptions? options = null)
            => node == null ? default : Deserialize<TValue>(node.ToJsonString(), options);

        public static object? Deserialize(JsonNode? node, Type returnType, JsonSerializerOptions? options = null)
            => node == null ? null : Deserialize(node.ToJsonString(), returnType, options);
    }
}
