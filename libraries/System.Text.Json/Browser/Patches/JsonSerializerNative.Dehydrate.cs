using NetJs;
using System;
using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;

namespace System.Text.Json
{
    public static partial class JsonSerializerNative
    {
        private static bool IsDefaultMemberValue(object? propVal, MemberAdapter adapter)
        {
            if (!Script.IsDefined(propVal))
                return true;

            if (!adapter.IsNonNullableValueType)
                return false;

            var unboxed = NetJs.Script.IsBoxed(propVal!)
                ? NetJs.Script.Unbox(propVal!)
                : propVal;

            if (Script.Write<bool>("{0} === false || {0} === 0 || {0} === 0n", unboxed!))
                return true;

            return adapter.DefaultValue != null && propVal!.Equals(adapter.DefaultValue);
        }

        private static object? Dehydrate(
            object? value,
            Type? declaredType = null,
            ConverterAdapter? memberConverter = null,
            Window.Set<object>? ancestors = null)
        {
            if (!Script.IsDefined(value)) return null;

            var unboxedValue = NetJs.Script.IsBoxed(value)
                ? NetJs.Script.Unbox(value)
                : value;

            var jsType = NetJs.Script.TypeOf(unboxedValue!);
            bool isBigInt = jsType.NativeEquals("bigint");
            bool isJsPrimitive = isBigInt || jsType.NativeEquals("string") || jsType.NativeEquals("number") || jsType.NativeEquals("boolean");
            bool isPlainJsObject = !isJsPrimitive && Script.Write<bool>("{0}.constructor === Object || Object.getPrototypeOf({0}) === null", unboxedValue!);

            Type? runtimeType = (isJsPrimitive || isPlainJsObject) ? null : value!.GetType();
            var runtimePlan = runtimeType != null ? GetTypePlan(runtimeType) : null;

            bool hasPolymorphism = (runtimePlan?.Polymorphism != null) ||
                (declaredType != null && GetTypePlan(declaredType).Polymorphism != null);

            var converter = !hasPolymorphism
                ? (memberConverter ?? (runtimeType != null ? GetConverterAdapter(null, runtimeType) : null))
                : null;

            if (converter != null)
            {
                if (converter.Write != null)
                {
                    return converter.Write(value!);
                }

                if (converter.FilterProperty == null)
                {
                    var targetType = runtimeType ?? declaredType ?? value!.GetType();
                    if (!converter.WarnedWrite)
                    {
                        converter.WarnedWrite = true;
                        Debug.WriteLine($"JsonSerializer.Serialize is being used on type {targetType.FullName} because it defines a custom JsonConverter. Consider adding 'public bool __NetJsJson__ => false;' to {converter.ConverterTypeName} or implementing 'public object? __NetJsJsonWrite__({targetType.FullName})' on it.");
                    }

                    string json = JsonSerializer.Serialize(value, targetType, converter.FallbackOptions!);
                    return DeserializeImpl(json);
                }
            }

            if (declaredType != null && (Nullable.GetUnderlyingType(declaredType) ?? declaredType) == typeof(char))
            {
                return string.NativeFromCharCode(unboxedValue!.As<int>());
            }

            if (isBigInt)
            {
                return Script.Write<object>("Number({0})", unboxedValue!);
            }

            if (isJsPrimitive)
            {
                return unboxedValue!;
            }

            if (!isPlainJsObject)
            {
                switch (runtimePlan!.Kind)
                {
                    case DehydrateKind.Unsupported:
                        return null;

                    case DehydrateKind.ByteArray:
                        return System.Convert.ToBase64String(value!.As<byte[]>());

                    case DehydrateKind.Decimal:
                        return ((double)value!.As<decimal>()).As<object>();

                    case DehydrateKind.DateTime:
                        return value!.As<DateTime>().ToString("O", CultureInfo.InvariantCulture);

                    case DehydrateKind.DateTimeOffset:
                        return value!.As<DateTimeOffset>().ToString("O", CultureInfo.InvariantCulture);

                    case DehydrateKind.DateOnly:
                        return value!.As<DateOnly>().ToString("O", CultureInfo.InvariantCulture);

                    case DehydrateKind.TimeOnly:
                        return value!.As<TimeOnly>().ToString("O", CultureInfo.InvariantCulture);

                    case DehydrateKind.ToString:
                        return value!.ToString();

                    case DehydrateKind.JsonElement:
                        return DeserializeImpl(value!.As<JsonElement>().GetRawText());

                    case DehydrateKind.JsonDocument:
                        return DeserializeImpl(value!.As<JsonDocument>().RootElement.GetRawText());

                    case DehydrateKind.JsonNode:
                        return DeserializeImpl(value!.As<JsonNode>().ToJsonString());
                }
            }

            if (ancestors != null && ancestors.has(value!))
            {
                return null;
            }

            ancestors ??= new Window.Set<object>();
            ancestors.add(value!);

            try
            {
                if (isPlainJsObject)
                {
                    var rawObjOut = Script.Write<object>("{}");
                    var rawKeys = object.GetOwnPropertyNames(unboxedValue!);
                    unchecked
                    {
                        for (int i = 0; i < rawKeys.Length; i++)
                        {
                            string k = rawKeys[i];
                            if (k.NativeStartsWith("$"))
                                continue;

                            rawObjOut[k] = Dehydrate(unboxedValue![k], null, null, ancestors);
                        }
                    }
                    return rawObjOut;
                }

                switch (runtimePlan!.Kind)
                {
                    case DehydrateKind.Array:
                        {
                            var arr = value!.As<object[]>();
                            var result = NetJs.Script.NewArray<object>(arr.Length);
                            var elemType = runtimePlan.CollectionElementType;
                            unchecked
                            {
                                for (int i = 0; i < arr.Length; i++)
                                {
                                    result[i] = Dehydrate(arr[i], elemType, null, ancestors)!;
                                }
                            }
                            return result;
                        }

                    case DehydrateKind.Dictionary:
                        {
                            var plainObj = Script.Write<object>("{}");
                            var valType = runtimePlan.CollectionElementType;
                            foreach (DictionaryEntry entry in value!.As<IDictionary>())
                            {
                                string keyStr = entry.Key?.ToString() ?? string.Empty;
                                plainObj[keyStr] = Dehydrate(entry.Value, valType, null, ancestors);
                            }
                            return plainObj;
                        }

                    case DehydrateKind.Enumerable:
                        {
                            var result = NetJs.Script.NewArray<object>();
                            var itemType = runtimePlan.CollectionElementType;
                            foreach (var item in value!.As<IEnumerable>())
                            {
                                result.push(Dehydrate(item, itemType, null, ancestors)!);
                            }
                            return result;
                        }
                }

                var objOut = Script.Write<object>("{}");

                if (declaredType != null)
                {
                    var declaredPoly = GetTypePlan(declaredType).Polymorphism;
                    if (declaredPoly != null && declaredPoly.DiscriminatorByDerivedType != null)
                    {
                        var discVal = declaredPoly.DiscriminatorByDerivedType.get(runtimeType!);
                        if (Script.IsDefined(discVal))
                        {
                            objOut[declaredPoly.DiscriminatorPropertyName] = discVal;
                        }
                    }
                }

                var members = runtimePlan.Members;
                unchecked
                {
                    for (int i = 0; i < members.Length; i++)
                    {
                        var adapter = members[i];
                        if (!adapter.CanRead || adapter.SkipSerialize || !adapter.ShouldSerializeValue(value!))
                            continue;

                        var propVal = adapter.GetValue(value!);
                        if (IsDefaultMemberValue(propVal, adapter))
                            continue;

                        objOut[adapter.JsonName] = Dehydrate(propVal, adapter.UnderlyingType, adapter.MemberConverter, ancestors);
                    }
                }
                return objOut;
            }
            finally
            {
                ancestors.delete(value!);
            }
        }
    }
}
