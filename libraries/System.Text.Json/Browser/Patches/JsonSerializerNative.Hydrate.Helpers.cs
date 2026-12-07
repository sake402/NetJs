using NetJs;
using System;
using System.Collections;
using System.Collections.Generic;

namespace System.Text.Json
{
    public static partial class JsonSerializerNative
    {
        private static object? FindDiscriminatorValue(
            object rawValue,
            string propName,
            string propNameLower,
            out string? matchedKey)
        {
            matchedKey = null;

            var rawDisc = rawValue[propName];
            if (Script.IsDefined(rawDisc))
            {
                matchedKey = propName;
                return rawDisc;
            }

            rawDisc = rawValue[propNameLower];
            if (Script.IsDefined(rawDisc))
            {
                matchedKey = propNameLower;
                return rawDisc;
            }

            var keys = object.GetOwnPropertyNames(rawValue);
            unchecked
            {
                for (int i = 0; i < keys.Length; i++)
                {
                    string k = keys[i];
                    if (k.NativeToLower().NativeEquals(propNameLower))
                    {
                        matchedKey = k;
                        return rawValue[k];
                    }
                }
            }

            return null;
        }

        private static bool IsDictionaryType(Type type, out Type keyType, out Type valueType)
        {
            int i0 = 0;
            int i1 = 1;
            if (type.IsGenericType)
            {
                var genDef = type.GetGenericTypeDefinition();
                if (genDef == typeof(Dictionary<,>) ||
                    genDef == typeof(IDictionary<,>) ||
                    genDef == typeof(IReadOnlyDictionary<,>))
                {
                    var args = type.GetGenericArguments();
                    unchecked
                    {
                        keyType = args[i0];
                        valueType = args[i1];
                    }
                    return true;
                }
            }
            keyType = typeof(string);
            valueType = typeof(object);
            return typeof(IDictionary).IsAssignableFrom(type);
        }

        private static bool IsSetType(Type type, out Type elementType)
        {
            int i0 = 0;
            if (type.IsGenericType)
            {
                var genDef = type.GetGenericTypeDefinition();
                if (genDef == typeof(HashSet<>) ||
                    genDef == typeof(ISet<>) ||
                    genDef == typeof(IReadOnlySet<>))
                {
                    unchecked
                    {
                        elementType = type.GetGenericArguments()[i0];
                    }
                    return true;
                }
            }
            elementType = typeof(object);
            return false;
        }

        private static object HydrateArray(object rawValue, Type underlyingType, MemberAdapter? adapter)
        {
            int i0 = 0;
            var rawArr = rawValue.As<object[]>();

            if ((adapter != null && adapter.IsSet) || IsSetType(underlyingType, out _))
            {
                Type setElemType = adapter?.ElementType ?? underlyingType.GetGenericArguments()[i0];
                Type setType = adapter?.CollectionType ?? typeof(HashSet<>).MakeGenericType(setElemType);
                var setPrototype = setType.GetPrototype();
                var setInstance = setPrototype.NewWithDefaultConstructorConstraint();
                var addMethod = setType.GetMethod("Add", new[] { setElemType });

                unchecked
                {
                    for (int i = 0; i < rawArr.Length; i++)
                    {
                        addMethod!.Invoke(setInstance, new object?[] { Hydrate(rawArr[i], setElemType) });
                    }
                }
                return setInstance;
            }

            bool isList = adapter != null ? adapter.IsList : (underlyingType.IsGenericType && !underlyingType.IsArray);
            Type elemType = adapter?.ElementType ?? underlyingType.GetElementType() ?? underlyingType.GetGenericArguments()[i0];

            if (isList)
            {
                var listType = adapter?.CollectionType ?? typeof(List<>).MakeGenericType(elemType);
                var listPrototype = listType.GetPrototype();
                var list = listPrototype.NewWithDefaultConstructorConstraint().As<IList>();
                unchecked
                {
                    for (int i = 0; i < rawArr.Length; i++)
                    {
                        list.Add(Hydrate(rawArr[i], elemType));
                    }
                }
                return list;
            }
            else
            {
                Array arr = Array.CreateInstance(elemType, rawArr.Length);
                unchecked
                {
                    for (int i = 0; i < rawArr.Length; i++)
                    {
                        arr.SetValue(Hydrate(rawArr[i], elemType), i);
                    }
                }
                return arr;
            }
        }

        private static object HydrateDictionary(object rawValue, Type underlyingType, MemberAdapter? adapter)
        {
            Type kType;
            Type vType;
            Type dictType;

            if (adapter != null && adapter.IsDictionary)
            {
                kType = adapter.KeyType!;
                vType = adapter.ValueType!;
                dictType = adapter.DictType!;
            }
            else
            {
                IsDictionaryType(underlyingType, out kType, out vType);
                dictType = (underlyingType.IsInterface || underlyingType.IsAbstract)
                    ? typeof(Dictionary<,>).MakeGenericType(kType, vType)
                    : underlyingType;
            }

            var dictPrototype = dictType.GetPrototype();
            var dict = dictPrototype.NewWithDefaultConstructorConstraint().As<IDictionary>();
            var dictKeys = object.GetOwnPropertyNames(rawValue);
            unchecked
            {
                for (int i = 0; i < dictKeys.Length; i++)
                {
                    string rawKey = dictKeys[i];
                    var rawDictVal = rawValue[rawKey];
                    object hydratedKey = kType == typeof(string) ? rawKey : Hydrate(rawKey, kType)!;
                    dict[hydratedKey] = !Script.IsDefined(rawDictVal)
                        ? null
                        : Hydrate(rawDictVal, vType);
                }
            }
            return dict;
        }
    }
}
