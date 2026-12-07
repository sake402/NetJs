using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

namespace System.Reflection
{
    [NetJs.ForcePartial(typeof(CustomAttribute))]
    internal static partial class CustomAttribute_Partial
    {
        static object? ConvertAttributeType(object? value, Type? providedArgumentType, bool boxIfNeccessary)
        {
            if (providedArgumentType == typeof(Type))
            {
                uint v = value!.As<NetJs.Union<ulong, NetJs.NativeFunction<ulong>>>().ResolveHandle(null);
                return AppDomain.GetType(v);
            }
            if (value != null && providedArgumentType != null)
            {
                var prototype = providedArgumentType.As<RuntimeType>()._prototype;
                var kt = providedArgumentType.As<RuntimeType>()._prototype.KnownType;
                if (prototype.Kind == TypeKindModel.Enum)
                {
                    kt = prototype.As<EnumPrototype>().UnderlyingType.KnownType;
                }
                if (kt.IsLongIntegerNumeric() && NetJs.Script.TypeOf(value).NativeEquals("number")) //TODO: we currently store long as int in attribute model, we should change this in the future
                {
                    value = NetJs.Script.BigInt(value.As<int>()).As<object>();
                }
                if (boxIfNeccessary && providedArgumentType.As<RuntimeType>()._prototype.Flags.TypeHasFlag(TypeFlagsModel.IsValueType))//perform neccessary boxing
                {
                    return NetJs.Script.Box(value, providedArgumentType.As<RuntimeType>()._prototype);
                }
                if (Array.Is(value, null) && providedArgumentType.IsArray && providedArgumentType.HasElementType)
                {
                    return value.As<Array>().AsNetArray(providedArgumentType.GetElementType()!);
                }
            }
            return value;
        }

        static Attribute CreateAttribute(NetJs.AttributeModel att, Type attributeType)
        {
            var constructor = (ConstructorInfo)AppDomain.GetMember(att.ConstructorHandle.ResolveHandle(null))!;
            var ctorParameters = constructor.GetParameters();
            var args = NetJs.Script.IsDefined(att.ConstructorArguments) ? att.ConstructorArguments!.map((a, i, all) =>
            {
                var ctorArgumentType = ctorParameters[i].ParameterType;
                var providedArgumentType = AppDomain.GetType(a.ArgumentType.As<uint>());
                bool boxArgument = ctorArgumentType.As<RuntimeType>()._prototype.KnownType == KnownTypeHandle.SystemObject;
                return ConvertAttributeType(a.Value ?? null, providedArgumentType, boxArgument);
            }) : NetJs.Script.CreateArrayFromValues<object?>();
            var attribute = constructor.DeclaringType.As<RuntimeType>()._prototype.New().As<Attribute>();
            RuntimeHelpers.NativeFunctionDispatch(attribute, constructor._model.GetOutputName(), null, args);
            //var attribute = (Attribute)Activator.CreateInstance(attributeType, args)!;
            if (NetJs.Script.IsDefined(att.NamedArguments))
            {
                unchecked
                {
                    for (int i = 0; i < att.NamedArguments!.Length; i++)
                    {
                        var propertyName = att.NamedArguments[i].Name;
                        var providedArgumentType = AppDomain.GetType(att.NamedArguments[i].ArgumentType.As<uint>()) ?? throw new InvalidOperationException();
                        var val = ConvertAttributeType(att.NamedArguments[i].Value, providedArgumentType, false/*Dont box since we are setting property directly using attribute[propertyName]*/);

                        //perform neccessary boxing
                        if (!NetJs.Script.IsBoxed(val) && providedArgumentType.As<RuntimeType>()._prototype.Flags.TypeHasFlag(TypeFlagsModel.IsJsPrimitive))
                        {
                            PropertyModel[] properties = NetJs.Script.NewArray<PropertyModel>();
                            attributeType.As<RuntimeType>()._prototype.CollectProperties(properties);
                            var property = properties.filter(e => e.Name == propertyName)[0];
                            if (NetJs.Script.IsDefined(property))
                            {
                                var propertyType = AppDomain.GetType(property.PropertyType.As<uint>()) ?? throw new InvalidOperationException();
                                if (propertyType.As<RuntimeType>()._prototype.KnownType == KnownTypeHandle.SystemObject)
                                {
                                    val = NetJs.Script.Box(val, propertyType.As<RuntimeType>()._prototype);
                                }
                            }
                        }
                        attribute[propertyName] = val;
                        //var property = attType.GetProperty(att.NamedArguments[i].Name) ?? throw new InvalidOperationException();
                        //property.SetValue(attribute, val);
                    }
                }
            }
            return attribute;
        }

        static CustomAttributeData CreateAttributeData(NetJs.AttributeModel att)
        {
            var attributeType = AppDomain.GetType(att.TypeHandle.ResolveHandle(null)) ?? throw new InvalidOperationException();
            var constructor = (ConstructorInfo)AppDomain.GetMember(att.ConstructorHandle.ResolveHandle(null))!;
            return new NetJs.BrowserCustomAttributeData(
                constructor,
                NetJs.Script.IsDefined(att.ConstructorArguments) ? (att.ConstructorArguments!.map(a => new CustomAttributeTypedArgument(AppDomain.GetType(a.ArgumentType.As<uint>()) ?? throw new InvalidOperationException(), a.Value))) : [],
                NetJs.Script.IsDefined(att.NamedArguments) ? att.NamedArguments!.map(a =>
                {
                    var member = attributeType.GetMember(a.Name).ArraySingle();
                    return new CustomAttributeNamedArgument(member, new CustomAttributeTypedArgument(AppDomain.GetType(a.ArgumentType.As<uint>()) ?? throw new InvalidOperationException(), a.Value));
                }) : NetJs.Script.CreateArrayFromValues<CustomAttributeNamedArgument>());
        }

        static NetJs.AttributeModel[]? GetAttributeModel(ICustomAttributeProvider obj)
        {
            NetJs.AttributeModel[]? attributesModel = null;
            if (obj is RuntimeAssembly ra)
            {
                attributesModel = ra.As<RuntimeAssembly_Partial>()._model.Attributes;
            }
            else if (obj is RuntimeType rt)
            {
                rt.EnsureSelfInitialized();
                attributesModel = rt._model.Attributes;
            }
            else if (obj is MemberInfo rm)
            {
                attributesModel = rm._model.Attributes;
            }
            //else if (obj is RuntimeConstructorInfo rc)
            //{
            //    attributesModel = rc._model.Attributes;
            //}
            //else if (obj is RuntimePropertyInfo rp)
            //{
            //    attributesModel = rp.As<RuntimePropertyInfo>()._model.Attributes;
            //}
            //else if (obj is RuntimeFieldInfo rf)
            //{
            //    attributesModel = rf.As<RuntimeFieldInfo>()._model.Attributes;
            //}
            else if (obj is RuntimeParameterInfo rpp)
            {
                attributesModel = rpp.As<RuntimeParameterInfo_Partial>()._model.Attributes;
            }
            if (NetJs.Script.IsUndefinedOrNull(attributesModel))
                attributesModel = null;
            return attributesModel;
        }

        [NetJs.MemberReplace]
        internal static Attribute[] GetCustomAttributesInternal(ICustomAttributeProvider obj, Type attributeType, bool pseudoAttrs)
        {
            var attHandle = attributeType.As<RuntimeType?>()?._prototype.TypeHandle;
            NetJs.AttributeModel[]? attributesModel = GetAttributeModel(obj);
            return (attributesModel?.filter(a => attHandle == null || a.TypeHandle.ResolveHandle(null) == attHandle).map(a =>
            {
                if (attHandle == null)
                {
                    var type = AppDomain.GetType(a.TypeHandle.ResolveHandle(null)) ?? throw new InvalidOperationException();
                    return CreateAttribute(a, type);
                }
                return CreateAttribute(a, attributeType);
            }) ?? []).AsNetArray();
        }

        [NetJs.MemberReplace]
        private static CustomAttributeData[] GetCustomAttributesDataInternal(ICustomAttributeProvider obj)
        {
            NetJs.AttributeModel[]? attributesModel = GetAttributeModel(obj);
            return (attributesModel?.map(a => CreateAttributeData(a)) ?? []).AsNetArray();
        }

        [NetJs.MemberReplace]
        private static bool IsDefinedInternal(ICustomAttributeProvider obj, Type AttributeType)
        {
            var attHandle = AttributeType.As<RuntimeType>()._prototype.TypeHandle.As<uint>();
            NetJs.AttributeModel[]? attributesModel = GetAttributeModel(obj);
            return attributesModel?.some(a => a.TypeHandle.ResolveHandle(null) == attHandle) ?? false;
        }
    }
}
