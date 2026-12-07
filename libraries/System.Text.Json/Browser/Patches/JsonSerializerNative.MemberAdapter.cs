using NetJs;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace System.Text.Json
{
    public static partial class JsonSerializerNative
    {
        private static bool IsUnsupportedSerializeType(Type type)
        {
            if (type.IsPointer || type.IsByRef || type.IsByRefLike)
                return true;

            return typeof(Type).IsAssignableFrom(type) ||
                   typeof(MemberInfo).IsAssignableFrom(type) ||
                   typeof(Assembly).IsAssignableFrom(type) ||
                   typeof(Module).IsAssignableFrom(type) ||
                   typeof(ParameterInfo).IsAssignableFrom(type) ||
                   typeof(Delegate).IsAssignableFrom(type) ||
                   type == typeof(IntPtr) ||
                   type == typeof(UIntPtr) ||
                   typeof(Stream).IsAssignableFrom(type) ||
                   type == typeof(CancellationToken) ||
                   typeof(CancellationTokenSource).IsAssignableFrom(type) ||
                   typeof(WaitHandle).IsAssignableFrom(type) ||
                   typeof(Task).IsAssignableFrom(type) ||
                   type == typeof(ValueTask) ||
                   typeof(Exception).IsAssignableFrom(type) ||
                   typeof(StackTrace).IsAssignableFrom(type);
        }

        private sealed class MemberAdapter
        {
            public readonly string PropertyName;
            public readonly string JsonName;
            public readonly PropertyInfo? Property;
            public readonly FieldInfo? Field;
            public readonly Type MemberType;
            public readonly Type UnderlyingType;
            public readonly string OutputName;
            public readonly KnownTypeHandle KnownType;
            public readonly ConverterAdapter? MemberConverter;
            public readonly ConverterAdapter? CustomConverter;
            public readonly NetJs.NativeFunction<string, object>? StringParser;
            public readonly NetJs.NativeFunction<object, bool>? ShouldSerializeFn;
            public readonly object? DefaultValue;
            public readonly bool CanRead;
            public readonly bool CanWrite;
            public readonly bool SkipSerialize;
            public readonly bool IsNonNullableValueType;
            public readonly bool IsPrimitiveOrEnum;
            public readonly bool IsEnum;
            public readonly bool IsLongEnum;
            public readonly bool IsList;
            public readonly bool IsSet;
            public readonly bool IsArray;
            public readonly bool IsDictionary;
            public readonly Type? ElementType;
            public readonly Type? CollectionType;
            public readonly Type? KeyType;
            public readonly Type? ValueType;
            public readonly Type? DictType;

            public MemberAdapter(MemberInfo member, Type memberType, bool canRead, bool canWrite)
            {
                int i0 = 0;
                int i1 = 1;

                PropertyName = member.Name;
                Property = member as PropertyInfo;
                Field = member as FieldInfo;
                MemberType = memberType;
                OutputName = (Property ?? (MemberInfo)Field!).GetModel().GetOutputName();
                var nullableUnderlying = Nullable.GetUnderlyingType(memberType);
                UnderlyingType = nullableUnderlying ?? memberType;
                IsNonNullableValueType = memberType.IsValueType && nullableUnderlying == null;

                var underlyingProto = UnderlyingType.GetPrototype();
                IsPrimitiveOrEnum = underlyingProto.Flags.TypeHasFlag(TypeFlagsModel.IsJsPrimitive);
                KnownType = underlyingProto.KnownType;
                MemberConverter = GetMemberConverterAdapter(member, UnderlyingType);
                CustomConverter = MemberConverter ?? GetConverterAdapter(null, UnderlyingType);
                CanRead = canRead;
                CanWrite = canWrite;

                var propNameAttr = member.GetCustomAttribute<JsonPropertyNameAttribute>();
                JsonName = propNameAttr != null ? propNameAttr.Name : member.Name;

                if (canRead && member.DeclaringType != null)
                {
                    var shouldMethod = member.DeclaringType.GetMethod(
                        "ShouldSerialize" + member.Name,
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                        null,
                        Type.EmptyTypes,
                        null);

                    if (shouldMethod != null && shouldMethod.ReturnType == typeof(bool))
                    {
                        string shouldOutputName = shouldMethod.GetModel().GetOutputName();
                        ShouldSerializeFn = target => Script.Write<bool>("{0}[{1}]()", target, shouldOutputName);
                    }
                }

                if (IsNonNullableValueType && !IsPrimitiveOrEnum)
                {
                    DefaultValue = underlyingProto.NewWithDefaultConstructorConstraint();
                }

                if (CustomConverter != null)
                {
                    return;
                }

                SkipSerialize = IsUnsupportedSerializeType(UnderlyingType);
                if (SkipSerialize)
                {
                    return;
                }

                if (UnderlyingType.IsEnum)
                {
                    IsEnum = true;
                    var enumUnderlying = Enum.GetUnderlyingType(UnderlyingType);
                    IsLongEnum = enumUnderlying.GetPrototype().KnownType.IsLongIntegerNumeric();
                    StringParser = GetStringParser(UnderlyingType, KnownType);
                }
                else if (UnderlyingType != typeof(byte[]) && UnderlyingType.IsArray)
                {
                    IsArray = true;
                    ElementType = UnderlyingType.GetElementType();
                }
                else if (UnderlyingType.IsGenericType)
                {
                    var genDef = UnderlyingType.GetGenericTypeDefinition();
                    if (genDef == typeof(List<>) ||
                        genDef == typeof(IList<>) ||
                        genDef == typeof(IEnumerable<>) ||
                        genDef == typeof(ICollection<>) ||
                        genDef == typeof(IReadOnlyList<>) ||
                        genDef == typeof(IReadOnlyCollection<>))
                    {
                        IsList = true;
                        ElementType = UnderlyingType.GetGenericArguments()[i0];
                        CollectionType = typeof(List<>).MakeGenericType(ElementType);
                    }
                    else if (genDef == typeof(HashSet<>) ||
                             genDef == typeof(ISet<>) ||
                             genDef == typeof(IReadOnlySet<>))
                    {
                        IsSet = true;
                        ElementType = UnderlyingType.GetGenericArguments()[i0];
                        CollectionType = typeof(HashSet<>).MakeGenericType(ElementType);
                    }
                    else if (genDef == typeof(Dictionary<,>) ||
                             genDef == typeof(IDictionary<,>) ||
                             genDef == typeof(IReadOnlyDictionary<,>))
                    {
                        IsDictionary = true;
                        var args = UnderlyingType.GetGenericArguments();
                        KeyType = args[i0];
                        ValueType = args[i1];
                        DictType = typeof(Dictionary<,>).MakeGenericType(KeyType, ValueType);
                    }
                }
                else
                {
                    StringParser = GetStringParser(UnderlyingType, KnownType);
                }
            }

            public bool ShouldSerializeValue(object target)
            {
                return ShouldSerializeFn == null || ShouldSerializeFn(target);
            }

            public object? GetValue(object target)
            {
                return target[OutputName];
            }

            public void SetValue(object target, object? value)
            {
                if (value != null && UnderlyingType == typeof(object) && !NetJs.Script.IsBoxed(value))
                {
                    var jsType = NetJs.Script.TypeOf(value);
                    if (jsType.NativeEquals("boolean"))
                    {
                        value = TryBox(UnderlyingType, typeof(bool), value);
                    }
                    else if (jsType.NativeEquals("number"))
                    {
                        var numType = Script.Write<bool>("Number.isInteger({0})", value) ? typeof(int) : typeof(double);
                        value = TryBox(UnderlyingType, numType, value);
                    }
                }
                target[OutputName] = value;
            }
        }
    }
}
