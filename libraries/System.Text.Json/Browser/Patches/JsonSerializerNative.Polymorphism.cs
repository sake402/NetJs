using NetJs;
using System;
using System.Linq;
using System.Reflection;
using System.Text.Json.Serialization;

namespace System.Text.Json.Serialization
{
    public abstract class JsonTypeResolver
    {
        public abstract Type? __NetJsJsonResolveType__(object discriminator);
    }
}

namespace System.Text.Json
{
    public static partial class JsonSerializerNative
    {
        private sealed class PolymorphicPlan
        {
            public readonly string DiscriminatorPropertyName;
            public readonly string DiscriminatorPropertyNameLower;
            public readonly Window.Map<string, Type>? DerivedTypesByDiscriminator;
            public readonly Window.Map<Type, object>? DiscriminatorByDerivedType;
            public readonly Type? DefaultDerivedType;
            public readonly NetJs.NativeFunction<object, Type?>? ResolveFn;

            public PolymorphicPlan(JsonPolymorphicAttribute? polyAttr, JsonDerivedTypeAttribute[] derivedAttrs)
            {
                DiscriminatorPropertyName = (polyAttr != null && !string.IsNullOrEmpty(polyAttr.TypeDiscriminatorPropertyName))
                    ? polyAttr.TypeDiscriminatorPropertyName
                    : "$type";
                DiscriminatorPropertyNameLower = DiscriminatorPropertyName.NativeToLower();

                if (polyAttr?.TypeClassifier != null)
                {
                    var classifierProto = polyAttr.TypeClassifier.GetPrototype();
                    var resolverInstance = classifierProto.NewWithDefaultConstructorConstraint();
                    var resolveMethod = resolverInstance["__NetJsJsonResolveType__"];
                    if (Script.IsDefined(resolveMethod))
                    {
                        ResolveFn = disc => Script.Write<Type?>("{0}.call({1}, {2})", resolveMethod!, resolverInstance, disc);
                    }
                }

                if (derivedAttrs.Length > 0)
                {
                    DerivedTypesByDiscriminator = new Window.Map<string, Type>();
                    DiscriminatorByDerivedType = new Window.Map<Type, object>();

                    unchecked
                    {
                        for (int i = 0; i < derivedAttrs.Length; i++)
                        {
                            var attr = derivedAttrs[i];
                            if (attr.TypeDiscriminator == null)
                            {
                                DefaultDerivedType = attr.DerivedType;
                            }
                            else
                            {
                                string key = attr.TypeDiscriminator.ToString()!;
                                DerivedTypesByDiscriminator.set(key, attr.DerivedType);
                                DiscriminatorByDerivedType.set(attr.DerivedType, attr.TypeDiscriminator);
                            }
                        }
                    }
                }
            }

            public static PolymorphicPlan? TryCreate(Type type)
            {
                var polyAttr = type.GetCustomAttribute<JsonPolymorphicAttribute>(inherit: false);
                var derivedAttrs = type.GetCustomAttributes<JsonDerivedTypeAttribute>(inherit: false).ToArray();

                if (polyAttr == null && derivedAttrs.Length == 0)
                    return null;

                return new PolymorphicPlan(polyAttr, derivedAttrs);
            }

            public Type? ResolveDerivedType(object rawValue, out string? matchedDiscriminatorKey)
            {
                var rawDisc = FindDiscriminatorValue(rawValue, DiscriminatorPropertyName, DiscriminatorPropertyNameLower, out matchedDiscriminatorKey);

                if (Script.IsDefined(rawDisc))
                {
                    if (DerivedTypesByDiscriminator != null)
                    {
                        string discKey = Script.Write<string>("String({0})", rawDisc!);
                        var matched = DerivedTypesByDiscriminator.get(discKey);
                        if (Script.IsDefined(matched))
                            return matched;
                    }

                    if (ResolveFn != null)
                    {
                        var resolved = ResolveFn(rawDisc!);
                        if (resolved != null)
                            return resolved;
                    }
                }

                return DefaultDerivedType;
            }
        }
    }
}
