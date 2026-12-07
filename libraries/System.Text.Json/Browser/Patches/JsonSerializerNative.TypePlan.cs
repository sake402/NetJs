using NetJs;
using System;
using System.Reflection;

namespace System.Text.Json
{
    public static partial class JsonSerializerNative
    {
        private static readonly Window.Map<Type, TypePlan> _typePlanCache = new();

        private enum DehydrateKind : byte
        {
            Object = 0,
            Unsupported = 1,
            ByteArray = 2,
            Decimal = 3,
            ToString = 4,
            DateTime = 5,
            DateTimeOffset = 6,
            DateOnly = 7,
            TimeOnly = 8,
            JsonElement = 9,
            JsonDocument = 10,
            JsonNode = 11,
            Array = 12,
            Dictionary = 13,
            Enumerable = 14
        }

        private sealed class TypePlan
        {
            public readonly Window.Map<string, MemberAdapter> MembersMap;
            public readonly MemberAdapter[] Members;
            public readonly ConstructorInfo? Constructor;
            public readonly ConstructorParamAdapter[]? ConstructorParams;
            public readonly PolymorphicPlan? Polymorphism;
            public readonly DehydrateKind Kind;
            public readonly Type? CollectionElementType;

            public TypePlan(Type type)
            {
                Polymorphism = PolymorphicPlan.TryCreate(type);
                Kind = ResolveDehydrateKind(type, out CollectionElementType);

                if (Kind != DehydrateKind.Object)
                {
                    MembersMap = new Window.Map<string, MemberAdapter>();
                    Members = NetJs.Script.NewArray<MemberAdapter>(0);
                    return;
                }

                var filterProperty = ResolveFilterProperty(type);
                BuildMemberMap(type, filterProperty, out MembersMap, out Members);

                if (!type.IsInterface && !type.IsAbstract)
                {
                    ResolveConstructor(type, MembersMap, filterProperty, out Constructor, out ConstructorParams);
                }
            }

            public MemberAdapter? FindMember(string jsonKey)
            {
                var adapter = MembersMap.get(jsonKey);
                if (Script.IsDefined(adapter))
                    return adapter;

                adapter = MembersMap.get(jsonKey.NativeToLower());
                return Script.IsDefined(adapter) ? adapter : null;
            }
        }

        private static TypePlan GetTypePlan(Type type)
        {
            var plan = _typePlanCache.get(type);
            if (Script.IsDefined(plan))
                return plan!;

            plan = new TypePlan(type);
            _typePlanCache.set(type, plan);
            return plan;
        }
    }
}
