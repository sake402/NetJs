using NetJs.Translator.CSharpToJavascript;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace NetJs.Translator.CSharpToJavascript
{
    public partial class TranslatorSyntaxVisitor
    {
        public void WriteLazyVariable(CSharpSyntaxNode node, ExpressionSyntax expression)
        {
            WriteMethodInvocation(node, "System.Runtime.CompilerServices.RuntimeHelpers.LazyValue", arguments: [new CodeNode(() =>
            {
                CurrentTypeWriter.Write(node, "() => ");
                Visit(expression);
                //Writer.Write(node, ";");
            })]);
        }

        public override void VisitLocalDeclarationStatement(LocalDeclarationStatementSyntax node)
        {
            CurrentTypeWriter.Write(node, "", true);
            base.VisitLocalDeclarationStatement(node);
            CurrentTypeWriter.WriteLine(node, ";");
            if (node.UsingKeyword.Text.Length > 0)
            {
                var block = node.FindClosestParent<BlockSyntax>() ?? throw new InvalidOperationException();
                var blockClosure = CurrentTypeWriter.GetClosureOf(block) ?? throw new InvalidOperationException();
                CurrentTypeWriter.WriteLine(node, "try", true);
                CurrentTypeWriter.WriteLine(node, "{", true);
                blockClosure.OnBlockClosing(() =>
                {
                    CurrentTypeWriter.WriteLine(node, "}", true);
                    CurrentTypeWriter.WriteLine(node, "finally", true);
                    CurrentTypeWriter.WriteLine(node, "{", true);
                    foreach (var variable in node.Declaration.Variables)
                    {
                        var declarationType = _global.TryGetTypeSymbol(variable, this);
                        if (declarationType != null && declarationType.AllInterfaces.Any(it => SymbolEqualityComparer.Default.Equals(it, _global.SystemIDisposable)))
                        {
                            WriteMethodInvocation(node, "System.IDisposable.Dispose", lhsExpression: new CodeNode(() =>
                            {
                                CurrentTypeWriter.Write(node, $"{variable.Identifier.ResolveIdentifierName()}?", true);
                            }));
                            CurrentTypeWriter.WriteLine(node, ";");
                        }
                        else if (declarationType != null && declarationType.AllInterfaces.Any(it => SymbolEqualityComparer.Default.Equals(it, _global.SystemIAsyncDisposable)))
                        {
                            CurrentTypeWriter.WriteLine(node, $"if ({variable.Identifier.ResolveIdentifierName()} !== null)", true);
                            CurrentTypeWriter.WriteLine(node, "{", true);
                            CurrentTypeWriter.Write(node, "await ", true);
                            WriteMethodInvocation(node, "System.IAsyncDisposable.DisposeAsync", lhsExpression: new CodeNode(() =>
                            {
                                CurrentTypeWriter.Write(node, $"{variable.Identifier.ResolveIdentifierName()}");
                            }));
                            CurrentTypeWriter.WriteLine(node, ";");
                            CurrentTypeWriter.WriteLine(node, "}", true);
                        }
                        else
                        {
                            if (declarationType != null)
                            {
                                CurrentTypeWriter.Write(node, $"{variable.Identifier.ResolveIdentifierName()}?.", true);
                                WriteMemberName(node, declarationType, node.AwaitKeyword.Text.Length > 0 ? "DisposeAsync" : "Dispose");
                                CurrentTypeWriter.WriteLine(node, "()");
                            }
                            else
                            {
                                CurrentTypeWriter.WriteLine(node, $"{variable.Identifier.ResolveIdentifierName()}?.Dispose{(node.AwaitKeyword.Text.Length > 0 ? "Async" : "")}()", true);
                            }
                        }
                    }
                    CurrentTypeWriter.WriteLine(node, "}", true);
                });
            }
        }

        List<VariableDeclarationSyntax> switchCaseDefinedVariable = new List<VariableDeclarationSyntax>();
        bool SwitchCaseHasDefinedVariable(VariableDeclarationSyntax variable) => switchCaseDefinedVariable.Contains(variable);
        void MarkSwitchCaseHasDefinedVariable(VariableDeclarationSyntax variable) => switchCaseDefinedVariable.Add(variable);


        public override void VisitVariableDeclaration(VariableDeclarationSyntax node)
        {
            EnsureImported(node.Type);
            var vType = node.Type;
            //bool isRef = false;
            if (vType.IsKind(SyntaxKind.RefType))
            {
                vType = ((RefTypeSyntax)vType).Type;
                //isRef = true;
            }
            var variableType = _global.TryGetSymbol(vType, this/*, out _, out _*/);
            IDisposable? disposeDelegateType = null;
            if (variableType is ITypeSymbol ts)
            {
                if (ts.IsDelegate(out var delegateReturnType, out var delegateParameterTypes))
                {
                    disposeDelegateType = CurrentClosure.DefineAnonymousMethodParameterTypes(delegateReturnType == null ? delegateParameterTypes! : [.. delegateParameterTypes!, delegateReturnType]);
                }
            }
            if (node.Variables.ToString().Contains("scalarValue"))
            {

            }
            //In a goto state machine, we already define this variable in the initializer phase
            if (gotoVariableDeclarationActive)
            {
                CurrentTypeWriter.Write(node, $"/*{node.Type.ToString().Trim()}*/ ", true);
                CurrentTypeWriter.Write(node, gotoGeneratorActive > 0 ? "var " : "let ", true);
            }
            else if (!GotoHasDefinedVariable(node) && !SwitchCaseHasDefinedVariable(node))
            {
                CurrentTypeWriter.Write(node, $"/*{node.Type.ToString().Trim()}*/ ");
                CurrentTypeWriter.Write(node, gotoGeneratorActive > 0 ? "var " : "let ");
            }
            VisitChildren(node.Variables, ", ");
            disposeDelegateType?.Dispose();
            //base.VisitVariableDeclaration(node);
        }

        public override void VisitVariableDeclarator(VariableDeclaratorSyntax node)
        {
            if (gotoVariableDeclarationActive)
            {
                CurrentTypeWriter.Write(node, node.Identifier.ResolveIdentifierName());
                return;
            }
            var parent = (VariableDeclarationSyntax)node.Parent!;
            CurrentTypeWriter.Write(node, node.Identifier.ResolveIdentifierName());
            var localSymbol = _global.TryGetSymbol(node, this/*, out _, out _*/);
            if (localSymbol != null)
            {
                CurrentClosure.DefineIdentifierType(node.Identifier.ValueText, CodeSymbol.From(localSymbol));
            }
            else if (!parent.Type.IsVar)
            {
                //Register type lookups for this vairable in the current closure
                CurrentClosure.DefineIdentifierType(node.Identifier.ValueText, CodeSymbol.From(parent.Type, SymbolKind.Local));
            }
            else if (node.Initializer != null)
            {
                var returnType = GetExpressionReturnSymbol(node.Initializer.Value);
                //Register type lookups for this vairable in the current closure
                CurrentClosure.DefineIdentifierType(node.Identifier.ValueText, returnType);
            }
            else if (memberAccesChainCurrentType.TypeSyntaxOrSymbol != null)
            {
                CurrentClosure.DefineIdentifierType(node.Identifier.ValueText, memberAccesChainCurrentType);
            }
            base.VisitVariableDeclarator(node);
        }

        public override void VisitDeclarationExpression(DeclarationExpressionSyntax node)
        {
            if (node.Designation.IsKind(SyntaxKind.DiscardDesignation))
            {
                CurrentTypeWriter.Write(node, $"{_global.GlobalName}.{Constants.DiscardRefName}()");
            }
            else
            {
                CurrentTypeWriter.Write(node, $"/*{node.Type}*/ ");
                CurrentTypeWriter.Write(node, $"let ");
                Visit(node.Designation);
            }
            //base.VisitDeclarationExpression(node);
        }

        public override void VisitParenthesizedVariableDesignation(ParenthesizedVariableDesignationSyntax node)
        {
            CurrentTypeWriter.Write(node, " [ ");
            int i = 0;
            foreach (var v in node.Variables)
            {
                if (i > 0)
                    CurrentTypeWriter.Write(node, ", ");
                Visit(v);
                i++;
            }
            CurrentTypeWriter.Write(node, " ]");
            //base.VisitParenthesizedVariableDesignation(node);
        }

        public override void VisitSingleVariableDesignation(SingleVariableDesignationSyntax node)
        {
            //Writer.InsertInCurrentClosure($"let {node.Identifier.ValueText};", true);
            CurrentTypeWriter.Write(node, node.Identifier.ResolveIdentifierName());
            //base.VisitSingleVariableDesignation(node);
        }

        public override void VisitDiscardDesignation(DiscardDesignationSyntax node)
        {
            CurrentTypeWriter.Write(node, $"_{++CurrentTypeWriter.CurrentClosure.NameManglingSeed}");
            //base.VisitDiscardDesignation(node);
        }
    }
}
