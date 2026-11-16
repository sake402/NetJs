using NetJs.Translator.CSharpToJavascript;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using System.Xml;
using System.Diagnostics;

namespace NetJs.Translator.CSharpToJavascript
{
    public partial class TranslatorSyntaxVisitor
    {
        enum ConstructorCallConvention
        {
            PrototypeCall,
            StaticCall,
            InstanceCall
        }

        ConstructorCallConvention constructorCallConvention = ConstructorCallConvention.InstanceCall;
        List<CSharpSyntaxNode> _primaryConstructorInitialized = new List<CSharpSyntaxNode>();
        void MarkMemberAsInitializedByPrimaryConstructor(CSharpSyntaxNode member)
        {
            _primaryConstructorInitialized.Add(member);
        }

        bool MemberWasMarkedInitializedByPrimaryConstructor(CSharpSyntaxNode member, EqualsValueClauseSyntax? initializer)
        {
            if (_primaryConstructorInitialized.Contains(member))
                return true;
            if (initializer?.Value is IdentifierNameSyntax id)
            {
                var initValue = CurrentClosure.GetIdentifierType(id.Identifier.ValueText);
                if (initValue.Kind == SymbolKind.Field && initValue.Tag is string ss && ss == nameof(WritePrimaryConstructor))
                {
                    return true;
                }
            }
            return false;
        }

        bool MemberReferencesPrimaryConstructorParameter(SyntaxNode node, IEnumerable<ParameterSyntax> primaryConstructorParameters)
        {
            var constructorParameterNames = primaryConstructorParameters.Select(cp => cp.Identifier.ValueText);
            if (node is IdentifierNameSyntax id && constructorParameterNames.Contains(id.Identifier.ValueText))
                return true;
            return node.ChildNodes().Any(e => MemberReferencesPrimaryConstructorParameter(e, primaryConstructorParameters));
        }

        void WritePrimaryConstructor(BaseTypeDeclarationSyntax node, INamedTypeSymbol typeSymbol, IEnumerable<ParameterSyntax> primaryConstructorParameters)
        {
            CurrentTypeWriter.WriteLine(node, "//Begin primary constructor", true);
            IMethodSymbol? constructorSymbol = null;
            foreach (var parameter in primaryConstructorParameters)
            {
                //if there is a field with same name as this primary constructor parameter, dont write the firld for the parameter
                var possibleField = typeSymbol.GetMembers(parameter.Identifier.ValueText).SingleOrDefault();
                if (possibleField != null && possibleField.Kind == SymbolKind.Field)
                {
                    continue;
                }
                var parameterSymbol = _global.GetSymbol(parameter, this/*, out _, out _*/);
                constructorSymbol = parameterSymbol.ContainingSymbol as IMethodSymbol;
                if (parameterSymbol.Kind == SymbolKind.Property ||
                    parameterSymbol.Kind == SymbolKind.Method ||
                    typeSymbol.GetMembers(parameterSymbol.Name).Any())
                {
                }
                else
                {
                    CurrentClosure.DefineIdentifierType(parameter.Identifier.ValueText, CodeSymbol.From(parameterSymbol) with
                    {
                        //convert the constructor parameters to field
                        Kind = SymbolKind.Field,
                        Tag = nameof(WritePrimaryConstructor)
                    }, throwOnDuplicate: false);
                }
                //We cant be sure if there will be a method/property that accesses this primary constructor parameter
                //So we create is as a field always 
                var defaultValue = parameter.Type != null ? _global.GetDefaultValue(parameter.Type, this, true) : null;
                CurrentTypeWriter.Write(parameter, $"/*{parameter.Type}*/ ", true);
                CurrentTypeWriter.Write(parameter, parameter.Identifier.ValueText);
                if (defaultValue != null)
                {
                    CurrentTypeWriter.Write(parameter, $" = ");
                    CurrentTypeWriter.Write(parameter, defaultValue);
                }
                CurrentTypeWriter.WriteLine(parameter, ";");
            }
            constructorSymbol ??= typeSymbol.GetMembers(".ctor").Cast<IMethodSymbol>().Where(e => e.IsPrimaryConstructor(_global)).Single();
            var metadata = _global.GetRequiredMetadata(constructorSymbol);
            CurrentTypeWriter.Write(node, metadata.OverloadName!, true);
            CurrentTypeWriter.Write(node, "(");
            int i = 0;
            foreach (var parameter in primaryConstructorParameters)
            {
                if (i > 0)
                    CurrentTypeWriter.Write(node, ", ");
                CurrentTypeWriter.Write(parameter, $"/*{parameter.Type}*/");
                //CurrentTypeWriter.Write(parameter, $"$");
                CurrentTypeWriter.Write(parameter, parameter.Identifier.ValueText);
                i++;
            }
            CurrentTypeWriter.WriteLine(node, ")");
            CurrentTypeWriter.WriteLine(node, "{", true);

            //We cant be sure if there will be a method/property that accesses this primary constructor parameter
            //So we create is as a field always and intialize it from the passed parameter
            foreach (var parameter in primaryConstructorParameters)
            {
                CurrentTypeWriter.Write(parameter, $"this.", true);
                CurrentTypeWriter.Write(parameter, parameter.Identifier.ValueText);
                //CurrentTypeWriter.Write(parameter, $" = $");
                CurrentTypeWriter.Write(parameter, $" = ");
                CurrentTypeWriter.Write(parameter, parameter.Identifier.ValueText);
                CurrentTypeWriter.WriteLine(parameter, ";");
                i++;
            }

            bool baseCtorCalled = false;
            if (node.BaseList != null)
            {
                foreach (var type in node.BaseList.Types)
                {
                    if (type is PrimaryConstructorBaseTypeSyntax pcbType)
                    {
                        var calledCtor = (IMethodSymbol)_global.GetSymbol(type, this);
                        WriteCalledConstructor(node, typeSymbol, calledCtor, pcbType.ArgumentList.Arguments.Select(a => new CodeNode(a)));
                        baseCtorCalled = true;
                    }
                }
            }

            if (!baseCtorCalled)
            {
                var baseCtor = GetDefaultBaseConstructor(constructorSymbol);
                if (baseCtor != null)
                    WriteCalledConstructor(node, constructorSymbol.ContainingType, baseCtor, null);
            }

            //Initillize fields/properties that requires the primary constructor parameters, such as fields/properties that are initialized using a primary constructor parameter
            foreach (var init in CurrentClosure.TypeInitializers.Where((e => e.Location == TypeInitializerLocation.PrimaryConstructor)))
            {
                init.Write();
            }

            //Find all fields and properties that are initialized using a primary constructor parameter and initialize such in this constructor
            //var fields = node.DescendantNodes()
            //    .OfType<FieldDeclarationSyntax>()
            //    .SelectMany(f => f.Declaration.Variables)
            //    .Where(v => v.Initializer?.Value != null)
            //    .Where(v => MemberReferencesPrimaryConstructorParameter(v, primaryConstructorParameters));
            //foreach (var field in fields)
            //{
            //    CurrentTypeWriter.Write(field, $"this.", true);
            //    CurrentTypeWriter.Write(field, field.Identifier.ValueText);
            //    //CurrentTypeWriter.Write(field, $" = $");
            //    //Writer.Write(field, ((IdentifierNameSyntax)field.Initializer!.Value).Identifier.ValueText);
            //    Visit(field.Initializer);
            //    CurrentTypeWriter.WriteLine(field, ";");
            //    MarkMemberAsInitializedByPrimaryConstructor(field);
            //    i++;
            //}
            //var properties = node.DescendantNodes()
            //    .OfType<PropertyDeclarationSyntax>()
            //    .Where(v => v.Initializer?.Value != null)
            //    .Where(v => MemberReferencesPrimaryConstructorParameter(v, primaryConstructorParameters));
            //foreach (var property in properties)
            //{
            //    CurrentTypeWriter.Write(property, $"this.", true);
            //    CurrentTypeWriter.Write(property, property.Identifier.ValueText);
            //    CurrentTypeWriter.Write(property, $" = ");
            //    //CurrentTypeWriter.Write(property, $" = $");
            //    //Writer.Write(property, ((IdentifierNameSyntax)property.Initializer!.Value).Identifier.ValueText);
            //    Visit(property.Initializer!.Value);
            //    CurrentTypeWriter.WriteLine(property, ";");
            //    MarkMemberAsInitializedByPrimaryConstructor(property);
            //    i++;
            //}

            CurrentTypeWriter.WriteLine(node, "return this", true);
            CurrentTypeWriter.WriteLine(node, "}", true);
            CurrentTypeWriter.WriteLine(node, "//End primary constructor", true);
        }

        void WriteCalledConstructor(CSharpSyntaxNode node, INamedTypeSymbol fromTypeSymbol, IMethodSymbol calledConstructor, IEnumerable<CodeNode>? arguments)
        {
            TrimmerMarkCurrentClosureDependsOn(calledConstructor);
            var calledConstructorMeta = _global.GetRequiredMetadata(calledConstructor);
            if (calledConstructor.ContainingSymbol.Equals(fromTypeSymbol, SymbolEqualityComparer.Default))
            {
                CurrentTypeWriter.Write(node, $"this.{calledConstructorMeta?.OverloadName ?? Constants.DefaultConstructorName}", true);
            }
            else if (calledConstructorMeta != null)
            {
                CurrentTypeWriter.Write(node, $"super.{calledConstructorMeta.OverloadName ?? Constants.DefaultConstructorName}", true);
            }
            //var parametersCount = calledConstructor.Parameters.Length;
            //var parameters = Enumerable.Range(0, parametersCount).Select(i =>
            //{
            //    var argument = arguments?.ElementAtOrDefault(i);
            //    if (argument == null)
            //    {
            //        var constructorP = calledConstructor.Parameters[i];
            //        Debug.Assert(constructorP.HasExplicitDefaultValue || constructorP.IsParams);
            //        if (constructorP.HasExplicitDefaultValue)
            //        {
            //            return new CodeNode(() =>
            //            {
            //                if (!TryWriteConstant(node, constructorP.Type, null, constructorP.ExplicitDefaultValue))
            //                    throw new InvalidOperationException();
            //            });
            //        }
            //        else
            //        {
            //            return new CodeNode(() =>
            //            {
            //                CurrentTypeWriter.Write(node, "[]");
            //            });
            //        }
            //    }
            //    return argument;
            //});
            int parametersWritten = 0;
            WriteMethodInvocationParameters(
                node,
                calledConstructor,
                null, arguments,
                ref parametersWritten,
                prefixArguments: constructorCallConvention != ConstructorCallConvention.InstanceCall ? (ref int parametersWritten) =>
                {
                    if (parametersWritten > 0)
                        CurrentTypeWriter.Write(node, ", ");
                    CurrentTypeWriter.Write(node, "this");
                    parametersWritten++;
                }
            : null);
            CurrentTypeWriter.WriteLine(node, $";");
        }

        IMethodSymbol? GetDefaultBaseConstructor(IMethodSymbol constructorSymbol)
        {
            var baseType = ((ITypeSymbol)constructorSymbol.ContainingSymbol).BaseType;
            var baseMembers = baseType?.GetMembers(".ctor");
            //if there is a base constructor with all parameter having default, prioritize that
            return (IMethodSymbol?)baseMembers?.FirstOrDefault(e => e is IMethodSymbol ms && ms.Parameters.Length > 0 && ms.Parameters.All(e => e.HasExplicitDefaultValue)) ??
                (IMethodSymbol?)baseMembers?.SingleOrDefault(e => e is IMethodSymbol ms && ms.Parameters.Length == 0);
        }

        void WriteConstructorDeclaration(BaseMethodDeclarationSyntax node, IMethodSymbol constructorSymbol, IEnumerable<ParameterSyntax> parameters, ConstructorInitializerSyntax? baseInitializer)
        {
            string? modifier = GetMethodModifier(node, node.Modifiers, null);
            //if (node.Modifiers.Any(e => e.ValueText == "async"))
            //{
            //    modifier += "async ";
            //}            
            var typeSymbol = (INamedTypeSymbol)constructorSymbol.ContainingSymbol;
            var constructors = typeSymbol.Constructors;
            //A class may have multiple constructor, use a named ($ctor) method as the constructor
            var meta = _global.GetRequiredMetadata(constructorSymbol);
            //need to make sure the parameters of a constructor are available early before body, as base clas call may use it
            //this will be repeated uneccassrily by WriteMethodBody though
            var cParameters = string.Join(", ", parameters.Select(p => $"{GetMethodParameterModifier(p)} {p.Identifier.ResolveIdentifierName()}"));
            DefineParametersInClosure(parameters, constructorSymbol);
            var baseType = ((ITypeSymbol)constructorSymbol.ContainingSymbol).BaseType;
            var classInheritsFromExternalClass = baseType != null ? _global.IsExternal(baseType, this) : false;
            var boundBaseConstructor = baseInitializer != null ? GetExpressionBoundTarget(baseInitializer).TypeSyntaxOrSymbol as IMethodSymbol : null;
            var calledBaseConstructor = baseType != null && baseInitializer != null ? (boundBaseConstructor ?? GetBestOverloadMethod(baseType, ".ctor", null, baseInitializer.ArgumentList.Arguments.Select(e => new CodeNode(e)), null, out _)) : null;
            var useNativeConstructor = calledBaseConstructor != null ? _global.IsExternal(calledBaseConstructor.ContainingType, this) : false;
            if (calledBaseConstructor == null && baseType != null && baseInitializer == null) //call default constructor on base type
            {
                calledBaseConstructor = GetDefaultBaseConstructor(constructorSymbol);
            }
            if (_global.HasAnyAttribute(constructorSymbol, this, false, typeof(NativeConstructorAttribute).FullName!))
            {
                useNativeConstructor = true;
            }
            if (useNativeConstructor)
            {
                CurrentTypeWriter.WriteLine(node, $"constructor({cParameters})", true);
            }
            else
            {
                CurrentTypeWriter.WriteLine(node, $"{modifier}{(constructorCallConvention == ConstructorCallConvention.StaticCall ? "static " : "")}{meta.OverloadName}({cParameters})", true);
            }
            var isCallingNativeConstructor = classInheritsFromExternalClass && calledBaseConstructor != null && !SymbolEqualityComparer.Default.Equals(calledBaseConstructor.ContainingType, typeSymbol);
            WriteMethodBody(node, null, null, parameters, writePrologue: () =>
            {
                //var systemObject = _global.GetSymbol("System.Object", this/*, out _, out _*/);
                //MethodOverloadResult overloadResult = default;
                //bool baseIsExternal = false;

                if (isCallingNativeConstructor)
                {
                    CurrentTypeWriter.WriteLine(node, $"//Native base constructor call on External class \"{calledBaseConstructor?.ContainingType}\" skipped!", true);
                }
                else if (useNativeConstructor)
                {
                    CurrentTypeWriter.Write(node, $"super", true);
                    int parametersWritten = 0;
                    WriteMethodInvocationParameters(node, calledBaseConstructor, null, baseInitializer?.ArgumentList.Arguments.Select(a => new CodeNode(a)), ref parametersWritten, prefixArguments: constructorCallConvention != ConstructorCallConvention.InstanceCall ? (ref int parametersWritten) =>
                    {
                        CurrentTypeWriter.Write(node, "this");
                    }
                    : null);
                    CurrentTypeWriter.WriteLine(node, $";");
                }
                else
                {
                    if (calledBaseConstructor != null)
                    {
                        EnsureImported(baseType);

                        WriteCalledConstructor(node, typeSymbol, calledBaseConstructor, baseInitializer?.ArgumentList.Arguments.Select(c => new CodeNode(c)));
                        //var calledConstructorMeta = _global.GetRequiredMetadata(calledConstructor);
                        //if (calledConstructor.ContainingSymbol.Equals(typeSymbol, SymbolEqualityComparer.Default))
                        //{
                        //    CurrentTypeWriter.Write(node, $"this.{calledConstructorMeta?.OverloadName ?? Constants.DefaultConstructorName}", true);
                        //}
                        //else if (calledConstructorMeta != null)
                        //{
                        //    CurrentTypeWriter.Write(node, $"super.{calledConstructorMeta.OverloadName ?? Constants.DefaultConstructorName}", true);
                        //}
                        //WriteMethodInvocationParameter(node, calledConstructor, null, baseInitializer!.ArgumentList.Arguments.Select(a => new CodeNode(a)), constructorCallConvention != ConstructorCallConvention.InstanceCall ? (Action)(() => CurrentTypeWriter.Write(node, "this")) : null);
                        //CurrentTypeWriter.WriteLine(node, $";");
                    }
                    else if (baseType == null || !baseType.Equals(_global.SystemObject, SymbolEqualityComparer.Default))
                    {
                        //implicit call to base constructor
                        //Writer.WriteLine(node, $"super.$ctor();", true);
                    }
                }
            }, writeEpilogue: useNativeConstructor ? null : () =>
            {
                CurrentTypeWriter.WriteLine(node, $"return this;", true);
            });
        }

        public override void VisitConstructorDeclaration(ConstructorDeclarationSyntax node)
        {
            var constructorSymbol = (IMethodSymbol)_global.GetSymbol(node, this);

            RegisterDynamicDependencies(constructorSymbol);

            if (node.Modifiers.IsExtern())
            {
                return;
            }
            if (node.Body == null && node.ExpressionBody == null)
                return;

            constructorSymbol = (IMethodSymbol)OpenClosure(node);

            if (_global.LinkTrimOutMethod(constructorSymbol))
                return;

            using var trimmer = WriteTrimmableBoundaryStart(node, constructorSymbol);

            bool _static = node.Modifiers.IsStatic();
            if (_static)
            {
                _global.RegisterDependencyGraph(constructorSymbol.ContainingType, constructorSymbol);
                CurrentTypeWriter.WriteLine(node, "/*Static constructor*/ static $cctor()", true);
                WriteMethodBody(node, null, null, node.ParameterList.Parameters);
            }
            else
            {
                WriteConstructorDeclaration(node, constructorSymbol, node.ParameterList.Parameters, node.Initializer);
            }
            CloseClosure(node);
        }

        public void WriteConstructorCall(
            CSharpSyntaxNode node,
            ITypeSymbol typeSymbol,
            IMethodSymbol targetConstructor,
            TypeArgumentListSyntax? genericArgs = null,
            IEnumerable<CodeNode>? parameterArgs = null,
            MethodParameterWriter? suffixArguments = null,
            MethodOverloadResult overloadResult = default)
        {
            TrimmerMarkCurrentClosureDependsOn(targetConstructor);
            if (typeSymbol.Kind == SymbolKind.TypeParameter)
            {
                CurrentTypeWriter.Write(node, "new ");
                CurrentTypeWriter.Write(node, typeSymbol.Name);
                CurrentTypeWriter.Write(node, "().");
                CurrentTypeWriter.Write(node, Constants.GenericNewConstraintConstructorName);
                CurrentTypeWriter.Write(node, "()");
                return;
            }
            var typeMetadata = typeSymbol.Kind != SymbolKind.TypeParameter ? _global.GetRequiredMetadata(typeSymbol) : null;
            void CallDefaultConstructor()
            {
                var tt = typeSymbol as INamedTypeSymbol;
                bool hasArity = false;
                while (!hasArity && tt != null)
                {
                    if (tt.Arity > 0)
                    {
                        hasArity = true;
                        break;
                    }
                    tt = tt.ContainingType;
                }
                CurrentTypeWriter.Write(node, "new ");
                if (genericArgs != null || hasArity)
                {
                    CurrentTypeWriter.Write(node, "(");
                }
                if (targetConstructor?.IsExtern ?? false)
                    CurrentTypeWriter.Write(node, typeSymbol.Name);
                else
                    CurrentTypeWriter.Write(node, typeMetadata?.InvocationName ?? typeSymbol.Name);
                //if (genericArgs != null)
                //{
                //    Writer.Write(node, "(");
                //    int ix = 0;
                //    foreach (var t in genericArgs.Arguments)
                //    {
                //        if (ix > 0)
                //            Writer.Write(node, ", ");
                //        Visit(t);
                //        ix++;
                //    }
                //    Writer.Write(node, ")");
                //}
                if (genericArgs != null || hasArity)
                {
                    CurrentTypeWriter.Write(node, ")");
                }
                CurrentTypeWriter.Write(node, "()");
            }
            //if (targetConstructor.IsExtern/* || typeSymbol.Kind == SymbolKind.TypeParameter*/)
            //{
            //    CallDefaultConstructor();
            //}
            //else
            {
                var constructorMetadata = _global.GetRequiredMetadata(targetConstructor);
                if (constructorCallConvention == ConstructorCallConvention.PrototypeCall)
                {
                    CurrentTypeWriter.Write(node, $"{typeMetadata?.InvocationName ?? typeSymbol.Name}");
                    CurrentTypeWriter.Write(node, $".prototype.{constructorMetadata?.OverloadName ?? ((targetConstructor == null && parameterArgs?.Count() > 0) ? "$ctor$$1" : null) ?? "$ctor"}.call");
                }
                else if (constructorCallConvention == ConstructorCallConvention.StaticCall)
                {
                    CurrentTypeWriter.Write(node, $"{typeMetadata?.InvocationName ?? typeSymbol.Name}.{constructorMetadata?.OverloadName ?? ((targetConstructor == null && parameterArgs?.Count() > 0) ? "$ctor$$1" : null) ?? "$ctor"}.call");
                }
                else
                {
                    if (targetConstructor.IsExtern || _global.IsExtern(targetConstructor))
                    {
                        CurrentTypeWriter.Write(node, "new ");
                        CurrentTypeWriter.Write(node, typeSymbol.Name);
                    }
                    else
                    {
                        CallDefaultConstructor();
                        ////if the compiler generated this constructor, then it doenst really exist in our js code
                        //if (targetConstructor.Parameters.Count() == 0 && targetConstructor.IsImplicitlyDeclared)
                        //{
                        //    return;
                        //}
                        CurrentTypeWriter.Write(node, $".{constructorMetadata.OverloadName ?? ((targetConstructor == null && parameterArgs?.Count() > 0) ? "$ctor$1" : null) ?? "$ctor"}");
                    }
                }
                int parametersWritten = 0;
                WriteMethodInvocationParameters(node, targetConstructor, genericArgs, parameterArgs, ref parametersWritten,
                    prefixArguments: constructorCallConvention == ConstructorCallConvention.PrototypeCall || constructorCallConvention == ConstructorCallConvention.StaticCall ? (ref int parametersWritten) =>
                    {
                        if (parametersWritten > 0)
                            CurrentTypeWriter.Write(node, ", ");
                        CallDefaultConstructor();
                        parametersWritten++;
                    }
                : null, suffixArguments: suffixArguments, overloadResult: overloadResult);
            }
        }

        INamedTypeSymbol CreateTupleType(ITypeSymbol[] types)
        {
            var count = types.Length;
            var tupleStruct = (INamedTypeSymbol)_global.GetSymbol($"System.ValueTuple<{string.Join(",", Enumerable.Range(1, count).Select(s => ""))}>", this/*, out _, out _*/);
            tupleStruct = tupleStruct.Construct(types);
            return tupleStruct;
        }

        void WriteCreateTupleImpl(CSharpSyntaxNode node, IEnumerable<CodeNode> arguments, ITypeSymbol[]? argTypes)
        {
            var count = arguments.Count();
            argTypes ??= arguments.Select(a => _global.TryGetTypeSymbol(a.AsT0, this) ?? throw new InvalidOperationException("Cannot result tuple generic argument")).ToArray();
            var tupleStruct = CreateTupleType(argTypes.Take(count).ToArray());
            var tupleConstructor = (IMethodSymbol)tupleStruct.GetMembers(".ctor").Where(e => ((IMethodSymbol)e).Parameters.Count() == count).Single();
            WriteConstructorCall(node, tupleStruct, tupleConstructor, null, arguments, default);
        }

        void WriteCreateTuple(CSharpSyntaxNode node, IEnumerable<CSharpSyntaxNode> arguments)
        {
            if (arguments.Count() > 8)
            {
                var types = arguments.Select(a => _global.TryGetTypeSymbol(a, this) ?? throw new InvalidOperationException("Cannot result tuple generic argument")).ToArray();

                int where = 0;
                var firstSeven = arguments.Skip(where).Take(7);
                var firstSevenType = types.Skip(where).Take(7);
                var remaining = arguments.Skip(where + 7);
                var remainingType = types.Skip(where + 7);
                int remainingCount = remaining.Count();
                if (remainingCount > 8)
                {
                    throw new InvalidOperationException("Not yet implemented. Keep tuple below 14 items");
                    remainingCount = 8;
                }
                var remainingTupleType = CreateTupleType(remainingType.Take(remainingCount).ToArray());
                WriteCreateTupleImpl(node, [..firstSeven, new CodeNode(() => {
                        WriteCreateTupleImpl(node,remaining.Select(e=>new CodeNode(e)), remainingType.ToArray());
                    })], types.Take(7).Concat([remainingTupleType]).ToArray());
            }
            else
            {
                WriteCreateTupleImpl(node, arguments.Select(e => new CodeNode(e)), null);
            }
        }

        void WriteInitializer(CSharpSyntaxNode node, string instanceName, ITypeSymbol instanceType, IEnumerable<CSharpSyntaxNode> expressions)
        {
            bool isLiteralObject = _global.HasAttribute(instanceType, typeof(ObjectLiteralAttribute).FullName!, this, false, out _);
            foreach (var expression in expressions)
            {
                if (expression is AssignmentExpressionSyntax assignment && assignment.Left is ImplicitElementAccessSyntax imp)
                {
                    if (isLiteralObject)
                    {
                        CurrentTypeWriter.Write(node, $"{instanceName}", true);
                        //If the literal name is a valid js name, convert the [""] to . operation
                        if (imp.ArgumentList.Arguments.Count == 1)
                        {
                            var argExpression = imp.ArgumentList.Arguments.First().Expression;
                            if (argExpression.IsKind(SyntaxKind.StringLiteralExpression))
                            {
                                var litetal = (LiteralExpressionSyntax)argExpression;
                                var valueName = litetal.Token.ValueText;
                                if (valueName.IsValidateJsName())
                                {
                                    CurrentTypeWriter.Write(node, ".");
                                    CurrentTypeWriter.Write(node, valueName);
                                    CurrentTypeWriter.Write(node, " = ");
                                    Visit(assignment.Right);
                                    CurrentTypeWriter.WriteLine(node, ";");
                                    continue;
                                }
                            }
                        }
                        Visit(assignment);
                        CurrentTypeWriter.WriteLine(node, ";");
                        continue;
                    }
                    else
                    {
                        var addMethod = instanceType.GetMembers("set_Item", _global, true).FirstOrDefault(e => e is IMethodSymbol ms && ms.Parameters.Count() == 1 + imp.ArgumentList.Arguments.Count) ??
                            instanceType.GetMembers("Add").First(e => e is IMethodSymbol ms && ms.Parameters.Count() == 1 + imp.ArgumentList.Arguments.Count);
                        TrimmerMarkCurrentClosureDependsOn(addMethod);
                        var metadata = _global.GetRequiredMetadata(addMethod);
                        CurrentTypeWriter.Write(node, $"{instanceName}.{metadata.OverloadName}(", true);
                        int ix = 0;
                        foreach (var exp in imp.ArgumentList.Arguments)
                        {
                            if (ix > 0)
                                CurrentTypeWriter.Write(node, ", ");
                            Visit(exp);
                            ix++;
                        }
                        CurrentTypeWriter.Write(node, ", ");
                        Visit(assignment.Right);
                        CurrentTypeWriter.WriteLine(node, ");");
                        //var disposable = CurrentClosure.DefineIdentifierType(instanceName, CodeSymbol.From(instanceType));
                        ////rewrite new a { [b] = .. } as instance[b] = ..
                        //var rewrite = SyntaxFactory.AssignmentExpression(
                        //    SyntaxKind.SimpleAssignmentExpression,
                        //    SyntaxFactory.ElementAccessExpression(SyntaxFactory.IdentifierName(instanceName), imp.ArgumentList),
                        //    assignment.Right
                        //    );
                        //CurrentTypeWriter.Write(node, "", true);
                        //Visit(rewrite);
                        //disposable.Dispose();
                        //CurrentTypeWriter.WriteLine(node, ";");
                        continue;
                    }
                }
                else if (expression is InitializerExpressionSyntax init)
                {
                    var addMethod = instanceType.GetMembers("Add", _global, true).First(e => e is IMethodSymbol ms && ms.Parameters.Count() == init.Expressions.Count);
                    TrimmerMarkCurrentClosureDependsOn(addMethod);
                    var metadata = _global.GetRequiredMetadata(addMethod);
                    CurrentTypeWriter.Write(node, $"{instanceName}.{metadata.OverloadName}(", true);
                    int ix = 0;
                    foreach (var exp in init.Expressions)
                    {
                        if (ix > 0)
                            CurrentTypeWriter.Write(node, ", ");
                        Visit(exp);
                        ix++;
                    }
                    CurrentTypeWriter.WriteLine(node, ");");
                    continue;
                }
                else if (expression is ExpressionElementSyntax element)
                {
                    var addMethod = instanceType.GetMembers("Add", _global, true).First(e => e is IMethodSymbol ms && ms.Parameters.Count() == 1);
                    TrimmerMarkCurrentClosureDependsOn(addMethod);
                    var metadata = _global.GetRequiredMetadata(addMethod);
                    CurrentTypeWriter.Write(node, $"{instanceName}.{metadata.OverloadName}(", true);
                    Visit(element);
                    CurrentTypeWriter.WriteLine(node, ");");
                    continue;
                }
                else if (expression is SpreadElementSyntax spread)
                {
                    var addRangeMethod = instanceType.GetMembers("AddRange", _global, true).FirstOrDefault(e => e is IMethodSymbol ms && ms.Parameters.Count() == 1);
                    if (addRangeMethod != null)
                    {
                        TrimmerMarkCurrentClosureDependsOn(addRangeMethod);
                        var metadata = _global.GetRequiredMetadata(addRangeMethod);
                        CurrentTypeWriter.Write(node, $"{instanceName}.{metadata.OverloadName}(", true);
                        Visit(spread.Expression);
                        CurrentTypeWriter.WriteLine(node, ");");
                    }
                    else
                    {
                        var addMethod = (IMethodSymbol)instanceType.GetMembers("Add", _global, true).First(e => e is IMethodSymbol ms && ms.Parameters.Count() == 1);
                        TrimmerMarkCurrentClosureDependsOn(addMethod);
                        var metadata = _global.GetRequiredMetadata(addMethod);
                        CurrentTypeWriter.Write(node, "", true);
                        WriteMethodInvocation(node,
                            "System.Runtime.CompilerServices.RuntimeHelpers.AddSpreadToCollection",
                            methodGenericTypes: [((INamedTypeSymbol)instanceType).TypeParameters[0]],
                            arguments: [new CodeNode(() =>
                        {
                            CurrentTypeWriter.Write(node, $"{instanceName}.{metadata.OverloadName}");
                        }), spread.Expression]);
                        CurrentTypeWriter.WriteLine(node, ";");
                    }
                    continue;
                }
                else if (expression is AssignmentExpressionSyntax assignment2)
                {
                    if (assignment2.Right.IsKind(SyntaxKind.CollectionInitializerExpression) && assignment2.Right is InitializerExpressionSyntax collectionInit)
                    {
                        var property = (IPropertySymbol)_global.GetSymbol(assignment2.Left, this);
                        if (!property.IsReadOnly)
                        {
                            //create the property type instance
                        }
                        var addMethod = (IMethodSymbol)property.Type.GetMembers("Add", _global, true).First(e => e is IMethodSymbol ms && ms.Parameters.Length == 1);
                        foreach (var e in collectionInit.Expressions)
                        {
                            CurrentTypeWriter.Write(node, "", true);
                            WriteMethodInvocation(node, addMethod, null, [e], new CodeNode(() =>
                            {
                                CurrentTypeWriter.Write(node, $"{instanceName}.");
                                Visit(assignment2.Left);
                            }), instanceType);
                            CurrentTypeWriter.WriteLine(node, ";");
                        }
                    }
                    else
                    {
                        CurrentTypeWriter.Write(node, $"{instanceName}.", true);
                        Visit(expression);
                        CurrentTypeWriter.WriteLine(node, ";");
                    }
                }
                else
                {
                    var addMethod = (IMethodSymbol)instanceType.GetMembers("Add", _global, true).First(e => e is IMethodSymbol ms && ms.Parameters.Length == 1);
                    CurrentTypeWriter.Write(node, "", true);
                    WriteMethodInvocation(node, addMethod, null, [expression], new CodeNode(() =>
                    {
                        CurrentTypeWriter.Write(node, $"{instanceName}");
                    }), instanceType);
                    CurrentTypeWriter.WriteLine(node, ";");
                }
            }
        }

        void WriteAnonymousObject(CSharpSyntaxNode node, IEnumerable<ExpressionSyntax> initializers, ITypeSymbol? typeSymbol)
        {
            CurrentTypeWriter.Write(node, "{ ");
            int ix = 0;
            foreach (var e in initializers)
            {
                if (ix > 0)
                    CurrentTypeWriter.Write(node, ", ");
                if (e is AssignmentExpressionSyntax assign)
                {
                    if (typeSymbol!= null&&assign.Left is IdentifierNameSyntax id)
                    {
                        var member = typeSymbol.GetMembers(id.Identifier.ValueText, _global).First();
                        //var idType = GetTypeSymbol(id);
                        var metadata = _global.GetRequiredMetadata(member);
                        CurrentTypeWriter.Write(node, metadata.InvocationName ?? id.Identifier.ResolveIdentifierName());
                    }
                    else
                    {
                        Visit(assign.Left);
                    }
                    CurrentTypeWriter.Write(node, ": ");
                    Visit(assign.Right);
                }
                else
                    Visit(e);
                ix++;
            }

            //if (ix > 0)
            //    CurrentTypeWriter.Write(node, ", ");
            //CurrentTypeWriter.Write(node, Constants.AssemblyRegistryName);
            //CurrentTypeWriter.Write(node, " : ");
            //CurrentTypeWriter.Write(node, Constants.AssemblyRegistryName);
            //ix++;

            //if (ix > 0)
            //    CurrentTypeWriter.Write(node, ", ");
            //CurrentTypeWriter.Write(node, Constants.AssemblyDefineClassName);
            //CurrentTypeWriter.Write(node, " : \"");
            //CurrentTypeWriter.Write(node, Guid.NewGuid().ToString());
            //CurrentTypeWriter.Write(node, "\"");

            CurrentTypeWriter.Write(node, " }");
        }

        void WriteObjectCreation(CSharpSyntaxNode node, TypeSyntax? type, ITypeSymbol? typeSymbol, IMethodSymbol? boundConstructor, IEnumerable<CodeNode>? arguments, InitializerExpressionSyntax? initializer)
        {
            if (type == null && typeSymbol == null)
                throw new InvalidOperationException("One of type or typeSymbol is required");
            typeSymbol ??= _global.GetTypeSymbol(type!, this)!;
            TrimmerMarkCurrentClosureDependsOn(typeSymbol);

            if (typeSymbol.TypeKind == TypeKind.Delegate)
            {
                if (arguments != null)
                {
                    foreach (var arg in arguments)
                    {
                        VisitNode(arg);
                    }
                }
                return;
            }
            bool isLiteralObject = _global.HasAttribute(typeSymbol, typeof(ObjectLiteralAttribute).FullName!, this, false, out _);
            bool hasInitializer = initializer?.Expressions != null;
            void WrapInExpression(Action<string, string> _continue)
            {
                var i = ++CurrentTypeWriter.CurrentClosure.NameManglingSeed;
                string classTargetName = $"$t{i}";
                var instanceName = $"$i{i}";
                var hasAwait = node.FindDescendant<AwaitExpressionSyntax>(continueDescendant: d =>
                {
                    if (d.IsKind(SyntaxKind.ParenthesizedLambdaExpression) || d.IsKind(SyntaxKind.SimpleLambdaExpression) || d.IsKind(SyntaxKind.AnonymousMethodExpression))
                        return false;
                    return true;
                }).Any();
                WrapStatementsInExpression(node, () =>
                {
                    _continue(classTargetName, instanceName);
                    CurrentTypeWriter.WriteLine(node, $"return {instanceName};", true);
                }, hasAwait, forbidInsertion: true/*Do not insert out in this closure*/);
                //CurrentTypeWriter.WriteLine(node, $"{_global.GlobalName}.{Constants.Expression}(function()");
                //CurrentTypeWriter.WriteLine(node, $"{{", true);
                //_continue(classTargetName, instanceName);
                //CurrentTypeWriter.WriteLine(node, $"return {instanceName};", true);
                //CurrentTypeWriter.Write(node, $"}}.bind(this))", true);
            }
            if (!isLiteralObject)
            {
                MethodOverloadResult overloadResult = default;
                TypeArgumentListSyntax? genericArgs = null;
                if (type is GenericNameSyntax gn)
                {
                    genericArgs = gn.TypeArgumentList;
                }
                boundConstructor ??= GetExpressionBoundTarget(node).TypeSyntaxOrSymbol as IMethodSymbol;
                var targetConstructor = boundConstructor ?? GetBestOverloadMethod(typeSymbol, ".ctor", null, arguments, null, out overloadResult) ?? throw new InvalidOperationException("Cannot find the constructor");

                TrimmerMarkCurrentClosureDependsOn(targetConstructor);

                //bool isCompilerGeneratedConstructor = targetConstructor.Parameters.Count() == 0 && targetConstructor.IsImplicitlyDeclared;
                if (_global.HasAttribute(targetConstructor, typeof(TemplateAttribute).FullName!, this, false, out _))
                {
                    WriteMethodInvocation(node, targetConstructor, null, arguments, null, null, genericArgs, false);
                }
                else
                {
                    if (!hasInitializer)
                    {
                        WriteConstructorCall(node, typeSymbol, targetConstructor, genericArgs, arguments, overloadResult: overloadResult);
                    }
                    else
                    {
                        var meta = _global.GetMetadata(typeSymbol);
                        var constructorMeta = _global.GetRequiredMetadata(targetConstructor);
                        WrapInExpression((classTargetName, instanceName) =>
                        {
                            CurrentTypeWriter.WriteLine(node, $"//new {meta?.InvocationName ?? typeSymbol.Name}()", true);
                            CurrentTypeWriter.Write(node, $"const {classTargetName} = ", true);
                            CurrentTypeWriter.Write(node, meta?.InvocationName ?? typeSymbol.Name);
                            if (typeSymbol.Kind == SymbolKind.TypeParameter)
                            {
                                CurrentTypeWriter.Write(node, $".{Constants.IsProxy} === true ? ");
                                CurrentTypeWriter.Write(node, typeSymbol.Name);
                                CurrentTypeWriter.Write(node, $".");
                                CurrentTypeWriter.Write(node, Constants.TypeProxyHandlerPrototype);
                                CurrentTypeWriter.Write(node, $" : ");
                                CurrentTypeWriter.Write(node, typeSymbol.Name);
                            }
                            if (meta?.InvocationName == null && genericArgs != null)
                            {
                                CurrentTypeWriter.Write(node, "(");
                                int ix = 0;
                                foreach (var t in genericArgs.Arguments)
                                {
                                    if (ix > 0)
                                        CurrentTypeWriter.Write(node, ", ");
                                    Visit(t);
                                    ix++;
                                }
                                CurrentTypeWriter.Write(node, ")");
                            }
                            CurrentTypeWriter.WriteLine(node, ";");

                            CurrentTypeWriter.WriteLine(node, $"const {instanceName} = new {classTargetName}();", true);
                            //CurrentTypeWriter.Write(node, $".");
                            //if (typeSymbol.Kind != SymbolKind.TypeParameter)
                            //{
                            //    CurrentTypeWriter.Write(node, constructorMeta.OverloadName ?? throw null!);
                            //}
                            //else
                            //{
                            //    CurrentTypeWriter.Write(node, Constants.GenericNewConstraintConstructorName);
                            //}
                            //CurrentTypeWriter.WriteLine(node, $"();");
                            if (constructorCallConvention == ConstructorCallConvention.PrototypeCall)
                            {
                                CurrentTypeWriter.Write(node, classTargetName);
                                CurrentTypeWriter.Write(node, $".prototype.{constructorMeta?.InvocationName ?? "$ctor"}.call", true);
                            }
                            else if (constructorCallConvention == ConstructorCallConvention.StaticCall)
                            {
                                CurrentTypeWriter.Write(node, $"{classTargetName}.{constructorMeta?.InvocationName ?? "$ctor"}.call");
                            }
                            else
                            {
                                CurrentTypeWriter.Write(node, $"{instanceName}", true);
                                CurrentTypeWriter.Write(node, ".");
                                if (typeSymbol.Kind == SymbolKind.TypeParameter)
                                {
                                    CurrentTypeWriter.Write(node, Constants.GenericNewConstraintConstructorName);
                                }
                                else
                                {
                                    CurrentTypeWriter.Write(node, $"{constructorMeta?.OverloadName ?? "$ctor"}");
                                }
                            }
                            ITypeSymbol? delegateReturnType = null;
                            IEnumerable<ITypeSymbol>? delegateParameterTypes = null;
                            typeSymbol.IsDelegate(out delegateReturnType, out delegateParameterTypes);
                            IDisposable? disposeAnonymousMethodParameter = null;
                            if (delegateParameterTypes != null)
                            {
                                disposeAnonymousMethodParameter = CurrentClosure.DefineAnonymousMethodParameterTypes(delegateReturnType == null ? delegateParameterTypes : [.. delegateParameterTypes, delegateReturnType]);
                            }
                            //if (!isCompilerGeneratedConstructor)
                            {
                                int parametersWritten = 0;
                                WriteMethodInvocationParameters(node,
                                    targetConstructor,
                                    genericArgs,
                                    arguments,
                                    ref parametersWritten,
                                    prefixArguments: constructorCallConvention == ConstructorCallConvention.InstanceCall ? null : (ref int parametersWritten) =>
                                    {
                                        if (parametersWritten > 0)
                                            CurrentTypeWriter.Write(node, ", ");
                                        CurrentTypeWriter.Write(node, $"{instanceName}");
                                        parametersWritten++;
                                    },
                                    overloadResult: overloadResult);
                                CurrentTypeWriter.WriteLine(node, ";");
                            }
                            disposeAnonymousMethodParameter?.Dispose();
                            if (hasInitializer)
                            {
                                WriteInitializer(node, instanceName, typeSymbol, initializer!.Expressions);
                            }
                            //VisitChildren(node.ChildNodes().Where((e => !e.IsKind(SyntaxKind.ArgumentList)/* is not ArgumentListSyntax*/ && e is not InitializerExpressionSyntax)).Except([type])!);
                        });
                    }
                }
            }
            else
            {
                if (hasInitializer)
                {
                    if (initializer!.Expressions.All(e => e is AssignmentExpressionSyntax assignment && assignment.Left is not ImplicitElementAccessSyntax))
                    {
                        WriteAnonymousObject(node, initializer.Expressions, typeSymbol);
                    }
                    else
                    {
                        WrapInExpression((className, instanceName) =>
                        {
                            CurrentTypeWriter.WriteLine(node, $"const {instanceName} = {{}};", true);
                            WriteInitializer(node, instanceName, typeSymbol, initializer!.Expressions);
                        });
                    }
                }
                else
                {
                    CurrentTypeWriter.Write(node, "{}");
                }
            }
        }
        public override void VisitAnonymousObjectCreationExpression(AnonymousObjectCreationExpressionSyntax node)
        {
            //WriteAnonymousObject(node, node.Initializers, null);
            CurrentTypeWriter.Write(node, "{ ");
            int ix = 0;
            foreach (var i in node.Initializers)
            {
                if (ix > 0)
                    CurrentTypeWriter.Write(node, ", ");
                if (i.NameEquals != null)
                    CurrentTypeWriter.Write(node, i.NameEquals.Name.Identifier.ValueText);
                else
                    CurrentTypeWriter.Write(node, i.Expression.ToString().Split('.').Last());
                CurrentTypeWriter.Write(node, " : ");
                Visit(i.Expression);
                ix++;
            }

            if (ix > 0)
                CurrentTypeWriter.Write(node, ", ");
            CurrentTypeWriter.Write(node, Constants.AssemblyRegistryName);
            CurrentTypeWriter.Write(node, " : ");
            CurrentTypeWriter.Write(node, Constants.AssemblyRegistryName);
            ix++;

            if (ix > 0)
                CurrentTypeWriter.Write(node, ", ");
            CurrentTypeWriter.Write(node, Constants.AssemblyDefineClassName);
            CurrentTypeWriter.Write(node, " : \"");
            CurrentTypeWriter.Write(node, Guid.NewGuid().ToString());
            CurrentTypeWriter.Write(node, "\"");

            CurrentTypeWriter.Write(node, " }");
            //base.VisitAnonymousObjectCreationExpression(node);
        }

        public override void VisitImplicitObjectCreationExpression(ImplicitObjectCreationExpressionSyntax node)
        {
            var tSymbol = _global.TryGetTypeSymbol(node, this);
            var type = tSymbol == null ? InferType(node) : default;
            WriteObjectCreation(node, type.type, tSymbol ?? type.typeSymbol, null, node.ArgumentList.Arguments.Select(e => new CodeNode(e)), node.Initializer);
            //base.VisitImplicitObjectCreationExpression(node);
        }

        public override void VisitObjectCreationExpression(ObjectCreationExpressionSyntax node)
        {
            EnsureImported(node.Type);
            var type = CodeSymbol.From(node.Type, SymbolKind.NamedType);
            WriteObjectCreation(node, node.Type, null, null, node.ArgumentList?.Arguments.Select(e => new CodeNode(e)), node.Initializer);
            memberAccesChainCurrentType = type;
            //base.VisitObjectCreationExpression(node);
        }
    }
}
