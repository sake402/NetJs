using NetJs.Translator.CSharpToJavascript;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NetJs.Translator.CSharpToJavascript.SyntaxEmitter;
using System.Diagnostics;

namespace NetJs.Translator.CSharpToJavascript
{
    public partial class TranslatorSyntaxVisitor
    {
        public const string ExplicitOperatorName = "op_Explicit";
        public const string ImplicitOperatorName = "op_Implicit";
        //operators we can safely rewite like a += b => a = a + b
        static readonly string[] RewitableOperators = ["+=", "-=", "*=", "/=", "%=", ">>=", "<<=", "|=", "&=", "^="];

        public IMethodSymbol? GetConverterMethod(ITypeSymbol fromType, ITypeSymbol toType)
        {
            IMethodSymbol? converterMethod = toType.GetMembers(ImplicitOperatorName)
                .Cast<IMethodSymbol>()
                .FirstOrDefault(e => SymbolEqualityComparer.Default.Equals(e.ReturnType, toType) && e.Parameters.Length == 1 && SymbolEqualityComparer.Default.Equals(e.Parameters[0].Type, fromType))
                ??
                fromType.GetMembers(ImplicitOperatorName)
                .Cast<IMethodSymbol>()
                .FirstOrDefault(e => SymbolEqualityComparer.Default.Equals(e.ReturnType, toType) && e.Parameters.Length == 1 && SymbolEqualityComparer.Default.Equals(e.Parameters[0].Type, fromType));
            return converterMethod;
        }

        public bool TryInvokeMethodOperator(CSharpSyntaxNode node,
            string _operator,
            ITypeSymbol? leftOperandType,
            CodeNode? leftOperand,
            ITypeSymbol? rightOperandType,
            IEnumerable<CodeNode> arguments,
            Action? prologue = null)
        {
            var conversion = node.FindClosestParent<ConversionOperatorDeclarationSyntax>();
            var conversionMethod = conversion != null ? _global.GetSymbol(conversion, this) : null;
            var rightOperand = arguments.FirstOrDefault();
            if (leftOperand != null)
            {
                if (leftOperandType == null && leftOperand.IsT0)
                {
                    leftOperandType = _global.TryGetTypeSymbol(leftOperand.AsT0, this);
                }
                if (leftOperand.IsT0 && (rightOperand?.IsT0 ?? false) && leftOperand.AsT0 == rightOperand.AsT0)
                {
                    rightOperand = arguments.Last();
                    rightOperandType ??= rightOperand.IsT0 ? _global.TryGetTypeSymbol(rightOperand.AsT0, this) : null;
                }
            }
            else if (leftOperandType == null)
            {
                leftOperand = arguments.First();
                rightOperand = arguments.Last();
                leftOperandType = leftOperand.IsT0 ? _global.TryGetTypeSymbol(leftOperand.AsT0, this) : null;
                rightOperandType ??= rightOperand.IsT0 ? _global.TryGetTypeSymbol(rightOperand.AsT0, this) : null;
                leftOperandType = leftOperandType ?? rightOperandType;
            }
            if (rightOperandType == null && rightOperand != null && rightOperand.IsT0)
            {
                rightOperandType = _global.TryGetTypeSymbol(rightOperand.AsT0, this);
            }
            //js can handle native numeric operation, no need to call operator
            if (leftOperandType != null &&
                rightOperandType != null &&
                (leftOperandType.IsNumberNumericType() || leftOperandType.IsLongNumericType()) &&
                (rightOperandType.IsNumberNumericType() || rightOperandType.IsLongNumericType()))
                return false;

            if (leftOperandType != null &&
                rightOperandType != null &&
                (_operator == "==" || _operator == "!=") &&
                leftOperandType.SpecialType == SpecialType.System_String &&
                rightOperandType.SpecialType == SpecialType.System_String)
                return false;

            if (leftOperandType != null &&
                rightOperandType != null &&
                (_operator == "&&" || _operator == "||") &&
                leftOperandType.SpecialType == SpecialType.System_Boolean &&
                rightOperandType.SpecialType == SpecialType.System_Boolean)
                return false;

            //Micro optimization. No need using equality operator for System.Type. All out types are RuntimeType
            if (leftOperandType != null &&
                rightOperandType != null &&
                (_operator == "==" || _operator == "!=") &&
                (leftOperandType.IsType("System.Type") || leftOperandType.IsType("System.RuntimeType")) &&
                (rightOperandType.IsType("System.Type") || rightOperandType.IsType("System.RuntimeType")))
                return false;


            bool IsAssignmentRewriteCandidate()
            {
                return true;
                //if (!leftOperand.IsKind(SyntaxKind.IdentifierName))
                //    return true;
                ////JS is funny. Without an operator to overload it, These expressions will return a number
                ////b = true;
                ////b &= false; //n becomes 0 number
                ////We override this behaviour using boolean operator
                //if (leftOperandType.IsJsBoolean())
                //    return true;
                //if (!leftOperandType.IsJsPrimitive())
                //    return true;
                ////we always need to rewite integer division so we can call the operator to truncate the remainder
                //if (_operator == "/=" && leftOperandType.IsJsNativeIntegerNumeric())
                //    return true;
                //return false;
            }
            Action? localPrologue = null;
            Action? localEpilogue = null;
            ///if we have an operator such as a+=b and the datatype is not a jsprimitive, rewrite it to a=a+b and visit it
            if (RewitableOperators.Contains(_operator) && leftOperand != null && leftOperandType != null && rightOperand != null && IsAssignmentRewriteCandidate())
            {
                localPrologue = () =>
                {
                    VisitNode(leftOperand);
                    CurrentTypeWriter.Write(node, " = ");
                };
                _operator = _operator.Substring(0, _operator.Length - 1);
                arguments = [leftOperand, rightOperand];

                //var kind = _operator switch
                //{
                //    "+=" => SyntaxKind.AddExpression,
                //    "-=" => SyntaxKind.SubtractExpression,
                //    "*=" => SyntaxKind.MultiplyExpression,
                //    "=" => SyntaxKind.DivideExpression,
                //    "%=" => SyntaxKind.ModuloExpression,
                //    "|=" => SyntaxKind.BitwiseOrExpression,
                //    "&=" => SyntaxKind.BitwiseAndExpression,
                //    "^=" => SyntaxKind.ExclusiveOrExpression,
                //    ">>=" => SyntaxKind.RightShiftExpression,
                //    "<<=" => SyntaxKind.LeftShiftExpression,
                //    _ => SyntaxKind.None
                //};
                //if (kind != SyntaxKind.None)
                //{
                //    var newNode = SyntaxFactory.AssignmentExpression(
                //        SyntaxKind.SimpleAssignmentExpression,
                //        leftOperand.WithoutLeadingTrivia().WithoutTrailingTrivia(),
                //        SyntaxFactory.BinaryExpression(
                //            kind,
                //            leftOperand.WithoutLeadingTrivia().WithoutTrailingTrivia(),
                //            rightOperand.WithoutLeadingTrivia().WithoutTrailingTrivia())
                //        );
                //    var mnewNode = (ExpressionStatementSyntax)node.Parent!.ReplaceNode(node, newNode)!;
                //    Visit(mnewNode.Expression);
                //    return true;
                //}
            }
            else if (_operator == "++" || _operator == "--")
            {
                if (node.IsKind(SyntaxKind.PreIncrementExpression)) //++value
                {
                    localPrologue = () =>
                    {
                        VisitNode(leftOperand);
                        CurrentTypeWriter.Write(node, " = ");
                    };
                }
                else if (node.IsKind(SyntaxKind.PostIncrementExpression)) //value++ => (()=>{ var oldp = value; value = value+1; return oldp; })()
                {
                    localPrologue = () =>
                    {
                        CurrentTypeWriter.WriteLine(node, $"(() => //{leftOperand}++");
                        CurrentTypeWriter.WriteLine(node, "{", true);
                        CurrentTypeWriter.Write(node, "const $old = ", true);
                        VisitNode(leftOperand);
                        CurrentTypeWriter.WriteLine(node, ";");
                        CurrentTypeWriter.Write(node, "", true);
                        VisitNode(rightOperand);
                        CurrentTypeWriter.Write(node, " = ");
                    };
                    localEpilogue = () =>
                    {
                        CurrentTypeWriter.WriteLine(node, ";");
                        CurrentTypeWriter.WriteLine(node, "return $old;", true);
                        CurrentTypeWriter.Write(node, "})()", true);
                    };
                }
            }
            if (leftOperandType is ITypeSymbol ts)
            {
                bool isNullable = false;
                if (ts.IsNullable(out var t))
                {
                    ts = t!;
                    isNullable = true;
                }
                if (isNullable && ts.TypeKind == TypeKind.Enum)
                {
                    ts = _global.SystemEnum;
                }
                bool isChecked = _global.Evaluate("checked", this) != null;
                IEnumerable<IMethodSymbol>? operators = null;
                if (isChecked)
                {
                    operators = ts.GetMembers(_operator.ResolveOperatorMethodName(arguments.Count(), true), _global, false/*operator must be defined on the containing type, not inherited*/).Cast<IMethodSymbol>();
                }
                if (operators == null || !operators.Any())
                    operators = ts.GetMembers(_operator.ResolveOperatorMethodName(arguments.Count()), _global, false/*operator must be defined on the containing type, not inherited*/).Cast<IMethodSymbol>();
                if (_operator == ExplicitOperatorName || _operator == ImplicitOperatorName)
                {
                    operators = operators.Where(e => e.ReturnType.Equals(leftOperandType, SymbolEqualityComparer.Default) && e.Parameters.First().Type.Equals(rightOperandType, SymbolEqualityComparer.Default));
                }
                operators = operators.ToList();
                var operatorMethod = GetBestOverloadMethod(ts, operators, null, arguments, null, out _);
                //fix recursive conversion call within itself
                if (conversionMethod != null && SymbolEqualityComparer.Default.Equals(operatorMethod, conversionMethod))
                    return false;
                if (operatorMethod is IMethodSymbol ms && ms.IsInvokable(_global))
                {
                    prologue?.Invoke();
                    localPrologue?.Invoke();
                    List<IDisposable>? dispose = null;
                    if (_operator == ImplicitOperatorName)
                    {
                        dispose = new();
                        foreach (var a in arguments)
                            if (a.IsT0)
                                dispose.Add(ImplicitConversionSyntaxEmitter.Disable(a.AsT0));
                    }
                    //If the operator is defined static on a Typeparameter, we make sure we write it as T.method()
                    WriteMethodInvocation(node, ms, null, arguments, ms.IsStatic && ts is ITypeParameterSymbol ttp ? new CodeNode(() =>
                    {
                        CurrentTypeWriter.Write(node, ts.Name);
                    }) : null, ms.IsStatic ? ts as ITypeParameterSymbol : null, null, false);
                    dispose?.ForEach(e => e.Dispose());
                    localEpilogue?.Invoke();
                    return true;
                }
            }
            //if the left is just a literal that could have being converted to any other numeric type
            //find the operator on the rhs then
            //if (leftOperand != null && leftOperand.IsT0 && leftOperand.AsT0 is LiteralExpressionSyntax && rightOperand != null)
            {
                if (rightOperandType is ITypeSymbol rts)
                {
                    bool isNullable = false;
                    if (rts.IsNullable(out var t))
                    {
                        rts = t!;
                        isNullable = true;
                    }
                    if (isNullable && rts.TypeKind == TypeKind.Enum)
                    {
                        rts = _global.SystemEnum;
                    }
                    bool isChecked = _global.Evaluate("checked", this) != null;
                    IEnumerable<IMethodSymbol>? operators = null;
                    if (isChecked)
                    {
                        operators = rts.GetMembers(_operator.ResolveOperatorMethodName(arguments.Count(), true), _global, false/*operator must be defined on the containing type, not inherited*/).Cast<IMethodSymbol>();
                    }
                    if (operators == null || !operators.Any())
                        operators = rts.GetMembers(_operator.ResolveOperatorMethodName(arguments.Count()), _global, false/*operator must be defined on the containing type, not inherited*/).Cast<IMethodSymbol>();
                    if (_operator == ExplicitOperatorName || _operator == ImplicitOperatorName)
                    {
                        operators = operators.Where(e => e.ReturnType.Equals(leftOperandType, SymbolEqualityComparer.Default) && e.Parameters.First().Type.Equals(rightOperandType, SymbolEqualityComparer.Default));
                    }
                    operators = operators.ToList();
                    //here the arguments needs to become the lhs itself
                    var operatorMethod = GetBestOverloadMethod(rts, operators, null, arguments, null, out _);
                    //fix recursive conversion call within itself
                    if (conversionMethod != null && SymbolEqualityComparer.Default.Equals(operatorMethod, conversionMethod))
                        return false;
                    if (operatorMethod is IMethodSymbol ms && ms.IsInvokable(_global))
                    {
                        prologue?.Invoke();
                        localPrologue?.Invoke();
                        List<IDisposable>? dispose = null;
                        if (_operator == ImplicitOperatorName)
                        {
                            dispose = new();
                            foreach (var a in arguments)
                                if (a.IsT0)
                                    dispose.Add(ImplicitConversionSyntaxEmitter.Disable(a.AsT0));
                        }
                        WriteMethodInvocation(node, ms, null, arguments, null, null, null, false);
                        dispose?.ForEach(e => e.Dispose());
                        localEpilogue?.Invoke();
                        return true;
                    }
                }
            }
            if (_operator == ExplicitOperatorName || _operator == ImplicitOperatorName) //the operator may be defined on the rhs
            {
                if (rightOperandType is ITypeSymbol rts)
                {
                    if (rts.IsNullable(out var t))
                        rts = t!;
                    if (rts.TypeKind == TypeKind.Enum)
                    {
                        rts = _global.SystemEnum;
                    }
                    bool isChecked = _global.Evaluate("checked", this) != null;
                    List<IMethodSymbol>? operators = null;
                    if (isChecked)
                    {
                        operators = rts.GetMembers(_operator.ResolveOperatorMethodName(arguments.Count(), true), _global, false/*operator must be defined on the containing type, not inherited*/).Cast<IMethodSymbol>().ToList();
                    }
                    if (operators == null || !operators.Any())
                        operators = rts.GetMembers(_operator.ResolveOperatorMethodName(arguments.Count()), _global, false/*operator must be defined on the containing type, not inherited*/).Cast<IMethodSymbol>().ToList();
                    operators = operators.Where(e => e.ReturnType.Equals(leftOperandType, SymbolEqualityComparer.Default) && e.Parameters.First().Type.Equals(rightOperandType, SymbolEqualityComparer.Default)).ToList();
                    var operatorMethod = GetBestOverloadMethod(rts, operators, null, arguments, null, out _);
                    //fix recursive conversion call within itself
                    if (conversionMethod != null && SymbolEqualityComparer.Default.Equals(operatorMethod, conversionMethod))
                        return false;
                    if (operatorMethod is IMethodSymbol ms && ms.IsInvokable(_global))
                    {
                        prologue?.Invoke();
                        localPrologue?.Invoke();
                        List<IDisposable>? dispose = null;
                        if (_operator == ImplicitOperatorName)
                        {
                            dispose = new();
                            foreach (var a in arguments)
                                if (a.IsT0)
                                    dispose.Add(ImplicitConversionSyntaxEmitter.Disable(a.AsT0));
                        }
                        WriteMethodInvocation(node, ms, null, arguments, null, null, null, false);
                        dispose?.ForEach(e => e.Dispose());
                        localEpilogue?.Invoke();
                        return true;
                    }
                }
            }
            if (_operator == ExplicitOperatorName)
            {
                //(double)long
                //if we get here, its because we cant find an explicit operator on both lhs(double) and rhs(long) that satisfy this conversion
                //But if there is an implicit converter operator defined, the the cast was not actually neccessary and we can do it implicitly
                //Call this method again with implicit operator
                return TryInvokeMethodOperator(node, ImplicitOperatorName, leftOperandType, leftOperand, rightOperandType, arguments, prologue);
            }
            return false;
        }
    }
}
