using LivingThing.Core.Frameworks.Common.OneOf;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NetJs.Translator.CSharpToJavascript;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace NetJs.Translator.CSharpToJavascript
{
    public partial class TranslatorSyntaxVisitor
    {
        public IMethodSymbol? GetGetIndexer(OneOf<ElementAccessExpressionSyntax, ElementBindingExpressionSyntax> element)
        {
            ExpressionSyntax expression;
            if (element.IsT1)
            {
                if (element.AsT1.Parent.IsKind(SyntaxKind.ConditionalAccessExpression))
                    expression = ((ConditionalAccessExpressionSyntax)element.AsT1.Parent!).Expression;
                else if (element.AsT1.Parent.IsKind(SyntaxKind.SimpleAssignmentExpression)&& element.AsT1.Parent.Parent.IsKind(SyntaxKind.ConditionalAccessExpression))
                    expression = ((ConditionalAccessExpressionSyntax)element.AsT1.Parent!.Parent).Expression;
                else
                    return null;
            }
            else
            {
                expression = element.AsT0.Expression;
            }
            foreach (var sm in _semanticModels)
            {
                if (sm.SyntaxTree == expression.SyntaxTree)
                {
                    var symbol = sm.GetSymbolInfo(expression.Parent!).Symbol;
                    if (symbol?.Kind == SymbolKind.Property)
                    {
                        if (!_global.IsExtern(symbol))
                        {
                            var getMethod = ((IPropertySymbol)symbol).GetMethod;
                            if (getMethod != null)
                                return getMethod;
                        }
                    }
                }
            }
            var arguments = element.IsT0 ? element.AsT0.ArgumentList.Arguments : element.AsT1!.ArgumentList.Arguments;
            var targetType = _global.TryGetTypeSymbol(expression, this);
            if (targetType != null && !_global.IsExtern(targetType))
            {
                var propertyIndexers = targetType.GetMembers("get_Item", _global).Where(e => e is IMethodSymbol p && p.Parameters.Count() == arguments.Count).Cast<IMethodSymbol>().ToList();
                var bestIndexer = GetBestOverloadMethod(targetType, propertyIndexers, null, arguments.Select(e => new CodeNode(e)), null, out _);
                return bestIndexer;
            }
            return null;
        }

        public IMethodSymbol? GetSetIndexer(OneOf<ElementAccessExpressionSyntax, ElementBindingExpressionSyntax> element, ExpressionSyntax value)
        {
            ExpressionSyntax expression;
            if (element.IsT1)
            {
                if (element.AsT1.Parent.IsKind(SyntaxKind.ConditionalAccessExpression))
                    expression = ((ConditionalAccessExpressionSyntax)element.AsT1.Parent!).Expression;
                else if (element.AsT1.Parent.IsKind(SyntaxKind.SimpleAssignmentExpression) && element.AsT1.Parent.Parent.IsKind(SyntaxKind.ConditionalAccessExpression))
                    expression = ((ConditionalAccessExpressionSyntax)element.AsT1.Parent!.Parent).Expression;
                else
                    return null;
            }
            else
            {
                expression = element.AsT0.Expression;
            }
            foreach (var sm in _semanticModels)
            {
                if (sm.SyntaxTree == expression.SyntaxTree)
                {
                    var symbol = sm.GetSymbolInfo(expression.Parent!).Symbol;
                    if (symbol?.Kind == SymbolKind.Property)
                    {
                        if (!_global.IsExtern(symbol))
                        {
                            var setMethod = ((IPropertySymbol)symbol).SetMethod;
                            if (setMethod != null)
                                return setMethod;
                        }
                    }
                }
            }
            var arguments = element.IsT0 ? element.AsT0.ArgumentList.Arguments : element.AsT1!.ArgumentList.Arguments;
            var targetType = _global.TryGetTypeSymbol(expression, this);
            if (targetType != null && !_global.IsExtern(targetType))
            {
                var propertyIndexers = targetType.GetMembers("set_Item", _global).Where(e => e is IMethodSymbol p && p.Parameters.Count() == arguments.Count + 1).Cast<IMethodSymbol>().ToList();
                var bestIndexer = GetBestOverloadMethod(targetType, propertyIndexers, null, [.. arguments, value], null, out _);
                return bestIndexer;
            }
            return null;
        }
    }
}
