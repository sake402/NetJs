using NetJs;
using System;
using System.Collections;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace System.Text.Json
{
    public static partial class JsonSerializerNative
    {
        private sealed class ConstructorParamAdapter
        {
            public readonly string JsonName;
            public readonly Type ParameterType;
            public readonly MemberAdapter? MatchingMember;
            public readonly object? DefaultValue;
            public readonly bool IsFilteredOut;

            public ConstructorParamAdapter(
                Type runtimeType,
                ParameterInfo param,
                Window.Map<string, MemberAdapter> membersMap,
                NetJs.NativeFunction<Type, MemberInfo, bool>? filterProperty)
            {
                ParameterType = param.ParameterType;
                string paramName = param.Name ?? string.Empty;

                var member = membersMap.get(paramName) ?? membersMap.get(paramName.NativeToLower());
                if (Script.IsDefined(member))
                {
                    MatchingMember = member;
                    JsonName = member!.JsonName;
                }
                else
                {
                    JsonName = paramName;
                    if (filterProperty != null)
                    {
                        var rawMember = (MemberInfo?)runtimeType.GetProperty(paramName, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)
                            ?? runtimeType.GetField(paramName, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
                        if (rawMember != null && !filterProperty(runtimeType, rawMember))
                        {
                            IsFilteredOut = true;
                        }
                    }
                }

                if (param.HasDefaultValue)
                {
                    DefaultValue = param.DefaultValue;
                }
                else if (ParameterType.IsValueType && Nullable.GetUnderlyingType(ParameterType) == null)
                {
                    var proto = ParameterType.GetPrototype();
                    DefaultValue = proto.NewWithDefaultConstructorConstraint();
                }
            }
        }

        private static NetJs.NativeFunction<Type, MemberInfo, bool>? ResolveFilterProperty(Type type)
        {
            for (Type? current = type; current != null && current != typeof(object); current = current.BaseType)
            {
                var proto = current.GetPrototype();
                var staticFilterFn = proto["__NetJsJsonFilterProperty__"];
                if (Script.IsDefined(staticFilterFn))
                {
                    return (runtimeType, member) => Script.Write<bool>("{0}.call({1}, {2}, {3})", staticFilterFn!, proto, runtimeType, member);
                }

                var filter = GetConverterAdapter(null, current)?.FilterProperty;
                if (filter != null)
                    return filter;
            }
            return null;
        }

        private static DehydrateKind ResolveDehydrateKind(Type type, out Type? elementType)
        {
            elementType = null;

            if (IsUnsupportedSerializeType(type))
                return DehydrateKind.Unsupported;

            if (type == typeof(byte[]))
                return DehydrateKind.ByteArray;

            if (type == typeof(decimal))
                return DehydrateKind.Decimal;

            if (type == typeof(DateTime))
                return DehydrateKind.DateTime;

            if (type == typeof(DateTimeOffset))
                return DehydrateKind.DateTimeOffset;

            if (type == typeof(DateOnly))
                return DehydrateKind.DateOnly;

            if (type == typeof(TimeOnly))
                return DehydrateKind.TimeOnly;

            if (type == typeof(TimeSpan) ||
                type == typeof(Guid) ||
                type == typeof(Uri) ||
                type == typeof(Version))
            {
                return DehydrateKind.ToString;
            }

            if (type == typeof(JsonElement))
                return DehydrateKind.JsonElement;

            if (type == typeof(JsonDocument))
                return DehydrateKind.JsonDocument;

            if (typeof(JsonNode).IsAssignableFrom(type))
                return DehydrateKind.JsonNode;

            if (type.IsArray)
            {
                elementType = type.GetElementType();
                return DehydrateKind.Array;
            }

            if (IsDictionaryType(type, out _, out var valType))
            {
                elementType = valType;
                return DehydrateKind.Dictionary;
            }

            if (typeof(IEnumerable).IsAssignableFrom(type))
            {
                if (type.IsGenericType)
                {
                    int i0 = 0;
                    var genArgs = type.GetGenericArguments();
                    if (genArgs.Length > 0)
                    {
                        unchecked { elementType = genArgs[i0]; }
                    }
                }
                return DehydrateKind.Enumerable;
            }

            return DehydrateKind.Object;
        }

        private static void ResolveConstructor(
            Type type,
            Window.Map<string, MemberAdapter> membersMap,
            NetJs.NativeFunction<Type, MemberInfo, bool>? filterProperty,
            out ConstructorInfo? constructor,
            out ConstructorParamAdapter[]? constructorParams)
        {
            constructor = null;
            constructorParams = null;

            var ctors = type.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
            ConstructorInfo? jsonCtor = null;
            ConstructorInfo? defaultCtor = null;
            ConstructorInfo? singleParamCtor = null;
            int paramCtorCount = 0;

            unchecked
            {
                for (int i = 0; i < ctors.Length; i++)
                {
                    var c = ctors[i];
                    if (c.GetCustomAttribute<JsonConstructorAttribute>() != null)
                    {
                        jsonCtor = c;
                        break;
                    }
                    var p = c.GetParameters();
                    if (p.Length == 0)
                    {
                        defaultCtor = c;
                    }
                    else
                    {
                        singleParamCtor = c;
                        paramCtorCount++;
                    }
                }
            }

            var chosen = jsonCtor ?? defaultCtor ?? (paramCtorCount == 1 ? singleParamCtor : null);
            if (chosen != null)
            {
                var parameters = chosen.GetParameters();
                if (parameters.Length > 0)
                {
                    constructor = chosen;
                    constructorParams = new ConstructorParamAdapter[parameters.Length];
                    unchecked
                    {
                        for (int i = 0; i < parameters.Length; i++)
                        {
                            constructorParams[i] = new ConstructorParamAdapter(type, parameters[i], membersMap, filterProperty);
                        }
                    }
                }
            }
        }

        private static void BuildMemberMap(
            Type type,
            NetJs.NativeFunction<Type, MemberInfo, bool>? filterProperty,
            out Window.Map<string, MemberAdapter> map,
            out MemberAdapter[] members)
        {
            map = new Window.Map<string, MemberAdapter>();
            members = NetJs.Script.NewArray<MemberAdapter>();
            var seen = new Window.Map<string, bool>();

            var props = type.GetProperties(BindingFlags.Public | BindingFlags.Instance);
            unchecked
            {
                for (int i = 0; i < props.Length; i++)
                {
                    var p = props[i];
                    if (p.GetIndexParameters().Length > 0) continue;
                    if (p.GetCustomAttribute<JsonIgnoreAttribute>() != null) continue;
                    if (filterProperty != null && !filterProperty(type, p)) continue;

                    if (p.CanRead || p.CanWrite)
                    {
                        var adapter = new MemberAdapter(p, p.PropertyType, p.CanRead, p.CanWrite);
                        string lowerName = adapter.JsonName.NativeToLower();
                        if (!Script.IsDefined(seen.get(lowerName)))
                        {
                            seen.set(lowerName, true);
                            members.push(adapter);
                            map.set(adapter.JsonName, adapter);
                            map.set(lowerName, adapter);
                        }
                    }
                }
            }

            var fields = type.GetFields(BindingFlags.Public | BindingFlags.Instance);
            unchecked
            {
                for (int i = 0; i < fields.Length; i++)
                {
                    var f = fields[i];
                    if (f.GetCustomAttribute<JsonIgnoreAttribute>() != null) continue;
                    if (filterProperty != null && !filterProperty(type, f)) continue;

                    var adapter = new MemberAdapter(f, f.FieldType, canRead: true, canWrite: !f.IsInitOnly);
                    string lowerName = adapter.JsonName.NativeToLower();
                    if (!Script.IsDefined(seen.get(lowerName)))
                    {
                        seen.set(lowerName, true);
                        members.push(adapter);
                        map.set(adapter.JsonName, adapter);
                        map.set(lowerName, adapter);
                    }
                }
            }
        }
    }
}