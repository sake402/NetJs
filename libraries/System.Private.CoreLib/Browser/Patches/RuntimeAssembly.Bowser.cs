using NetJs;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Reflection.Metadata;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks.Sources;
using Window;

namespace System.Reflection
{
    [NetJs.ForcePartial(typeof(RuntimeAssembly))]
    [NetJs.Boot]
    //[NetJs.Reflectable(false)]
    internal sealed partial class RuntimeAssembly_Partial : ForcedPartialBase<RuntimeAssembly>
    {
        [NetJs.NativeDelegate]
        [NetJs.External]
        internal delegate void OnCompleted();

        internal RuntimeModule_Partial _module;
        internal RuntimeType[] _types = [];
        internal RuntimeType[] _instantiatedGenericTypes = [];
        internal AssemblyModel _model;
        uint _nextTypeHandle = 0x4000;
        static internal int isInTypeCreate;

        public RuntimeAssembly_Partial(AssemblyModel model, string assemblyName)
        {
            NetJs.Script.Write("this.{nameof(RuntimeAssembly._mono_assembly)} = model.h");
            this._model = model;
            _module = new RuntimeModule_Partial(this);
            if (model.AssemblyFlags.TypeHasFlag(AssemblyFlags.Entry))
                Assembly._entry = this.As<Assembly>();
            //_nextTypeHandle = _model.TypeNames.Length.As<uint>();
        }

        internal static TypeProxyHandler CreateTypeProxy(string referenceFullTypeName, string prototypeFullTypeName)
        {
            var proxyHandler = new TypeProxyHandler(referenceFullTypeName, prototypeFullTypeName);
            object? proxy = null;
            NetJs.Script.Write("proxy = new Proxy({}, proxyHandler)");
            return proxy.As<TypeProxyHandler>();
        }

        internal static NativeFunction<TypeProxyHandler> CreateGenericTypeProxy(string referenceFullTypeName, string prototypeFullTypeName)
        {
            TypeProxyHandler? _handler = null;
            NativeFunction<TypeProxyHandler> deferedType = () =>
            {
                return _handler ??= CreateTypeProxy(referenceFullTypeName, prototypeFullTypeName);
            };
            deferedType.As<object>()[Constants.AssemblyTypeProxyName] = true.As<object>();
            return deferedType;
        }

        /// <summary>
        /// Define a proxy to a type/prototype not yet created. 
        /// </summary>
        /// <param name="referenceFullTypeName"></param>
        /// <param name="prototypeFullTypeName"></param>
        [NetJs.Name(NetJs.Constants.AssemblyTypeProxyName)]
        void TypeProxy(string referenceFullTypeName, string prototypeFullTypeName)
        {
            if (!AppDomain.GlobalPrototypeRegistry.ContainsKey(referenceFullTypeName))
            {
                var normalizedMetadataFullTypeName = GetJsName(referenceFullTypeName);
                bool isGenericDefinition = referenceFullTypeName.NativeEndsWith(">") || referenceFullTypeName.NativeEndsWith("$");
                var proxy = isGenericDefinition ? CreateGenericTypeProxy(referenceFullTypeName, prototypeFullTypeName).As<TypeProxyHandler>() : CreateTypeProxy(referenceFullTypeName, prototypeFullTypeName);
                //AppDomain.GlobalPrototypeRegistry.SetNested(metadataFullTypeName, proxy.As<TypePrototype>(), state: (object?)null);
                AppDomain.GlobalPrototypeRegistry.SetNested(normalizedMetadataFullTypeName, proxy.As<TypePrototype>(), state: (object?)null);
                if (isGenericDefinition)
                    AppDomain.GlobalPrototypeRegistry[referenceFullTypeName] = proxy.As<TypePrototype>();
            }
        }

        internal ulong CreateTypeHandle()
        {
            var handle = ((_model.Handle.As<uint>() << ReflectionHandleExtension.AssemblyShift) | (_nextTypeHandle << ReflectionHandleExtension.TypeShift)) >>> 0;
            Debug.Assert(handle > 0);
            //_model.TypeNames.Push(typeName);
            _nextTypeHandle++;
            Debug.Assert(_nextTypeHandle < 0xFFFFF);
            return handle.As<ulong>();
        }

        internal void NewTypeHandle(TypePrototype prototype)
        {
            prototype.TypeHandle = CreateTypeHandle();
            //Now that we changed the handle, some metadata field may be referencing this handle, we need to rebuild the metadata
            prototype.MetadataBackingField = null;
        }

        TypeModel GetModel(TypePrototype prototype, TypePrototype? parent = null)
        {
            //var localAssemblyTypeName = prototype.FullName;
            //if (localAssemblyTypeName.NativeStartsWith("$"))
            //{
            //    var firstDot = localAssemblyTypeName.NativeIndexOf(".");
            //    localAssemblyTypeName = localAssemblyTypeName.NativeSubstring(firstDot + 1);
            //}
            TypeModel? typeMetadata = prototype.Metadata ?? null;
            //unchecked
            //{
            //    typeMetadata = _model.Types?.Filter(t =>
            //    {
            //        if (NetJs.Script.IsUndefinedOrNull(t.Handle))
            //            return false;
            //        return _model.TypeNames[t.Handle.As<uint>().GetTypeHandle()].NativeEquals(localAssemblyTypeName);
            //    })[0];
            //}
            //type has no metadata exported, create one
            if (NetJs.Script.IsUndefinedOrNull(typeMetadata))
            {
                //prototype.TypeHandle = CreateTypeHandle();
                //var pth = prototype.FullName.Split('.');
                //var pth = prototype.FullName.NativeSplit(".");
                typeMetadata = new TypeModel
                {
                    //Flags = prototype.Flags,
                    //Name = pth[pth.Length - 1],
                    Handle = NetJs.Script.IsDefined(prototype.TypeHandle) ? prototype.TypeHandle : CreateTypeHandle()
                };
            }
            //A nested class within a generic class should obtain a new type handle different from the type inside the generic type definition
            var isNestedClass = prototype.Flags.TypeHasFlag(TypeFlagsModel.IsNested);
            if (isNestedClass && NetJs.Script.IsDefined(parent) && NetJs.Script.IsDefined(parent!.Arguments))
            {
                NewTypeHandle(prototype);
            }
            return typeMetadata!;
        }

        string GetJsName(string metadataFullTypeName)
        {
            return metadataFullTypeName.NativeReplaceAll("<", "$").NativeReplaceAll(",", "$").NativeReplaceAll(">", "$");
        }

        [NetJs.Name(NetJs.Constants.AssemblyStructName)]
        NetJs.Union<TypePrototype, TypePrototypeProvider> DefineStruct(string metadataFullTypeName, TypePrototypeProvider provider)
        {
            return DefineType(metadataFullTypeName, provider, TypeFlagsModel.IsValueType);
        }

        [NetJs.Name(NetJs.Constants.AssemblyNestedStructName)]
        NetJs.Union<TypePrototype, TypePrototypeProvider> DefineNestedStruct(string metadataFullTypeName, TypePrototypeProvider provider, TypePrototype parent, NativeAction<Union<TypePrototype, TypePrototypeProvider>>? typePrototypeSink = null)
        {
            return DefineType(metadataFullTypeName, provider, TypeFlagsModel.IsValueType | TypeFlagsModel.IsNested, parent, typePrototypeSink);
        }

        [NetJs.Name(NetJs.Constants.AssemblyNestedClassName)]
        NetJs.Union<TypePrototype, TypePrototypeProvider> DefineNestedClass(string metadataFullTypeName, TypePrototypeProvider provider, TypePrototype parent, NativeAction<Union<TypePrototype, TypePrototypeProvider>>? typePrototypeSink = null)
        {
            return DefineType(metadataFullTypeName, provider, TypeFlagsModel.IsNested, parent, typePrototypeSink);
        }

        //SimpleDictionary<Union<TypePrototype, TypePrototypeProvider>>? prototypeRegistry;
        //TypePrototype[]? genericTypes;
        [NetJs.Name(NetJs.Constants.AssemblyDefineClassName)]
        internal NetJs.Union<TypePrototype, TypePrototypeProvider> DefineType(
            string referenceFullTypeName,
            TypePrototypeProvider provider,
            TypeFlagsModel flags,
            TypePrototype? parent = null,
            NativeAction<Union<TypePrototype, TypePrototypeProvider>>? typePrototypeSink = null)
        {
            if (NetJs.Script.IsUndefined(flags))
                flags = TypeFlagsModel.None;
            //provider.As<TypePrototype>().MetadataFullName = fullTypeName;
            var jsName = GetJsName(referenceFullTypeName);
            //bool isNestedClass = Constants.NestedClassAsNestedStaticObject && typeMetadata!.Flags.TypeHasFlag(TypeFlagsModel.IsNested);
            //if (_isCompleted) //if the assembly was marked completed, any other class defined after that is a nested class
            var isNestedClass = flags.TypeHasFlag(TypeFlagsModel.IsNested);
            if (!isNestedClass)
                isInTypeCreate++;
            var prototypeRegistry = AppDomain.GlobalPrototypeRegistry;
            //Dont try reading namespace for nested types, it will return the nested static method/property within the containing class anyway, and get recursive
            var existing = !isNestedClass ? prototypeRegistry.GetNested(jsName) : null;
            if (NetJs.Script.IsDefined(existing))
            {
                //if we have created a typestub, this is existing as Proxy type with handler TypeProxyHandler, now we have its prototype
#pragma warning disable CS0184 // 'is' expression's given expression is never of the provided type
                //if (!(existing is TypeProxyHandler))
                if (!(NetJs.Script.Write<bool>("existing.$isProxy === true")) && NetJs.Script.TypeOf(existing).NativeNotEquals("function"))
                    return existing!;
#pragma warning restore CS0184 // 'is' expression's given expression is never of the provided type
            }

            var len = referenceFullTypeName.Length;
            var lastChar = len > 0 ? referenceFullTypeName.NativeCharCodeAt(len - 1) : '\0';
            var isGenericDefinition = (lastChar == '$' || lastChar == '>');
            //||
            //    metadataFullTypeName.NativeSplit(".").Some(e => e.NativeEndsWith("$") || e.NativeEndsWith(">"));

            //If this type depends on itself, its proxy was created before we even run DefineType, otherwize create a new proxy for it,
            //and pass the proxy into the provider as $self so it can be used in the type definition,
            //and later we will update the proxy with the real type and prototype
            var selfProxy = NetJs.Script.TypeOf(existing).NativeEquals("function") ?
                existing.As<NativeFunction<TypeProxyHandler>>()() :
                existing.As<TypeProxyHandler>() ?? (!isGenericDefinition ? CreateTypeProxy(referenceFullTypeName, referenceFullTypeName) : null);
            var genericTypes = AppDomain.GenericTypeParameters;
            var genericProvider = isGenericDefinition ? provider.As<GenericTypePrototypeProvider>() : null;
            //TypePrototype prototype = !isGenericDefinition ? provider(selfProxy!, null, null) : NetJs.Script.Write<TypePrototype>("provider.apply(null, genericTypes)");
            TypePrototype prototype;
            if (!isGenericDefinition)
            {
                prototype = provider(selfProxy!);
            }
            else
            {
                var paramCount = NetJs.Script.Write<int>("genericProvider.length");
                unchecked
                {
                    //Fast paths with known arguments
                    if (paramCount == 0)
                    {
                        prototype = genericProvider();
                    }
                    else if (paramCount == 1)
                    {
                        prototype = genericProvider(genericTypes[0]);
                    }
                    else if (paramCount == 2)
                    {
                        prototype = genericProvider(genericTypes[0], genericTypes[1]);
                    }
                    else if (paramCount == 3)
                    {
                        prototype = genericProvider(genericTypes[0], genericTypes[1], genericTypes[2]);
                    }
                    else if (paramCount == 4)
                    {
                        prototype = genericProvider(genericTypes[0], genericTypes[1], genericTypes[2], genericTypes[3]);
                    }
                    else if (paramCount == 5)
                    {
                        prototype = genericProvider(genericTypes[0], genericTypes[1], genericTypes[2], genericTypes[3], genericTypes[4]);
                    }
                    else if (paramCount == 6)
                    {
                        prototype = genericProvider(genericTypes[0], genericTypes[1], genericTypes[2], genericTypes[3], genericTypes[4], genericTypes[5]);
                    }
                    else if (paramCount == 7)
                    {
                        prototype = genericProvider(genericTypes[0], genericTypes[1], genericTypes[2], genericTypes[3], genericTypes[4], genericTypes[5], genericTypes[6]);
                    }
                    else if (paramCount == 8)
                    {
                        prototype = genericProvider(genericTypes[0], genericTypes[1], genericTypes[2], genericTypes[3], genericTypes[4], genericTypes[5], genericTypes[6], genericTypes[7]);
                    }
                    else
                    {
                        //Slower but will rarely be used
                        var args = NetJs.Script.NewArray<object>(paramCount);
                        for (int i = 0; i < paramCount; i++)
                        {
                            unchecked
                            {
                                args[i] = genericTypes[i];
                            }
                        }
                        prototype = NetJs.Script.Write<TypePrototype>("genericProvider.apply(null, args)");
                        //prototype = NetJs.Script.Write<TypePrototype>("genericProvider( ...genericTypes.slice(0, paramCount))");
                    }
                }
            }
            if (selfProxy is not null && selfProxy.As<TypeProxyHandler>().PrototypeFullName is null)
                selfProxy.As<TypeProxyHandler>().PrototypeFullName = prototype.FullName;
            //prototype.MetadataFullName = metadataFullTypeName;
            //TypeModel typeMetadata = GetModel(prototype, parent);
            flags = prototype.Flags;
            bool isInterface = prototype.Kind == TypeKindModel.Interface;
            bool isInterfaceMixin = isInterface && NetJs.Script.Write<int>("provider.length") >= 2;
            RuntimeType? type = null;
            //if this type is a nested type withing a generic type, it needs a new runtime handle, just like its instantiated generic parent
            if (isNestedClass && flags.TypeHasFlag(TypeFlagsModel.IsGenericType))
            {
                NewTypeHandle(prototype);
                //typeMetadata = prototype.Metadata!;
            }
            if (isInterfaceMixin)
            {
                type = RuntimeType.Create(THIS, prototype, referenceFullTypeName, genericProvider);
            }
            else if (isGenericDefinition)
            {
                type = RuntimeType.Create(THIS, prototype, referenceFullTypeName, genericProvider);
            }
            else
            {
                type = RuntimeType.Create(THIS, prototype, referenceFullTypeName, null);
            }
            //Now that we have the concrete type and some js closure already holds the stub/proxy
            //Supply the real things to the proxy so it can forward it as neccessary
            if (selfProxy != null)
            {
                selfProxy.TargetType = type;
                selfProxy.Prototype = prototype;
            }
            if (NetJs.Script.IsDefined(existing))
            {
                //existing.As<TypeProxyHandler>().TargetType = type;
                //existing.As<TypeProxyHandler>().Prototype = prototype;
                //remove the typeStub just before we insert the real type
                prototypeRegistry.RemoveNested(jsName);
            }
            //bool typeCompleted = false;
            //dont try so set inner types, they are managed and readonly static within the containing type
            if (!isNestedClass)
            {
                static NativeFunction<Union<TypePrototype, TypePrototypeProvider>, TypePrototype, bool>? create_type_completer(RuntimeType type, RuntimeAssembly_Partial assembly)
                {
                    bool type_completer(Union<TypePrototype, TypePrototypeProvider> _, TypePrototype prototype)
                    {
                        //if (RuntimeType.isGettingTypeMetadata > 0) //do not run static ctor simply because we are getting another type metadata
                        //return false;
                        if (isInTypeCreate > 0) //do not run static ctor simply because we inherit from a class
                            return false;
                        var handle = prototype.TypeHandle;
                        NetJs.Script.Write($"//--TRIMMABLE-BOUNDARY-START(TRACE)");
                        NetJs.Script.Write($"{Constants.GlobalName}.{Constants.TraceEntryName}(handle)");
                        NetJs.Script.Write($"//--TRIMMABLE-BOUNDARY-END(TRACE)");
                        if (assembly._isCompleted && !type._isCompleted)
                        {
                            type.Complete();
                        }
                        return type._isCompleted;
                    }
                    return type_completer;
                }
                //Dont initialize type until they are actually accessed
                //Dont static initialize open generic types
                prototypeRegistry.SetNested(jsName, isGenericDefinition ? provider : prototype, onAccess: create_type_completer(type, this), state: prototype);
            }
            //if (!isInterfaceMixin && !isGenericDefinition)
            //AppDomain.SetupDefaults(type);
            if (NetJs.Script.IsDefined(typePrototypeSink))
            {
                if (!isGenericDefinition)
                    typePrototypeSink!(prototype!);
                else
                    typePrototypeSink!(provider);
            }
            if (isNestedClass)
            {
                if (prototype != null && NetJs.Script.IsDefined(parent))
                {
                    prototype.Parent = parent;
                }
                //Initialize nested types immedialty. If we are creating it, it means we already access it
                RegisterCompletionNotification(type);
            }
            if (!isInterfaceMixin && !isGenericDefinition && prototype != null)
            {
                //if (NetJs.Script.IsDefined(prototype[Constants.ExportMethodName]))
                //{
                prototype.DoExports();
                //}
            }
            if (!isNestedClass)
                isInTypeCreate--;
            return (!isGenericDefinition ? prototype : null) ?? provider.As<TypePrototype>();
        }

        internal static string InsertGenericNames(string fullTypeName, string[] genericArguments)
        {
            unchecked
            {
                var len = fullTypeName.Length;
                if (len == 0 || fullTypeName.NativeCharCodeAt(len - 1) != '>')
                    throw new InvalidOperationException();
                int indexOfLessThan = -1;
                for (int i = len - 2; i >= 0 && i >= len - 32; i--)
                {
                    if (fullTypeName.NativeCharCodeAt(i) == '<')
                    {
                        indexOfLessThan = i;
                        break;
                    }
                }
                //var indexOfLessThan = fullTypeName.NativeLastIndexOf("<");
                if (indexOfLessThan == -1)
                {
                    throw new InvalidOperationException();
                }
                int nArgs = len - indexOfLessThan - 1;
                if (nArgs != genericArguments.Length)
                    throw new InvalidOperationException("Number of generic arguments doesnt match");

                string joined;
                var lenArgs = genericArguments.Length;

                if (lenArgs == 1)
                {
                    joined = genericArguments[0];
                }
                else if (lenArgs == 2)
                {
                    joined = genericArguments[0] + "," + genericArguments[1];
                }
                else if (lenArgs == 3)
                {
                    joined = genericArguments[0] + "," + genericArguments[1] + "," + genericArguments[2];
                }
                else
                {
                    joined = genericArguments.join(","); // Fallback for deep generics
                }
                return $"{fullTypeName.NativeSubstring(0, indexOfLessThan)}<{joined}>";
            }
        }

        void try_complete(TypePrototype prototype)
        {
            if (isInTypeCreate == 0)
            {
                var isProxy = prototype[NetJs.Constants.IsProxy].As<bool>() == true;
                if (!isProxy)
                {
                    var type = prototype.Type.As<RuntimeType>();
                    if (NetJs.Script.IsDefined(type) && !type._isCompleted)
                        type.Complete();
                }
            }
        }

        Map<string, TypePrototype> mixed = new();
        [NetJs.Name("$mix")]
        internal TypePrototype Mixin(string referenceFullName, TypePrototype[] genericArguments, TypePrototype? mix, TypePrototypeProvider getPrototype, NativeAction<TypePrototype>? beforeComplete = null)
        {
            //static bool endsWithGenericId(string fullName)
            //{
            //    var len = fullName.Length;
            //    if (len < 2)
            //        return false;
            //    var lastChar = fullName.NativeCharCodeAt(len - 1);
            //    var beforeLastChar = fullName.NativeCharCodeAt(len - 2);
            //    return lastChar == '>' && (beforeLastChar == '<' || beforeLastChar == ',');
            //    //return fullName.NativeEndsWith("<>") || fullName.NativeEndsWith(",>");
            //}
            //static bool IsGenericTypeDefinition(TypePrototype t)
            //{
            //    //It is very much possible that the t(TypePrototype) we have here is actually a System.Type, if we had created a stub of it that isn't replace yet
            //    //But we can be very sure it isn't a generic type
            //    //#pragma warning disable CS0184 // 'is' expression's given expression is never of the provided type
            //    //                if (t is Type)
            //    //                {
            //    //                    //the only thing the stub has at this point is just its fullName
            //    //                    return endsWithGenericId(t.As<Type>().FullName!);
            //    //                }
            //    //#pragma warning restore CS0184 // 'is' expression's given expression is never of the provided type
            //    return t.IsGenericParameter() || endsWithGenericId(t.FullName);
            //    //return !t.Type!.IsGenericTypeDefinition;
            //}
            unchecked
            {
                string cacheKey;
                //string fullNameWithGenericArguments = metadataFullTypeName;
                string referenceFullNameWithGenericArguments = referenceFullName;
                var argLen = genericArguments.Length;
                bool hasNonGenericDef = false;
                if (argLen > 0)
                {
                    //string[] fullNames = NetJs.Script.NewArray<string>(argLen);
                    string[] metadataFullNames = NetJs.Script.NewArray<string>(argLen);

                    for (int i = 0; i < argLen; i++)
                    {
                        var arg = genericArguments[i];
                        var isGenericTypeParam = arg.IsGenericParameter();
                        //fullNames[i] = m.FullName ?? "";
                        if (isGenericTypeParam)
                        {
                            metadataFullNames[i] = "";
                        }
                        else
                        {
                            metadataFullNames[i] = arg.MetadataFullName ?? "";
                        }
                        if (!hasNonGenericDef && !isGenericTypeParam)
                        {
                            hasNonGenericDef = true;
                        }
                    }

                    // Apply string construction only once 
                    referenceFullNameWithGenericArguments = InsertGenericNames(referenceFullName, metadataFullNames);
                    cacheKey = referenceFullNameWithGenericArguments;

                    //fullNameWithGenericArguments = InsertGenericNames(metadataFullTypeName, genericArguments.Map(m => m?.FullName ?? ""));
                    //metadataFullNameWithGenericArguments = InsertGenericNames(metadataFullTypeName, genericArguments.Map(m =>
                    //{
                    //    if (m.IsGenericParameter())
                    //        return "";
                    //    return m?.MetadataFullName ?? "";
                    //}));
                    //cacheKey = metadataFullNameWithGenericArguments;
                    if (NetJs.Script.IsDefined(mix))
                    {
                        cacheKey += "+" + mix!.MetadataFullName;
                    }
                }
                else
                {
                    cacheKey = referenceFullName;
                    if (NetJs.Script.IsDefined(mix))
                        cacheKey += "+" + mix!.MetadataFullName;
                }
                var prototypeRegistry = AppDomain.GlobalPrototypeRegistry;
                TypePrototype prototype = mixed.get(cacheKey) ?? prototypeRegistry[cacheKey].As<TypePrototype>();
                bool isTypeProxy = false;
                TypeProxyHandler? selfProxy = null;
                //use the default proxy only if the type we are mixing for is a generic definition, otherwise we need to create a new proxy for it
                if (!hasNonGenericDef && NetJs.Script.IsDefined(prototype))
                {
                    isTypeProxy = prototype[NetJs.Constants.AssemblyTypeProxyName].As<bool>() == true;
                    if (isTypeProxy)
                    {
                        selfProxy = prototype.As<NativeFunction<TypeProxyHandler>>()();
                        prototype = null!;
                    }
                }
                if (!NetJs.Script.IsDefined(prototype))
                {
                    //If the type we are mixing for depends on itself, we need to pass this into the getPrototype so it can be used in the mixin definition
                    selfProxy ??= CreateTypeProxy(referenceFullNameWithGenericArguments, referenceFullNameWithGenericArguments);
                    prototypeRegistry[cacheKey] = selfProxy.As<TypePrototype>(); //In case the getPrototype below recurse back to this same type, delegate it to the selfProxy first
                    mixed.set(cacheKey, selfProxy.As<TypePrototype>());
                    prototype = getPrototype(selfProxy);
                    prototypeRegistry[cacheKey] = prototype;
                    mixed.set(cacheKey, prototype);
                    //this is a new class prototype, define its System.Type if any of the typArgument is not a genericName
                    if (argLen > 0 && hasNonGenericDef)
                    {
                        var genericType = AppDomain.GlobalTypeRegistry[referenceFullName];
                        RuntimeType[] typesList = NetJs.Script.NewArray<RuntimeType>(argLen);
                        for (int i = 0; i < argLen; i++)
                        {
                            typesList[i] = genericArguments[i].Type.As<RuntimeType>()!;
                        }
                        var newType = genericType.MakeGenericTypeInternal(typesList, prototype, referenceFullNameWithGenericArguments);
                        selfProxy.TargetType = newType;
                        selfProxy.Prototype = prototype;
                        AppDomain.GlobalTypeRegistry[referenceFullNameWithGenericArguments!] = newType;
                    }
                }
                if (NetJs.Script.IsDefined(beforeComplete))
                {
                    beforeComplete!(prototype);
                }
                try_complete(prototype);
                return prototype;
            }
        }

        [NetJs.Name(NetJs.Constants.InterfaceMixin)]
        TypePrototype InterfaceMixin(string metadataFullTypeName, TypePrototype[] mixes, TypePrototypeProvider getPrototype)
        {
            if (mixes.Length != 1)
                throw new InvalidOperationException("Interface mixin must be 1");
            unchecked
            {
                return Mixin(metadataFullTypeName, [], mixes[0], getPrototype);
            }
        }

        [NetJs.Name(NetJs.Constants.GenericInterfaceMixin)]
        TypePrototype GenericInterfaceMixin(string metadataFullTypeName, TypePrototype[] mixes, TypePrototypeProvider getPrototype)
        {
            if (mixes.Length < 2)
                throw new InvalidOperationException("Generic Interface mixin must be at least 2");
            unchecked
            {
                return Mixin(metadataFullTypeName, mixes.slice(0, mixes.Length - 1).As<TypePrototype[]>(), mixes[mixes.Length - 1], getPrototype);
            }
        }

        Map<string, Map<TypePrototype, TypePrototype>> _1TGenericCache = new();
        Map<string, Map<TypePrototype, Map<TypePrototype, TypePrototype>>> _2TGenericCache = new();
        Map<string, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, TypePrototype>>>> _3TGenericCache = new();
        Map<string, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, TypePrototype>>>>> _4TGenericCache = new();
        Map<string, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, TypePrototype>>>>>> _5TGenericCache = new();
        Map<string, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, TypePrototype>>>>>>> _6TGenericCache = new();
        Map<string, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, TypePrototype>>>>>>>> _7TGenericCache = new();
        Map<string, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, TypePrototype>>>>>>>>> _8TGenericCache = new();

        [NetJs.Name(NetJs.Constants.GenericType + "1")]
        internal TypePrototype GenericType1(string metadataFullTypeName, TypePrototype genericArg, TypePrototypeProvider getPrototype)
        {
            Map<TypePrototype, TypePrototype>? _1;
            if ((_1 = _1TGenericCache.get(metadataFullTypeName) ?? null) == null)
                _1TGenericCache.set(metadataFullTypeName, _1 = new());
            else
            {
                var existing = _1.get(genericArg) ?? null;
                if (existing != null)
                {
                    try_complete(existing);
                    return existing;
                }
            }

            var type = Mixin(metadataFullTypeName, [genericArg], null, getPrototype, beforeComplete: (type) => _1.set(genericArg, type));
            //_1.set(genericArg, type);
            return type;
        }

        [NetJs.Name(NetJs.Constants.GenericType + "2")]
        internal TypePrototype GenericType2(string metadataFullTypeName, TypePrototype genericArg1, TypePrototype genericArg2, TypePrototypeProvider getPrototype)
        {
            Map<TypePrototype, Map<TypePrototype, TypePrototype>>? _1;
            if ((_1 = _2TGenericCache.get(metadataFullTypeName) ?? null) == null)
                _2TGenericCache.set(metadataFullTypeName, _1 = new());

            Map<TypePrototype, TypePrototype>? _2;
            if ((_2 = _1.get(genericArg1) ?? null) == null)
                _1.set(genericArg1, _2 = new());
            else
            {
                var existing = _2.get(genericArg2) ?? null;
                if (existing != null)
                {
                    try_complete(existing);
                    return existing;
                }
            }

            var type = Mixin(metadataFullTypeName, [genericArg1, genericArg2], null, getPrototype, beforeComplete: (type) => _2.set(genericArg2, type));
            return type;
        }

        [NetJs.Name(NetJs.Constants.GenericType + "3")]
        internal TypePrototype GenericType3(string metadataFullTypeName, TypePrototype genericArg1, TypePrototype genericArg2, TypePrototype genericArg3, TypePrototypeProvider getPrototype)
        {
            Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, TypePrototype>>>? _1;
            if ((_1 = _3TGenericCache.get(metadataFullTypeName) ?? null) == null)
                _3TGenericCache.set(metadataFullTypeName, _1 = new());

            Map<TypePrototype, Map<TypePrototype, TypePrototype>>? _2;
            if ((_2 = _1.get(genericArg1) ?? null) == null)
                _1.set(genericArg1, _2 = new());

            Map<TypePrototype, TypePrototype>? _3;
            if ((_3 = _2.get(genericArg2) ?? null) == null)
                _2.set(genericArg2, _3 = new());
            else
            {
                var existing = _3.get(genericArg3) ?? null;
                if (existing != null)
                {
                    try_complete(existing);
                    return existing;
                }
            }

            var type = Mixin(metadataFullTypeName, [genericArg1, genericArg2, genericArg3], null, getPrototype, beforeComplete: (type) => _3.set(genericArg3, type));
            return type;
        }

        [NetJs.Name(NetJs.Constants.GenericType + "4")]
        internal TypePrototype GenericType4(string metadataFullTypeName, TypePrototype genericArg1, TypePrototype genericArg2, TypePrototype genericArg3, TypePrototype genericArg4, TypePrototypeProvider getPrototype)
        {
            Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, TypePrototype>>>>? _1;
            if ((_1 = _4TGenericCache.get(metadataFullTypeName) ?? null) == null)
                _4TGenericCache.set(metadataFullTypeName, _1 = new());

            Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, TypePrototype>>>? _2;
            if ((_2 = _1.get(genericArg1) ?? null) == null)
                _1.set(genericArg1, _2 = new());

            Map<TypePrototype, Map<TypePrototype, TypePrototype>>? _3;
            if ((_3 = _2.get(genericArg2) ?? null) == null)
                _2.set(genericArg2, _3 = new());

            Map<TypePrototype, TypePrototype>? _4;
            if ((_4 = _3.get(genericArg3) ?? null) == null)
                _3.set(genericArg3, _4 = new());
            else
            {
                var existing = _4.get(genericArg4) ?? null;
                if (existing != null)
                {
                    try_complete(existing);
                    return existing;
                }
            }

            var type = Mixin(metadataFullTypeName, [genericArg1, genericArg2, genericArg3, genericArg4], null, getPrototype, beforeComplete: (type) => _4.set(genericArg4, type));
            return type;
        }

        [NetJs.Name(NetJs.Constants.GenericType + "5")]
        internal TypePrototype GenericType5(string metadataFullTypeName, TypePrototype genericArg1, TypePrototype genericArg2, TypePrototype genericArg3, TypePrototype genericArg4, TypePrototype genericArg5, TypePrototypeProvider getPrototype)
        {
            Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, TypePrototype>>>>>? _1;
            if ((_1 = _5TGenericCache.get(metadataFullTypeName) ?? null) == null)
                _5TGenericCache.set(metadataFullTypeName, _1 = new());

            Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, TypePrototype>>>>? _2;
            if ((_2 = _1.get(genericArg1) ?? null) == null)
                _1.set(genericArg1, _2 = new());

            Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, TypePrototype>>>? _3;
            if ((_3 = _2.get(genericArg2) ?? null) == null)
                _2.set(genericArg2, _3 = new());

            Map<TypePrototype, Map<TypePrototype, TypePrototype>>? _4;
            if ((_4 = _3.get(genericArg3) ?? null) == null)
                _3.set(genericArg3, _4 = new());

            Map<TypePrototype, TypePrototype>? _5;
            if ((_5 = _4.get(genericArg4) ?? null) == null)
                _4.set(genericArg4, _5 = new());
            else
            {
                var existing = _5.get(genericArg5) ?? null;
                if (existing != null)
                {
                    try_complete(existing);
                    return existing;
                }
            }

            var type = Mixin(metadataFullTypeName, [genericArg1, genericArg2, genericArg3, genericArg4, genericArg5], null, getPrototype, beforeComplete: (type) => _5.set(genericArg5, type));
            return type;
        }

        [NetJs.Name(NetJs.Constants.GenericType + "6")]
        internal TypePrototype GenericType6(string metadataFullTypeName, TypePrototype genericArg1, TypePrototype genericArg2, TypePrototype genericArg3, TypePrototype genericArg4, TypePrototype genericArg5, TypePrototype genericArg6, TypePrototypeProvider getPrototype)
        {
            Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, TypePrototype>>>>>>? _1;
            if ((_1 = _6TGenericCache.get(metadataFullTypeName) ?? null) == null)
                _6TGenericCache.set(metadataFullTypeName, _1 = new());

            Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, TypePrototype>>>>>? _2;
            if ((_2 = _1.get(genericArg1) ?? null) == null)
                _1.set(genericArg1, _2 = new());

            Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, TypePrototype>>>>? _3;
            if ((_3 = _2.get(genericArg2) ?? null) == null)
                _2.set(genericArg2, _3 = new());

            Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, TypePrototype>>>? _4;
            if ((_4 = _3.get(genericArg3) ?? null) == null)
                _3.set(genericArg3, _4 = new());

            Map<TypePrototype, Map<TypePrototype, TypePrototype>>? _5;
            if ((_5 = _4.get(genericArg4) ?? null) == null)
                _4.set(genericArg4, _5 = new());

            Map<TypePrototype, TypePrototype>? _6;
            if ((_6 = _5.get(genericArg5) ?? null) == null)
                _5.set(genericArg5, _6 = new());
            else
            {
                var existing = _6.get(genericArg6) ?? null;
                if (existing != null)
                {
                    try_complete(existing);
                    return existing;
                }
            }

            var type = Mixin(metadataFullTypeName, [genericArg1, genericArg2, genericArg3, genericArg4, genericArg5, genericArg6], null, getPrototype, beforeComplete: (type) => _6.set(genericArg6, type));
            return type;
        }

        [NetJs.Name(NetJs.Constants.GenericType + "7")]
        internal TypePrototype GenericType7(string metadataFullTypeName, TypePrototype genericArg1, TypePrototype genericArg2, TypePrototype genericArg3, TypePrototype genericArg4, TypePrototype genericArg5, TypePrototype genericArg6, TypePrototype genericArg7, TypePrototypeProvider getPrototype)
        {
            Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, TypePrototype>>>>>>>? _1;
            if ((_1 = _7TGenericCache.get(metadataFullTypeName) ?? null) == null)
                _7TGenericCache.set(metadataFullTypeName, _1 = new());

            Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, TypePrototype>>>>>>? _2;
            if ((_2 = _1.get(genericArg1) ?? null) == null)
                _1.set(genericArg1, _2 = new());

            Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, TypePrototype>>>>>? _3;
            if ((_3 = _2.get(genericArg2) ?? null) == null)
                _2.set(genericArg2, _3 = new());

            Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, TypePrototype>>>>? _4;
            if ((_4 = _3.get(genericArg3) ?? null) == null)
                _3.set(genericArg3, _4 = new());

            Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, TypePrototype>>>? _5;
            if ((_5 = _4.get(genericArg4) ?? null) == null)
                _4.set(genericArg4, _5 = new());

            Map<TypePrototype, Map<TypePrototype, TypePrototype>>? _6;
            if ((_6 = _5.get(genericArg5) ?? null) == null)
                _5.set(genericArg5, _6 = new());

            Map<TypePrototype, TypePrototype>? _7;
            if ((_7 = _6.get(genericArg6) ?? null) == null)
                _6.set(genericArg6, _7 = new());
            else
            {
                var existing = _7.get(genericArg7) ?? null;
                if (existing != null)
                {
                    try_complete(existing);
                    return existing;
                }
            }

            var type = Mixin(metadataFullTypeName, [genericArg1, genericArg2, genericArg3, genericArg4, genericArg5, genericArg6, genericArg7], null, getPrototype, beforeComplete: (type) => _7.set(genericArg7, type));
            return type;
        }

        [NetJs.Name(NetJs.Constants.GenericType + "8")]
        internal TypePrototype GenericType8(string metadataFullTypeName, TypePrototype genericArg1, TypePrototype genericArg2, TypePrototype genericArg3, TypePrototype genericArg4, TypePrototype genericArg5, TypePrototype genericArg6, TypePrototype genericArg7, TypePrototype genericArg8, TypePrototypeProvider getPrototype)
        {
            Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, TypePrototype>>>>>>>>? _1;
            if ((_1 = _8TGenericCache.get(metadataFullTypeName) ?? null) == null)
                _8TGenericCache.set(metadataFullTypeName, _1 = new());

            Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, TypePrototype>>>>>>>? _2;
            if ((_2 = _1.get(genericArg1) ?? null) == null)
                _1.set(genericArg1, _2 = new());

            Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, TypePrototype>>>>>>? _3;
            if ((_3 = _2.get(genericArg2) ?? null) == null)
                _2.set(genericArg2, _3 = new());

            Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, TypePrototype>>>>>? _4;
            if ((_4 = _3.get(genericArg3) ?? null) == null)
                _3.set(genericArg3, _4 = new());

            Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, TypePrototype>>>>? _5;
            if ((_5 = _4.get(genericArg4) ?? null) == null)
                _4.set(genericArg4, _5 = new());

            Map<TypePrototype, Map<TypePrototype, Map<TypePrototype, TypePrototype>>>? _6;
            if ((_6 = _5.get(genericArg5) ?? null) == null)
                _5.set(genericArg5, _6 = new());

            Map<TypePrototype, Map<TypePrototype, TypePrototype>>? _7;
            if ((_7 = _6.get(genericArg6) ?? null) == null)
                _6.set(genericArg6, _7 = new());

            Map<TypePrototype, TypePrototype>? _8;
            if ((_8 = _7.get(genericArg7) ?? null) == null)
                _7.set(genericArg7, _8 = new());
            else
            {
                var existing = _8.get(genericArg8) ?? null;
                if (existing != null)
                {
                    try_complete(existing);
                    return existing;
                }
            }

            var type = Mixin(metadataFullTypeName, [genericArg1, genericArg2, genericArg3, genericArg4, genericArg5, genericArg6, genericArg7, genericArg8], null, getPrototype, beforeComplete: (type) => _8.set(genericArg8, type));
            return type;
        }

        [NetJs.Name(NetJs.Constants.GenericType)]
        internal TypePrototype GenericType(string metadataFullTypeName, TypePrototype[] genericArgs, TypePrototypeProvider getPrototype)
        {
            unchecked
            {
                switch (genericArgs.Length)
                {
                    case 1:
                        return GenericType1(metadataFullTypeName, genericArgs[0], getPrototype);
                    case 2:
                        return GenericType2(metadataFullTypeName, genericArgs[0], genericArgs[1], getPrototype);
                    case 3:
                        return GenericType3(metadataFullTypeName, genericArgs[0], genericArgs[1], genericArgs[2], getPrototype);
                    case 4:
                        return GenericType4(metadataFullTypeName, genericArgs[0], genericArgs[1], genericArgs[2], genericArgs[3], getPrototype);
                    case 5:
                        return GenericType5(metadataFullTypeName, genericArgs[0], genericArgs[1], genericArgs[2], genericArgs[3], genericArgs[4], getPrototype);
                    case 6:
                        return GenericType6(metadataFullTypeName, genericArgs[0], genericArgs[1], genericArgs[2], genericArgs[3], genericArgs[4], genericArgs[5], getPrototype);
                    case 7:
                        return GenericType7(metadataFullTypeName, genericArgs[0], genericArgs[1], genericArgs[2], genericArgs[3], genericArgs[4], genericArgs[5], genericArgs[6], getPrototype);
                    case 8:
                        return GenericType8(metadataFullTypeName, genericArgs[0], genericArgs[1], genericArgs[2], genericArgs[3], genericArgs[4], genericArgs[5], genericArgs[6], genericArgs[7], getPrototype);
                }
            }
            return Mixin(metadataFullTypeName, genericArgs, null, getPrototype);
        }

        //        [NetJs.Name("$dlg")]
        //        TypePrototype Delegate(string fullTypeName, TypePrototype returnType, TypePrototype[] parameters)
        //        {
        //            var jsName = GetJsName(fullTypeName);
        //            var existing = AppDomain.GlobalPrototypeRegistry.GetNested(jsName);
        //            if (Script.IsDefined(existing))
        //            {
        //                //if we have created a typestub, this is existing as Proxy type with handler TypeProxyHandler, now we have its prototype
        //#pragma warning disable CS0184 // 'is' expression's given expression is never of the provided type
        //                //if (!(existing is TypeProxyHandler))
        //                if (!(Script.Write<bool>("existing.$isProxy === true")))
        //                    return existing.As<TypePrototype>()!;
        //#pragma warning restore CS0184 // 'is' expression's given expression is never of the provided type
        //            }
        //        }

        internal bool _isCompleted;
        internal OnCompleted[] onCompleted = [];

        internal void RegisterCompletionNotification(RuntimeType type)
        {
            if (_isCompleted && !type._isCompleted)
            {
                //if (isInTypeCreate == 0)
                type.Complete();
            }
            else
            {
                onCompleted.push(() =>
                {
                    if (!type._isCompleted)
                    {
                        type.Complete();
                    }
                });
            }
        }

        [NetJs.Name("$do_complete")]
        internal void Complete()
        {
            _isCompleted = true;
            onCompleted.forEach(o => o());
            onCompleted = null!;
        }


        internal RuntimeType? GetTypeInternal(string name, bool ignoreCase = false)
        {
            var firstComma = name.NativeIndexOf(",");
            if (firstComma >= 0)
            {
                var secondComma = name.NativeIndexOf(",", firstComma + 1);
                if (secondComma >= 0)
                {
                    //ignore the version, culture and token
                    name = name.NativeSubstring(0, secondComma);
                }
            }
            if (name.NativeEndsWith(", mscorlib"))
            {
                name = name.NativeSubstring(0, name.Length - 10) + ", System.Private.CoreLib";
            }
            var isAnonymous = name.NativeStartsWith("AnonymousType<");
            unchecked
            {
                if (!isAnonymous)
                {
                    for (int i = 0; i < _types.Length; i++)
                    {
                        var t = _types[i];
                        if (t.GetInternalFullName(false).NativeEquals(name) || t.GetInternalAssemblyQualifiedName().NativeEquals(name))
                        {
                            t.EnsureSelfInitialized();
                            return t;
                        }
                        if (ignoreCase)
                        {
                            if (t.GetInternalFullName(false).NativeToLower().NativeEquals(name) || t.GetInternalAssemblyQualifiedName().NativeToLower().NativeEquals(name))
                            {
                                t.EnsureSelfInitialized();
                                return t;
                            }
                        }
                    }
                }
                if (name[name.Length - 1] == '>')
                {
                    for (int i = 0; i < _instantiatedGenericTypes.Length; i++)
                    {
                        unchecked
                        {
                            var t = _instantiatedGenericTypes[i];
                            if (isAnonymous)
                            {
                                if (t._prototype.FullName == name)
                                {
                                    return t;
                                }
                            }
                            else
                            {
                                if (t.GetInternalFullName(false).NativeEquals(name) || t.GetInternalAssemblyQualifiedName().NativeEquals(name))
                                {
                                    t.EnsureSelfInitialized();
                                    return t;
                                }
                                if (ignoreCase)
                                {
                                    if (t.GetInternalFullName(false).NativeToLower().NativeEquals(name) || t.GetInternalAssemblyQualifiedName().NativeToLower().NativeEquals(name))
                                    {
                                        t.EnsureSelfInitialized();
                                        return t;
                                    }
                                }
                            }
                        }
                    }
                }
            }

            return null;
        }


        [NetJs.MemberReplace]
        private static void GetEntryPoint(QCallAssembly assembly, ObjectHandleOnStack res)
        {
            var massembly = assembly.QCallAssemblyHandleToRuntimeType().As<RuntimeAssembly_Partial>();
            var model = massembly._model;
            var method = (MethodInfo?)AppDomain.GetMember(model.Entry.As<uint>());
            res.GetObjectHandleOnStack<MethodInfo?>() = method;
        }

        [NetJs.MemberReplace]
        private static void GetManifestResourceNames(QCallAssembly assembly_h, ObjectHandleOnStack res)
        {
            var assembly = assembly_h.QCallAssemblyHandleToRuntimeType().As<RuntimeAssembly_Partial>();
            var names = assembly._model.Manifests?.map(e => e.Name);
            res.GetObjectHandleOnStack<string[]?>() = names?.AsNetArray();
        }

        [NetJs.MemberReplace]
        private static void GetExportedTypes(QCallAssembly assembly_h, ObjectHandleOnStack res)
        {
            var assembly = assembly_h.QCallAssemblyHandleToRuntimeType().As<RuntimeAssembly_Partial>();
            var ts = assembly._types.filter(e => e._prototype.Flags.TypeHasFlag(TypeFlagsModel.IsPublic)).AsNetArray();
            ts.forEach(t =>
            {
                System.Diagnostics.Debug.Assert(t._parentGenericTypeDefinition is null);
                t.EnsureSelfInitialized();
            });
            res.GetObjectHandleOnStack<Type[]?>() = ts;
        }

        [NetJs.MemberReplace]
        private static void GetTopLevelForwardedTypes(QCallAssembly assembly_h, ObjectHandleOnStack res)
        {
            var assembly = assembly_h.QCallAssemblyHandleToRuntimeType().As<RuntimeAssembly_Partial>();
            res.GetObjectHandleOnStack<Type[]?>() = [];
        }

        [NetJs.MemberReplace("GetInfo(QCallAssembly, ObjectHandleOnStack, AssemblyInfoKind)")]
        [NetJs.MemberParameterTypesMayNotMatch]
        private static void GetInfoImpl(QCallAssembly assembly, ObjectHandleOnStack res, int kind)
        {
            var runtimeAssembly = assembly.QCallAssemblyHandleToRuntimeType().As<RuntimeAssembly_Partial>();
            switch ((int)kind)
            {
                //Location
                case 1:
                    res.GetObjectHandleOnStack<string?>() = "localhost";
                    break;
                //CodeBase = 2,
                case 2:
                    res.GetObjectHandleOnStack<string?>() = "localhost";
                    break;
                //FullName = 3,
                case 3:
                    res.GetObjectHandleOnStack<string>() = runtimeAssembly._model.FullName;
                    break;
                //ImageRuntimeVersion = 4
                case 4:
                    res.GetObjectHandleOnStack<string>() = runtimeAssembly._model.Version;
                    break;
            }
        }

        [NetJs.MemberReplace]
        private static bool GetManifestResourceInfoInternal(QCallAssembly assembly, string name, ManifestResourceInfo info)
        {
            var runtimeAssembly = assembly.QCallAssemblyHandleToRuntimeType().As<RuntimeAssembly_Partial>();
            var manifest = runtimeAssembly._model.Manifests?.ArrayFirstOrDefault(a => a.Name.NativeEquals(name));
            if (manifest != null)
            {
                //info.ResourceLocation = ResourceLocation.Embedded;
                NetJs.Script.Debugger();
                return true;
            }
            return false;
        }

        [NetJs.MemberReplace]
        private static IntPtr /* byte* */ GetManifestResourceInternal(QCallAssembly assembly, string name, out int size, ObjectHandleOnStack module)
        {
            var runtimeAssembly = assembly.QCallAssemblyHandleToRuntimeType().As<RuntimeAssembly_Partial>();
            var manifest = runtimeAssembly._model.Manifests?.ArrayFirstOrDefault(a => a.Name == name);
            if (manifest?.Data != null)
            {
                byte[] bytes;
                //= (NetJs.Script.IsArray(manifest.Data) || NetJs.Script.InstanceOf(manifest.Data, typeof(Array))) ?
                //    manifest.Data.As<byte[]>() : 
                //    NetJs.Script.ArrayFrom(Window.Uint8Array.fromBase64(manifest.Data));
                if ((NetJs.Script.IsArray(manifest.Data) || NetJs.Script.InstanceOf<Array>(manifest.Data)))
                {
                    bytes = manifest.Data.As<byte[]>();
                }
                else
                {
                    NativeFunction<string, Window.Uint8Array> from = Window.Uint8Array.fromBase64;
                    if (NetJs.Script.IsDefined(from))
                    {
                        bytes = NetJs.Script.ArrayFrom(from(manifest.Data));
                    }
                    else
                    {
                        var str = NetJs.Script.atob(manifest.Data);
                        bytes = NetJs.Script.ArrayFrom(str, (c) => c.NativeCharCodeAt(0)).As<byte[]>();
                    }
                    Array.AddMetadata(bytes, typeof(byte));
                }
                //Convert.FromBase64String(manifest.Data);
                //we dont want to keep converting from base64 to byte[], cache by replacinf the original string
                manifest.Data = bytes.As<string>();
                size = bytes.Length;
                module.GetObjectHandleOnStack<RuntimeModule_Partial>() = runtimeAssembly._module;
                return InteropUtility.castPtr2Address(RuntimeHelpers.CreateArrayReference(typeof(byte), bytes)).As<IntPtr>();
            }
            size = 0;
            return InteropUtility.castPtr2Address(JsRefOrPointer._pinnedPointer).As<IntPtr>();
        }

        [NetJs.MemberReplace]
        private static void GetManifestModuleInternal(QCallAssembly assembly, ObjectHandleOnStack res)
        {
            var runtimeAssembly = assembly.QCallAssemblyHandleToRuntimeType().As<RuntimeAssembly_Partial>();
            res.GetObjectHandleOnStack<RuntimeModule_Partial>() = runtimeAssembly._module;
        }

        [NetJs.MemberReplace]
        private static void GetModulesInternal(QCallAssembly assembly, ObjectHandleOnStack res)
        {
            var runtimeAssembly = assembly.QCallAssemblyHandleToRuntimeType().As<RuntimeAssembly_Partial>();
            res.GetObjectHandleOnStack<RuntimeModule_Partial[]>() = [runtimeAssembly._module];
        }

        [NetJs.MemberReplace]
        private static extern IntPtr InternalGetReferencedAssemblies(Assembly assembly);

        [NetJs.MemberReplace(nameof(RuntimeAssembly.GetReferencedAssemblies))]
        internal static AssemblyName[] GetReferencedAssembliesOverride(Assembly assembly)
        {
            var runtimeAssembly = assembly.As<RuntimeAssembly_Partial>();
            return runtimeAssembly._model.ReferencedAssembliesHandle.map(h => AppDomain.GetAssemblyName(h.As<uint>())).filter(h => h != null).map(n => new AssemblyName(n!)).AsNetArray();
        }

        [NetJs.MemberReplace]
        private static unsafe bool InternalTryGetRawMetadata(QCallAssembly assembly, out byte* blob, out int length)
        {
            throw new NotSupportedException();
        }

        //Not supporting satellite assemblies, return the original assembly for any culture, version or throwOnFileNotFound
        [NetJs.MemberReplace]
        internal static Assembly InternalGetSatelliteAssembly(Assembly assembly, CultureInfo culture, Version? version, bool throwOnFileNotFound)
        {
            return assembly;
        }
    }
}
