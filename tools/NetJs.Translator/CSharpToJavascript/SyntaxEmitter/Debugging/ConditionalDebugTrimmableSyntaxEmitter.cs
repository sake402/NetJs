using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUglify.JavaScript.Syntax;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

namespace NetJs.Translator.CSharpToJavascript.SyntaxEmitter.Debugging
{
    internal class ConditionalDebugTrimmableSyntaxEmitter : SyntaxEmitter<ExpressionStatementSyntax>
    {
        public static bool IsConditionalDebug(SyntaxNode node, TranslatorSyntaxVisitor visitor)
        {
            var mt = visitor.Global.GetSymbol(node, visitor);
            if (mt.Kind == SymbolKind.Method && visitor.Global.HasAttribute(mt, typeof(ConditionalAttribute).FullName!, visitor, false, out var args) && args![0]!.ToString() == "DEBUG")
            {
                return true;
            }
            return false;
        }
        public override bool TryEmit(ExpressionStatementSyntax node, TranslatorSyntaxVisitor visitor)
        {
            if (_processing.Value!.Contains(node))
                return false;
            if (node.Expression.IsKind(SyntaxKind.InvocationExpression) && IsConditionalDebug(node.Expression, visitor))
            {
                _processing.Value.Push(node);
                try
                {
                    visitor.WriteDebugOnlyTrimmableBoundary(node, node);
                }
                finally
                {
                    _processing.Value.Pop();
                }
                return true;
            }
            return false;
        }
    }
}
