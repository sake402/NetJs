using NetJs;
using System;
using System.Globalization;
using System.Reflection;
using System.Text.Json.Serialization;

namespace System.Text.Json
{
    public static partial class JsonSerializerNative
    {
        private static readonly object _none = new();
        private static readonly Window.Map<Type, object> _converterAdapterCache = new();
        private static readonly Window.Map<Type, object> _converterTypeCache = new();
        private static readonly Window.Map<Type, object> _stringParsers = new();

        private sealed class ConverterAdapter
        {
            public readonly JsonConverter Instance;
            public readonly string ConverterTypeName;
            public readonly NetJs.NativeFunction<object, object?>? Read;
            public readonly NetJs.NativeFunction<object, object?>? Write;
            public readonly NetJs.NativeFunction<object, Type?>? ResolveType;
            public readonly NetJs.NativeFunction<Type, MemberInfo, bool>? FilterProperty;
            public readonly string DiscriminatorKey;
            public readonly string DiscriminatorKeyLower;
            public readonly JsonSerializerOptions? FallbackOptions;
            public bool WarnedRead;
            public bool WarnedWrite;

            public ConverterAdapter(JsonConverter instance)
            {
                Instance = instance;
                ConverterTypeName = instance.GetType().FullName ?? instance.GetType().Name;

                var readFn = instance["__NetJsJsonRead__"];
                if (Script.IsDefined(readFn))
                {
                    Read = raw => Script.Write<object?>("{0}.call({1}, {2})", readFn!, instance, raw);
                }

                var writeFn = instance["__NetJsJsonWrite__"];
                if (Script.IsDefined(writeFn))
                {
                    Write = val => Script.Write<object?>("{0}.call({1}, {2})", writeFn!, instance, val);
                }

                var resolveTypeFn = instance["__NetJsJsonResolveType__"];
                if (Script.IsDefined(resolveTypeFn))
                {
                    ResolveType = disc => Script.Write<Type?>("{0}.call({1}, {2})", resolveTypeFn!, instance, disc);
                }

                var filterPropFn = instance["__NetJsJsonFilterProperty__"];
                if (Script.IsDefined(filterPropFn))
                {
                    FilterProperty = (runtimeType, member) => Script.Write<bool>("{0}.call({1}, {2}, {3})", filterPropFn!, instance, runtimeType, member);
                }

                string? discKey = null;
                var discGetter = instance["get___NetJsJsonResolveDiscriminatorKey__"];
                if (Script.IsDefined(discGetter))
                {
                    discKey = Script.Write<string?>("{0}.call({1})", discGetter!, instance);
                }
                else
                {
                    var rawDiscProp = instance["__NetJsJsonResolveDiscriminatorKey__"];
                    if (Script.IsDefined(rawDiscProp))
                    {
                        discKey = rawDiscProp!.As<string>();
                    }
                }

                DiscriminatorKey = !string.IsNullOrEmpty(discKey) ? discKey! : "$type";
                DiscriminatorKeyLower = DiscriminatorKey.NativeToLower();

                if (Read == null || Write == null)
                {
                    FallbackOptions = new JsonSerializerOptions();
                    FallbackOptions.Converters.Add(instance);
                }
            }
        }

        private static ConverterAdapter? GetMemberConverterAdapter(MemberInfo member, Type targetType)
        {
            var memberAttr = member.GetCustomAttribute<JsonConverterAttribute>(inherit: false);
            return memberAttr != null ? CreateConverterAdapter(memberAttr, targetType) : null;
        }

        private static ConverterAdapter? GetConverterAdapter(MemberInfo? member, Type targetType)
        {
            if (member != null)
            {
                var memberAdapter = GetMemberConverterAdapter(member, targetType);
                if (memberAdapter != null)
                    return memberAdapter;
            }

            var cached = _converterAdapterCache.get(targetType);
            if (Script.IsDefined(cached))
            {
                return cached == _none ? null : cached!.As<ConverterAdapter>();
            }

            var typeAttr = targetType.GetCustomAttribute<JsonConverterAttribute>(inherit: false);
            var adapter = typeAttr != null ? CreateConverterAdapter(typeAttr, targetType) : null;
            _converterAdapterCache.set(targetType, adapter != null ? adapter.As<object>() : _none);
            return adapter;
        }

        private static ConverterAdapter? CreateConverterAdapter(JsonConverterAttribute attr, Type targetType)
        {
            var converterType = attr.ConverterType;
            if (converterType != null)
            {
                var cachedAdapter = _converterTypeCache.get(converterType);
                if (Script.IsDefined(cachedAdapter))
                {
                    return cachedAdapter == _none ? null : cachedAdapter!.As<ConverterAdapter>();
                }
            }

            JsonConverter? converter = null;
            if (converterType != null)
            {
                var prototype = converterType.GetPrototype();
                converter = prototype.NewWithDefaultConstructorConstraint().As<JsonConverter>();
            }
            else
            {
                converter = attr.CreateConverter(targetType);
            }

            if (converter == null)
            {
                if (converterType != null) _converterTypeCache.set(converterType, _none);
                return null;
            }

            var getter = converter["get___NetJsJson__"];
            if (Script.IsDefined(getter))
            {
                bool enabled = Script.Write<bool>("{0}.call({1}) !== false", getter!, converter);
                if (!enabled)
                {
                    if (converterType != null) _converterTypeCache.set(converterType, _none);
                    return null;
                }
            }
            else if (Script.Write<bool>("{0}.__NetJsJson__ === false", converter))
            {
                if (converterType != null) _converterTypeCache.set(converterType, _none);
                return null;
            }

            var adapter = new ConverterAdapter(converter);
            if (converterType != null)
            {
                _converterTypeCache.set(converterType, adapter.As<object>());
            }
            return adapter;
        }

        private static NetJs.NativeFunction<string, object>? GetStringParser(Type underlyingType, KnownTypeHandle knownType)
        {
            if (knownType == KnownTypeHandle.SystemString)
                return null;

            var cached = _stringParsers.get(underlyingType);
            if (Script.IsDefined(cached))
            {
                return cached == _none ? null : cached!.As<NetJs.NativeFunction<string, object>>();
            }

            int i0 = 0;
            NetJs.NativeFunction<string, object>? parser = null;

            if (underlyingType == typeof(byte[]))
            {
                parser = s => System.Convert.FromBase64String(s);
            }
            else if (underlyingType == typeof(DateOnly))
            {
                parser = ParseDateOnly;
            }
            else if (underlyingType == typeof(TimeOnly))
            {
                parser = s => TimeOnly.Parse(s, CultureInfo.InvariantCulture).As<object>();
            }
            else if (underlyingType == typeof(DateTime))
            {
                parser = ParseDateTime;
            }
            else if (underlyingType == typeof(DateTimeOffset))
            {
                parser = ParseDateTimeOffset;
            }
            else if (underlyingType == typeof(Guid))
            {
                parser = s => Guid.Parse(s).As<object>();
            }
            else if (underlyingType == typeof(Uri))
            {
                parser = s => new Uri(s, UriKind.RelativeOrAbsolute);
            }
            else if (underlyingType == typeof(char))
            {
                parser = s =>
                {
                    unchecked
                    {
                        return (s.Length > 0 ? s[i0] : '\0').As<object>();
                    }
                };
            }
            else if (underlyingType == typeof(decimal))
            {
                parser = s => decimal.Parse(s).As<object>();
            }
            else if (underlyingType.IsEnum)
            {
                parser = s => Enum.Parse(underlyingType, s, true);
            }
            else
            {
                var parseMethod = underlyingType.GetMethod("Parse", new[] { typeof(string) });
                if (parseMethod != null)
                {
                    parser = s => parseMethod.Invoke(null, new object[] { s })!;
                }
            }

            _stringParsers.set(underlyingType, parser != null ? parser.As<object>() : _none);
            return parser;
        }
    }
}
