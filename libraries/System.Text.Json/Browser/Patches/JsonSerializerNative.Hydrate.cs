using NetJs;
using System;
using System.Diagnostics;
using System.Text.Json.Nodes;

namespace System.Text.Json
{
    public static partial class JsonSerializerNative
    {
        private static object? DeserializeWithConverter(object rawValue, Type targetType, ConverterAdapter converter)
        {
            if (converter.Read != null)
            {
                return converter.Read(rawValue);
            }

            if (!converter.WarnedRead)
            {
                converter.WarnedRead = true;
                Debug.WriteLine($"JsonSerializer.Deserialize is being used on type {targetType.FullName} because it defines a custom JsonConverter. Consider adding 'public bool __NetJsJson__ => false;' to {converter.ConverterTypeName} or implementing 'public {targetType.FullName} __NetJsJsonRead__(object)' on it.");
            }

            string rawJson = SerializeImpl(rawValue);
            return JsonSerializer.Deserialize(rawJson, targetType, converter.FallbackOptions!);
        }

        private static object? Hydrate(object? rawValue, Type targetType, MemberAdapter? adapter = null)
        {
            if (!Script.IsDefined(rawValue)) return null;

            Type underlyingType = adapter != null
                ? adapter.UnderlyingType
                : (Nullable.GetUnderlyingType(targetType) ?? targetType);

            var customConverter = adapter != null
                ? adapter.CustomConverter
                : GetConverterAdapter(null, underlyingType);

            if (customConverter != null && customConverter.ResolveType == null && customConverter.FilterProperty == null)
            {
                return DeserializeWithConverter(rawValue!, underlyingType, customConverter);
            }

            if (underlyingType == typeof(JsonElement))
                return JsonDocument.Parse(SerializeImpl(rawValue!)).RootElement.Clone().As<object>();

            if (underlyingType == typeof(JsonDocument))
                return JsonDocument.Parse(SerializeImpl(rawValue!));

            if (underlyingType == typeof(JsonNode))
                return JsonNode.Parse(SerializeImpl(rawValue!));

            var jsType = NetJs.Script.TypeOf(rawValue!);
            var knownType = adapter != null ? adapter.KnownType : underlyingType.GetPrototype().KnownType;

            if (jsType.NativeEquals("boolean"))
                return TryBox(underlyingType, typeof(bool), rawValue!);

            if (jsType.NativeEquals("number"))
            {
                bool isEnum = adapter != null ? adapter.IsEnum : underlyingType.IsEnum;
                if (isEnum)
                {
                    bool isLongEnum = adapter != null
                        ? adapter.IsLongEnum
                        : Enum.GetUnderlyingType(underlyingType).GetPrototype().KnownType.IsLongIntegerNumeric();

                    object numVal = isLongEnum
                        ? NetJs.Script.BigInt(rawValue!.As<int>()).As<object>()
                        : rawValue!;
                    return TryBox(underlyingType, underlyingType, numVal);
                }
                if (knownType.IsLongIntegerNumeric())
                    return TryBox(underlyingType, underlyingType, NetJs.Script.BigInt(rawValue!.As<int>()).As<object>());
                if (underlyingType == typeof(decimal))
                    return System.Convert.ToDecimal(rawValue!.As<double>()).As<object>();
                if (underlyingType == typeof(object))
                {
                    var inferredType = Script.Write<bool>("Number.isInteger({0})", rawValue!)
                        ? typeof(int)
                        : typeof(double);
                    return TryBox(underlyingType, inferredType, rawValue!);
                }
                return rawValue!;
            }

            if (jsType.NativeEquals("string"))
            {
                if (knownType == KnownTypeHandle.SystemString || underlyingType == typeof(object))
                    return rawValue!;

                var parser = adapter != null
                    ? adapter.StringParser
                    : GetStringParser(underlyingType, knownType);

                return parser != null ? parser(rawValue!.As<string>()) : rawValue!;
            }

            if (underlyingType == typeof(object) || jsType.NativeNotEquals("object"))
            {
                return rawValue!;
            }

            if (NetJs.Script.IsArray(rawValue!))
            {
                return HydrateArray(rawValue!, underlyingType, adapter);
            }

            if ((adapter != null && adapter.IsDictionary) || IsDictionaryType(underlyingType, out _, out _))
            {
                return HydrateDictionary(rawValue!, underlyingType, adapter);
            }

            var plan = GetTypePlan(underlyingType);
            string? skipDiscriminatorKey = null;

            if (customConverter != null && customConverter.ResolveType != null)
            {
                var rawDisc = FindDiscriminatorValue(
                    rawValue!,
                    customConverter.DiscriminatorKey,
                    customConverter.DiscriminatorKeyLower,
                    out var matchedKey);

                Type? derivedType = Script.IsDefined(rawDisc)
                    ? customConverter.ResolveType(rawDisc!)
                    : null;

                if (derivedType == null)
                {
                    return DeserializeWithConverter(rawValue!, underlyingType, customConverter);
                }

                underlyingType = derivedType;
                plan = GetTypePlan(underlyingType);
                if (matchedKey != null && plan.FindMember(matchedKey) == null)
                {
                    skipDiscriminatorKey = matchedKey;
                }
            }
            else if (plan.Polymorphism != null)
            {
                var derivedType = plan.Polymorphism.ResolveDerivedType(rawValue!, out skipDiscriminatorKey);
                if (derivedType == null)
                {
                    throw new NotSupportedException($"No matching [JsonDerivedType] found for polymorphic type '{underlyingType.FullName}'.");
                }
                underlyingType = derivedType;
                plan = GetTypePlan(underlyingType);
            }

            var keys = object.GetOwnPropertyNames(rawValue!);

            object instance;
            if (plan.Constructor != null && plan.ConstructorParams != null)
            {
                var rawKeyMap = new Window.Map<string, string>();
                unchecked
                {
                    for (int i = 0; i < keys.Length; i++)
                    {
                        string k = keys[i];
                        rawKeyMap.set(k, k);
                        rawKeyMap.set(k.NativeToLower(), k);
                    }
                }

                var paramInfos = plan.ConstructorParams;
                var ctorArgs = new object?[paramInfos.Length];
                var consumedKeys = new Window.Map<string, bool>();
                if (skipDiscriminatorKey != null)
                {
                    consumedKeys.set(skipDiscriminatorKey, true);
                }

                unchecked
                {
                    for (int i = 0; i < paramInfos.Length; i++)
                    {
                        var pInfo = paramInfos[i];
                        var actualKey = rawKeyMap.get(pInfo.JsonName) ?? rawKeyMap.get(pInfo.JsonName.NativeToLower());
                        if (Script.IsDefined(actualKey))
                        {
                            consumedKeys.set(actualKey!, true);
                            if (pInfo.IsFilteredOut)
                            {
                                ctorArgs[i] = pInfo.DefaultValue;
                                continue;
                            }

                            var rawArg = rawValue![actualKey!];
                            ctorArgs[i] = Script.IsDefined(rawArg)
                                ? Hydrate(rawArg, pInfo.ParameterType, pInfo.MatchingMember)
                                : pInfo.DefaultValue;
                        }
                        else
                        {
                            ctorArgs[i] = pInfo.DefaultValue;
                        }
                    }
                }

                instance = plan.Constructor.Invoke(ctorArgs)!;

                unchecked
                {
                    for (int i = 0; i < keys.Length; i++)
                    {
                        string key = keys[i];
                        if (Script.IsDefined(consumedKeys.get(key))) continue;

                        var rawVal = rawValue![key];
                        if (!Script.IsDefined(rawVal)) continue;

                        var memberAdapter = plan.FindMember(key);
                        if (memberAdapter != null && memberAdapter.CanWrite)
                        {
                            var converted = Hydrate(rawVal, memberAdapter.MemberType, memberAdapter);
                            memberAdapter.SetValue(instance, converted);
                        }
                    }
                }
            }
            else
            {
                var prototype = underlyingType.GetPrototype();
                instance = prototype.NewWithDefaultConstructorConstraint();

                unchecked
                {
                    for (int i = 0; i < keys.Length; i++)
                    {
                        string key = keys[i];
                        if (skipDiscriminatorKey != null && key.NativeEquals(skipDiscriminatorKey))
                            continue;

                        var rawVal = rawValue![key];
                        if (!Script.IsDefined(rawVal)) continue;

                        var memberAdapter = plan.FindMember(key);
                        if (memberAdapter != null && memberAdapter.CanWrite)
                        {
                            var converted = Hydrate(rawVal, memberAdapter.MemberType, memberAdapter);
                            memberAdapter.SetValue(instance, converted);
                        }
                    }
                }
            }
            return instance;
        }
    }
}