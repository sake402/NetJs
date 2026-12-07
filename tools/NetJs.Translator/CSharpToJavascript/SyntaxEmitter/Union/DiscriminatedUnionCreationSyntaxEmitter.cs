using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.Text;

namespace NetJs.Translator.CSharpToJavascript.SyntaxEmitter.Union
{
    //sealed class DiscriminatedUnionCreationSyntaxEmitter : SyntaxEmitter<CSharpSyntaxNode>
    //{
    //    public override bool TryEmit(CSharpSyntaxNode node, TranslatorSyntaxVisitor visitor)
    //    {
    //        if (_processing.Value!.Contains(node))
    //            return false;
    //        ITypeSymbol? left = null;
    //        ITypeSymbol? right = null;
    //        ExpressionSyntax? expression = null;
    //        if (node.Parent.IsKind(SyntaxKind.SimpleAssignmentExpression) &&
    //            node.Parent is AssignmentExpressionSyntax ass &&
    //            ass.Right == node)
    //        {
    //            left = visitor.Global.TryGetTypeSymbol(ass.Left, visitor);
    //            right = visitor.Global.TryGetTypeSymbol(ass.Right, visitor);
    //            expression = ass.Right;
    //        }
    //        else if (node.Parent.IsKind(SyntaxKind.EqualsValueClause) &&
    //            node.Parent is EqualsValueClauseSyntax eq &&
    //            eq.Value == node &&
    //            !eq.Value.IsKind(SyntaxKind.CastExpression) &&
    //            eq.Parent.IsKind(SyntaxKind.VariableDeclarator) &&
    //            eq.Parent is VariableDeclaratorSyntax vd)
    //        {
    //            left = visitor.Global.TryGetTypeSymbol(vd, visitor);
    //            right = visitor.Global.TryGetTypeSymbol(eq.Value, visitor);
    //            expression = eq.Value;
    //        }
    //        else if (node.IsKind(SyntaxKind.Argument) && node is ArgumentSyntax arg)
    //        {
    //            left = visitor.GetParameterSymbol(arg)?.Type;
    //            right = visitor.Global.TryGetTypeSymbol(arg.Expression, visitor);
    //            expression = arg.Expression;
    //        }
    //        else if (node.IsKind(SyntaxKind.CastExpression) && node is CastExpressionSyntax cast)
    //        {
    //            left = visitor.Global.TryGetTypeSymbol(cast.Type, visitor);
    //            right = visitor.Global.TryGetTypeSymbol(cast.Expression, visitor);
    //            expression = cast.Expression;
    //        }
    //        if (left != null && right != null && left.IsUnion)
    //        {
    //            var unionCtor = ((INamedTypeSymbol)left).Constructors.SingleOrDefault(s => s.Parameters.Length == 1 && SymbolEqualityComparer.Default.Equals(s.Parameters[0].Type, right));
    //            if (unionCtor != null)
    //            {
    //                _processing.Value.Push(node);
    //                try
    //                {
    //                    visitor.WriteConstructorCall(node, left, unionCtor, parameterArgs: [expression]);
    //                    return true;
    //                }
    //                finally { _processing.Value.Pop(); }
    //            }
    //        }
    //        return false;
    //    }
    //}
    sealed class DiscriminatedUnionCreationSyntaxEmitter : SyntaxEmitter<ExpressionSyntax>
    {
        public override bool TryEmit(ExpressionSyntax node, TranslatorSyntaxVisitor visitor)
        {
            if (_processing.Value!.Contains(node))
                return false;

            // Avoid double-wrapping explicit casts like `(Pet)cat` when visiting the inner `cat`
            if (node.Parent is CastExpressionSyntax)
                return false;

            ExpressionSyntax innerExpr = node;
            ITypeSymbol? targetType = null;
            ITypeSymbol? sourceType = null;
            SemanticModel? semanticModel = visitor.SemanticModels.FirstOrDefault(s => node.SyntaxTree == s.SyntaxTree);
            if (semanticModel == null)
                return false;
            if (node is CastExpressionSyntax cast)
            {
                innerExpr = cast.Expression;
                targetType = visitor.Global.TryGetTypeSymbol(cast.Type, visitor);
                sourceType = visitor.Global.TryGetTypeSymbol(innerExpr, visitor);
            }
            else
            {
                var typeInfo = semanticModel.GetTypeInfo(node);
                targetType = typeInfo.ConvertedType;
                sourceType = typeInfo.Type;
            }

            if (targetType is INamedTypeSymbol { IsUnion: true } unionType &&
                !SymbolEqualityComparer.Default.Equals(sourceType, unionType))
            {
                var unionCtor = FindMatchingUnionConstructor(semanticModel, unionType, innerExpr, sourceType);
                if (unionCtor != null)
                {
                    _processing.Value.Push(node);
                    try
                    {
                        visitor.WriteConstructorCall(node, unionType, unionCtor, parameterArgs: [innerExpr]);
                        return true;
                    }
                    finally
                    {
                        _processing.Value.Pop();
                    }
                }
            }

            return false;
        }

        private static IMethodSymbol? FindMatchingUnionConstructor(
            SemanticModel semanticModel,
            INamedTypeSymbol unionType,
            ExpressionSyntax expr,
            ITypeSymbol? sourceType)
        {
            if (sourceType != null)
            {
                var exact = unionType.Constructors.FirstOrDefault(c =>
                    c.Parameters.Length == 1 &&
                    SymbolEqualityComparer.Default.Equals(c.Parameters[0].Type, sourceType));
                if (exact != null)
                    return exact;
            }

            return unionType.Constructors.FirstOrDefault(c =>
                c.Parameters.Length == 1 &&
                semanticModel.ClassifyConversion(expr, c.Parameters[0].Type).IsImplicit);
        }

    }

}
