using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NetJs.Translator.CSharpToJavascript.SyntaxEmitter.Array
{
    /// <summary>
    /// Handle likes of iarray[3] where iarray is an inline array. Rewrite as iarray.$fieldsArray[3]
    /// Handle likes of iarray[0..3] where iarray is an inline array. Rewrite as iarray.$fieldsAsROSpan<T>(0, 3)
    /// </summary>
    sealed class InlineArrayIndexingSyntaxEmitter : SyntaxEmitter<ElementAccessExpressionSyntax>
    {
        public override bool TryEmit(ElementAccessExpressionSyntax node, TranslatorSyntaxVisitor visitor)
        {
            if (node.ArgumentList.Arguments.Count == 1)
            {
                var type = visitor.Global.GetTypeSymbol(node.Expression, visitor);
                if (type != null && visitor.Global.IsInlineArray(type, out var size, out var elementType))
                {
                    var argument = node.ArgumentList.Arguments[0];
                    visitor.Visit(node.Expression);
                    visitor.CurrentTypeWriter.Write(node, ".");
                    if (argument.Expression.IsKind(SyntaxKind.RangeExpression))
                    {
                        var range = (RangeExpressionSyntax)argument.Expression;
                        visitor.CurrentTypeWriter.Write(node, Constants.StructFieldsAsSpanName);
                        visitor.CurrentTypeWriter.Write(node, "(");
                        visitor.CurrentTypeWriter.Write(node, elementType.ComputeOutputTypeName(visitor.Global));
                        visitor.CurrentTypeWriter.Write(node, ", ");
                        if (range.LeftOperand != null)
                        {
                            using (ImplicitConversionSyntaxEmitter.Disable(range.LeftOperand))
                                visitor.Visit(range.LeftOperand);
                        }
                        else
                            visitor.CurrentTypeWriter.Write(node, "0");
                        visitor.CurrentTypeWriter.Write(node, ", ");
                        if (range.RightOperand != null)
                        {
                            using (ImplicitConversionSyntaxEmitter.Disable(range.RightOperand))
                                visitor.Visit(range.RightOperand);
                        }
                        else
                            visitor.CurrentTypeWriter.Write(node, "-1");
                        visitor.CurrentTypeWriter.Write(node, ")");
                    }
                    else
                    {
                        visitor.CurrentTypeWriter.Write(node, Constants.StructFieldsAsArrayName);
                        visitor.CurrentTypeWriter.Write(node, "[");
                        visitor.Visit(argument);
                        visitor.CurrentTypeWriter.Write(node, "]");
                    }
                    return true;
                }
            }
            return false;
        }
    }
}
