using NetJs.Translator.CSharpToJavascript;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace NetJs.Translator.CSharpToJavascript
{
    public partial class TranslatorSyntaxVisitor
    {
        void WriteForEach(CommonForEachStatementSyntax node, object variable, TypeSyntax? variableType)
        {
            var enumerationTargetRhsTypeSymbol = _global.TryGetTypeSymbol(node.Expression, this);
            //bool isArray = enumerationTargetRhsTypeSymbol?.IsArray(out var elementType) ?? false;

            OpenClosure(node);
            bool isAsync = node.AwaitKeyword.ValueText.Length > 0;
            string? asyncModifier = isAsync ? "Async" : null;
            var iEnumerableTTypeSymbol = isAsync ? _global.SystemIAsyncEnumerableT : _global.SystemIEnumerableT;
            var iEnumerableTGetEnumerator = (IMethodSymbol)(iEnumerableTTypeSymbol.GetMembers(isAsync ? "GetAsyncEnumerator" : "GetEnumerator", _global).First());
            var iEnumerableTGetEnumeratorMethodMetadata = _global.GetRequiredMetadata(iEnumerableTGetEnumerator);
            string getEnumeratorInvocationName = iEnumerableTGetEnumeratorMethodMetadata.InvocationName ?? iEnumerableTGetEnumerator.Name;

            var enumeratorTypeSymbol = iEnumerableTGetEnumerator.ReturnType;

            //var enumerationRhsType = GetExpressionReturnSymbol(node.Expression);

            ITypeSymbol? enumeratorItemTypeSymbol = null;
            string? enumeratorMoveNextInvocationName = null;
            string? enumeratorCurrentInvocationName = null;

            IMethodSymbol? directGetEnumerator = null;

            IMethodSymbol? enumeratorMoveNext = null;
            IPropertySymbol? enumeratorCurrent = null;

            if (enumerationTargetRhsTypeSymbol != null)
            {
                //enumerableTypeSymbol = enumerableTypeSymbol.Construct([enumerationTargetRhsTypeSymbol]);
                //If we can get the enumerator directly on the target, we dont need to call the interface method
                //This is espcially useful if the target doesn't actually implement the IEnumerable Interface
                directGetEnumerator = enumerationTargetRhsTypeSymbol.TypeKind != TypeKind.Interface ?
                   (IMethodSymbol?)(enumerationTargetRhsTypeSymbol.GetMembers(isAsync ? "GetAsyncEnumerator" : "GetEnumerator", _global).FirstOrDefault()) : null;
                if (directGetEnumerator != null)
                {
                    var directGetEnumeratorMetadata = _global.GetRequiredMetadata(directGetEnumerator);
                    enumeratorTypeSymbol = directGetEnumerator.ReturnType;
                    getEnumeratorInvocationName = directGetEnumeratorMetadata.InvocationName ?? directGetEnumerator.Name;
                    enumeratorMoveNextInvocationName = GetMemberName(enumeratorTypeSymbol, isAsync ? "MoveNextAsync" : "MoveNext");
                    enumeratorCurrentInvocationName = GetMemberName(enumeratorTypeSymbol, "Current");
                    enumeratorMoveNext = (IMethodSymbol?)(enumeratorTypeSymbol.GetMembers(isAsync ? "MoveNextAsync" : "MoveNext", _global).FirstOrDefault());
                    enumeratorCurrent = (IPropertySymbol?)(enumeratorTypeSymbol.GetMembers("Current", _global).FirstOrDefault());
                    enumeratorItemTypeSymbol ??= enumeratorCurrent?.Type;
                }
                else
                {
                    if (enumerationTargetRhsTypeSymbol.IsArray(out var elementType))
                    {
                        enumeratorItemTypeSymbol = elementType;
                        iEnumerableTTypeSymbol = ((INamedTypeSymbol)iEnumerableTTypeSymbol).Construct([enumeratorItemTypeSymbol]);
                    }
                    else if (!enumerationTargetRhsTypeSymbol.IsEnumerable(out _) &&
                        !enumerationTargetRhsTypeSymbol.IsEnumerable() &&
                        !enumerationTargetRhsTypeSymbol.IsAsyncEnumerable(out _))
                    {
                        var ienumerable = enumerationTargetRhsTypeSymbol.AllInterfaces.FirstOrDefault(o => o.IsEnumerable(out _) || o.IsAsyncEnumerable(out _)) ??
                            enumerationTargetRhsTypeSymbol.AllInterfaces.First(o => o.IsEnumerable() || o.IsAsyncEnumerable(out _));
                        enumeratorItemTypeSymbol = ienumerable.TypeArguments.FirstOrDefault() ?? _global.Compilation.ObjectType;
                        iEnumerableTTypeSymbol = ((INamedTypeSymbol)iEnumerableTTypeSymbol).Construct([enumeratorItemTypeSymbol]);
                    }
                    else if (enumerationTargetRhsTypeSymbol.IsEnumerable())
                    {
                        enumeratorItemTypeSymbol = _global.SystemObject;
                        iEnumerableTTypeSymbol = _global.SystemIEnumerable;
                    }
                    else
                    {
                        enumeratorItemTypeSymbol = ((INamedTypeSymbol)enumerationTargetRhsTypeSymbol).TypeArguments[0];
                        iEnumerableTTypeSymbol = ((INamedTypeSymbol)iEnumerableTTypeSymbol).Construct([enumeratorItemTypeSymbol]);
                    }

                    INamedTypeSymbol enumeratorSymbol;
                    if (SymbolEqualityComparer.Default.Equals(iEnumerableTTypeSymbol, _global.SystemIEnumerable))
                    {
                        enumeratorSymbol = _global.SystemIEnumerator;
                    }
                    else
                    {
                        enumeratorSymbol = isAsync ? _global.SystemIAsyncEnumeratorT : _global.SystemIEnumeratorT;
                        enumeratorSymbol = enumeratorSymbol.Construct([enumeratorItemTypeSymbol]);
                    }

                    iEnumerableTGetEnumerator = (IMethodSymbol)(iEnumerableTTypeSymbol.GetMembers(isAsync ? "GetAsyncEnumerator" : "GetEnumerator", _global).First());
                    iEnumerableTGetEnumeratorMethodMetadata = _global.GetRequiredMetadata(iEnumerableTGetEnumerator);
                    getEnumeratorInvocationName = iEnumerableTGetEnumeratorMethodMetadata.InvocationName ?? iEnumerableTGetEnumerator.Name;
                    enumeratorTypeSymbol = iEnumerableTGetEnumerator.ReturnType;

                    enumeratorMoveNext = (IMethodSymbol)(enumeratorSymbol.GetMembers(isAsync ? "MoveNextAsync" : "MoveNext", _global).First());
                    var enumeratorMoveNextMethodMetadata = _global.GetRequiredMetadata(enumeratorMoveNext);
                    enumeratorMoveNextInvocationName = enumeratorMoveNextMethodMetadata.InvocationName ?? enumeratorMoveNext.Name;

                    enumeratorCurrent = (IPropertySymbol)(enumeratorSymbol.GetMembers("Current", _global).First());
                    var enumeratorCurrentMethodMetadata = _global.GetRequiredMetadata(enumeratorCurrent);
                    enumeratorCurrentInvocationName = enumeratorCurrentMethodMetadata.InvocationName ?? enumeratorCurrent.Name;

                }
                var enumeratorVariableSymbol = _global.TryGetSymbol(node, this/*, out _, out _*/) as ILocalSymbol;
                if (enumeratorVariableSymbol != null)
                {
                    if (variable is SyntaxToken identifierName)
                        CurrentClosure.DefineIdentifierType(identifierName.ValueText, CodeSymbol.From(enumeratorVariableSymbol));
                }
            }


            var enumarableName = $"$en{++CurrentTypeWriter.CurrentClosure.NameManglingSeed}";
            CurrentTypeWriter.Write(node, $"let {enumarableName} = ", true);

            if (directGetEnumerator != null)
            {
                TrimmerMarkCurrentClosureDependsOn(directGetEnumerator);
                WriteMethodInvocation(node, directGetEnumerator, null, null, node.Expression, iEnumerableTTypeSymbol);
                CurrentTypeWriter.WriteLine(node, $";");
            }
            else
            {
                TrimmerMarkCurrentClosureDependsOn(iEnumerableTGetEnumerator);
                WriteVariableAssignment(node, null, iEnumerableTTypeSymbol, null, node.Expression, enumerationTargetRhsTypeSymbol);
                //Visit(node.Expression);
                CurrentTypeWriter.Write(node, $"{(getEnumeratorInvocationName[0] == '[' ? "" : ".")}{getEnumeratorInvocationName}(");
                if (isAsync)
                {
                    var cancellationToken = (INamedTypeSymbol)_global.GetSymbol("System.Threading.CancellationToken", this);
                    WriteMemberAccess(node, null, cancellationToken, "None", null);
                }
                CurrentTypeWriter.WriteLine(node, $");");
            }
            //if (isAsync)
            //{
            //    CurrentTypeWriter.Write(node, $"while (await ", true);
            //    WriteMethodInvocation(node, "System.Runtime.CompilerServices.RuntimeHelpers.TaskToPromise", arguments: [new CodeNode(() => {
            //        CurrentTypeWriter.Write(node, enumarableName);
            //        CurrentTypeWriter.Write(node, ".");
            //        CurrentTypeWriter.Write(node, enumeratorMoveNextInvocationName!);
            //        CurrentTypeWriter.Write(node, "()");
            //    })]);
            //    CurrentTypeWriter.WriteLine(node, $")");
            //}
            //else
            if (enumeratorMoveNext != null)
                TrimmerMarkCurrentClosureDependsOn(enumeratorMoveNext);
            if (enumeratorCurrent != null)
                TrimmerMarkCurrentClosureDependsOn(enumeratorCurrent);
            if (isAsync)
            {
                CurrentTypeWriter.Write(node, $"while (", true);
                WriteAwait(node, new CodeNode(() =>
                {
                    CurrentTypeWriter.Write(node, enumarableName);
                    CurrentTypeWriter.Write(node, enumeratorMoveNextInvocationName![0] == '[' ? "" : ".");
                    CurrentTypeWriter.Write(node, enumeratorMoveNextInvocationName);
                    CurrentTypeWriter.Write(node, "()");
                })
                { Type = enumeratorMoveNext != null ? _global.GetTypeSymbol(enumeratorMoveNext) : null });
                CurrentTypeWriter.WriteLine(node, ")");
            }
            else
            {
                CurrentTypeWriter.WriteLine(node, $"while ({enumarableName}{(enumeratorMoveNextInvocationName![0] == '[' ? "" : ".")}{enumeratorMoveNextInvocationName}())", true);
            }
            //if (!node.Statement.IsKind(SyntaxKind.Block))
            CurrentTypeWriter.WriteLine(node, "{", true);
            var readCurrent = $"{enumarableName}{(enumeratorCurrentInvocationName![0] == '[' ? "" : ".")}{enumeratorCurrentInvocationName}{(((variableType == null || !variableType.IsKind(SyntaxKind.RefType)) && (enumeratorCurrent?.GetRefKind() ?? RefKind.None) != RefKind.None) ? $".{Constants.RefValueName}" : "")}";
            if (variable is SyntaxToken identifierName2)
            {
                CurrentTypeWriter.WriteLine(node, $"let {identifierName2.ResolveIdentifierName()} = {readCurrent};", true);
            }
            else if (variable is DeclarationExpressionSyntax dp && dp.Designation is ParenthesizedVariableDesignationSyntax pv)
            {
                CurrentTypeWriter.Write(node, "let [ ", true);
                int ix = 0;
                List<int>? flattenedIndex = null;
                void ExpandParenthesizedVariables(ParenthesizedVariableDesignationSyntax variables)
                {
                    foreach (var t in variables.Variables)
                    {
                        if (t.IsKind(SyntaxKind.DiscardDesignation))
                        {
                            if (ix > 0)
                                CurrentTypeWriter.Write(node, ", ");
                            CurrentTypeWriter.Write(node, "_");
                            CurrentTypeWriter.Write(node, ix.ToString());
                            ix++;
                        }
                        else if (t is SingleVariableDesignationSyntax svd)
                        {
                            if (ix > 0)
                                CurrentTypeWriter.Write(node, ", ");
                            CurrentTypeWriter.Write(node, svd.Identifier.ValueText);
                            ix++;
                        }
                        else if (t is ParenthesizedVariableDesignationSyntax pv2)
                        {
                            flattenedIndex ??= new();
                            flattenedIndex.Add(ix);
                            ExpandParenthesizedVariables(pv2);
                        }
                    }
                }
                ExpandParenthesizedVariables(pv);
                CurrentTypeWriter.Write(node, " ] = ");
                CurrentTypeWriter.Write(node, Constants.GlobalName);
                CurrentTypeWriter.Write(node, ".");
                CurrentTypeWriter.Write(node, Constants.DestructureName);
                CurrentTypeWriter.Write(node, "(");
                CurrentTypeWriter.Write(node, readCurrent);
                CurrentTypeWriter.Write(node, ", ");
                CurrentTypeWriter.Write(node, (flattenedIndex?.Sum() ?? pv.Variables.Count).ToString());
                if (flattenedIndex?.Count > 0)
                {
                    CurrentTypeWriter.Write(node, ", [");
                    CurrentTypeWriter.Write(node, string.Join(", ", flattenedIndex));
                    CurrentTypeWriter.Write(node, "]");
                }
                CurrentTypeWriter.WriteLine(node, ");");
                if (enumeratorItemTypeSymbol != null)
                {
                    TrimmerMarkCurrentClosureDependsOnDeconstructTypeMember(enumeratorItemTypeSymbol);
                }
            }
            else if (variable is TupleExpressionSyntax tp)
            {
                var i = ++CurrentTypeWriter.CurrentClosure.NameManglingSeed;
                CurrentTypeWriter.WriteLine(node, $"let $t{i} = {readCurrent};", true);
                int item = 0;
                var tuple = _global.SystemValueTuple(tp.Arguments.Count);
                var items = tuple.GetMembers().Where(m => m.Name.StartsWith("Item")).OrderBy(e => e.Name).ToArray();
                foreach (var t in tp.Arguments)
                {
                    item++;
                    if (t.Expression.IsKind(SyntaxKind.DiscardPattern))
                        continue;
                    if (t.Expression is IdentifierNameSyntax id && id.Identifier.ValueText == "_")
                        continue;
                    if (t.Expression is DeclarationExpressionSyntax de && de.Designation.IsKind(SyntaxKind.DiscardDesignation))
                        continue;
                    CurrentTypeWriter.Write(t.Expression, "", true);
                    Visit(t.Expression);
                    //CurrentTypeWriter.WriteLine(node, $" = $t{i}.Item{item};");
                    CurrentTypeWriter.Write(node, $" = $t{i}.");
                    WriteMemberName(node, tuple, items[item - 1]);
                    CurrentTypeWriter.WriteLine(node, $";");
                }
            }
            Visit(node.Statement);
            //if (!node.Statement.IsKind(SyntaxKind.Block))
            CurrentTypeWriter.WriteLine(node, "}", true);
            CloseClosure(node);
        }

        public override void VisitForEachStatement(ForEachStatementSyntax node)
        {
            WriteForEach(node, node.Identifier, node.Type);
            //base.VisitForEachStatement(node);
        }

        public override void VisitForEachVariableStatement(ForEachVariableStatementSyntax node)
        {
            WriteForEach(node, node.Variable, null);
            //base.VisitForEachVariableStatement(node);
        }

        public override void VisitForStatement(ForStatementSyntax node)
        {
            ExpressionSyntax? rewittenCondition = null;
            if (node.Condition != null)
            {
                bool conditionIsAlwaysFalse = _global.EvaluateConditionalExpressionAsConstant(node.Condition, this, out rewittenCondition) == false;
                if (conditionIsAlwaysFalse)
                {
                    CurrentTypeWriter.WriteLine(node, $"//for {node.Condition.ToString().Replace("\r", "").Replace("\n", "")} {{ ... }}", true);
                    return;
                }
            }
            OpenClosure(node);
            CurrentTypeWriter.Write(node, "for(", true);
            if (node.Declaration != null)
                Visit(node.Declaration);
            else if (node.Initializers.Count > 0)
            {
                int ix = 0;
                foreach (var init in node.Initializers)
                {
                    if (ix > 0)
                        CurrentTypeWriter.Write(node, ", ");
                    Visit(init);
                    ix++;
                }
            }
            CurrentTypeWriter.Write(node, "; ");
            if (node.Condition != null)
                Visit(rewittenCondition ?? node.Condition);
            CurrentTypeWriter.Write(node, "; ");
            int i = 0;
            foreach (var inc in node.Incrementors)
            {
                if (i > 0)
                    CurrentTypeWriter.Write(node, ", ");
                Visit(inc);
                i++;
            }
            CurrentTypeWriter.WriteLine(node, ")");
            if (!node.Statement.IsKind(SyntaxKind.Block))
                CurrentTypeWriter.WriteLine(node, "{", true);
            Visit(node.Statement);
            if (!node.Statement.IsKind(SyntaxKind.Block))
                CurrentTypeWriter.WriteLine(node, "}", true);
            CloseClosure(node);
        }

    }
}
