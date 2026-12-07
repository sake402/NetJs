using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUglify.JavaScript.Visitors;

namespace NetJs.Translator.CSharpToJavascript.SyntaxEmitter.Numbers
{
    /// <summary>
    /// All int32 or uint32 operations must produce int32 or uint32, clipped to the range of int32 or uint32.
    /// </summary>
    sealed class WrapIntegerOperationsSyntaxEmitter : SyntaxEmitter<CSharpSyntaxNode>
    {
        public static bool TryWrite(CSharpSyntaxNode node,
            ITypeSymbol lhsType,
            ITypeSymbol rhsType,
            CodeNode left,
            CodeNode right,
            string operatorToken,
            TranslatorSyntaxVisitor visitor,
            ITypeSymbol? resultType = null,
            bool noAssignment = false)
        {
            bool isChecked = visitor.Global.Evaluate("checked", visitor) != null;
            //bool leftSigned = lhsType.IsSignedNumericType();
            //bool rightSigned = rhsType.IsSignedNumericType();
            ////if one of the operand is actually unsigned literal, it isnt signed
            //if (leftSigned && node.Left.IsKind(SyntaxKind.NumericLiteralExpression) && node.Left is LiteralExpressionSyntax ltl)
            //{
            //    if (!ltl.Token.ValueText.StartsWith("-"))
            //    {
            //        leftSigned = false;
            //    }
            //}
            //if (rightSigned && node.Right.IsKind(SyntaxKind.NumericLiteralExpression) && node.Right is LiteralExpressionSyntax ltr)
            //{
            //    if (!ltr.Token.ValueText.StartsWith("-"))
            //    {
            //        rightSigned = false;
            //    }
            //}
            //var isSignedResult = leftSigned || rightSigned || (!leftSigned && !rightSigned && node.IsKind(SyntaxKind.SubtractExpression));
            SpecialType resultSpecialType = SpecialType.None;
            if (resultType != null)
            {
                resultSpecialType = resultType.SpecialType;
            }
            else if (node.IsKind(SyntaxKind.SubtractExpression) || node.IsKind(SyntaxKind.SubtractAssignmentExpression))
            {
                resultSpecialType = (lhsType.SpecialType, rhsType.SpecialType) switch
                {
                    // 1. Both Unsigned 32-bit
                    (SpecialType.System_UInt32, SpecialType.System_UInt32) => SpecialType.System_UInt32,

                    // 2. Unsigned 32-bit mixed with smaller unsigned/char types -> Resolves to uint
                    (SpecialType.System_UInt32, SpecialType.System_Char) => SpecialType.System_UInt32,
                    (SpecialType.System_Char, SpecialType.System_UInt32) => SpecialType.System_UInt32,
                    (SpecialType.System_UInt32, SpecialType.System_UInt16) => SpecialType.System_UInt32,
                    (SpecialType.System_UInt16, SpecialType.System_UInt32) => SpecialType.System_UInt32,
                    (SpecialType.System_UInt32, SpecialType.System_Byte) => SpecialType.System_UInt32,
                    (SpecialType.System_Byte, SpecialType.System_UInt32) => SpecialType.System_UInt32,

                    // 3. Mixed Sign 32-bit (int vs uint / uint vs int) -> Promotes to long
                    // Note: Also captures uint mixed with smaller signed types (short, sbyte)
                    (SpecialType.System_Int32, SpecialType.System_UInt32) => SpecialType.System_Int64,
                    (SpecialType.System_UInt32, SpecialType.System_Int32) => SpecialType.System_Int64,
                    (SpecialType.System_Int16, SpecialType.System_UInt32) => SpecialType.System_Int64,
                    (SpecialType.System_UInt32, SpecialType.System_Int16) => SpecialType.System_Int64,
                    (SpecialType.System_SByte, SpecialType.System_UInt32) => SpecialType.System_Int64,
                    (SpecialType.System_UInt32, SpecialType.System_SByte) => SpecialType.System_Int64,

                    // 4. Either side is a 64-bit Signed integer (long) -> Forces long
                    (SpecialType.System_Int64, _) => SpecialType.System_Int64,
                    (_, SpecialType.System_Int64) => SpecialType.System_Int64,

                    // 5. Either side is a 64-bit Unsigned integer (ulong) -> Forces ulong
                    (SpecialType.System_UInt64, _) => SpecialType.System_UInt64,
                    (_, SpecialType.System_UInt64) => SpecialType.System_UInt64,

                    // 6. Native Native-Sized Integers (nint / nuint)
                    (SpecialType.System_IntPtr, _) => SpecialType.System_IntPtr,
                    (_, SpecialType.System_IntPtr) => SpecialType.System_IntPtr,
                    (SpecialType.System_UIntPtr, _) => SpecialType.System_UIntPtr,
                    (_, SpecialType.System_UIntPtr) => SpecialType.System_UIntPtr,

                    // 7. Floating-point types override integers entirely
                    (SpecialType.System_Double, _) => SpecialType.System_Double,
                    (_, SpecialType.System_Double) => SpecialType.System_Double,
                    (SpecialType.System_Single, _) => SpecialType.System_Single,
                    (_, SpecialType.System_Single) => SpecialType.System_Single,
                    (SpecialType.System_Decimal, _) => SpecialType.System_Decimal,
                    (_, SpecialType.System_Decimal) => SpecialType.System_Decimal,

                    // 8. Fallback Default Rule
                    // Handles (int - int), and all small integral types (char, short, ushort, byte, sbyte) 
                    // which automatically undergo Unary Promotion to System_Int32.
                    _ => SpecialType.System_Int32
                };
            }
            else if (node.IsKind(SyntaxKind.AddExpression) || node.IsKind(SyntaxKind.AddAssignmentExpression))
            {
                resultSpecialType = (lhsType.SpecialType, rhsType.SpecialType) switch
                {
                    // 1. String Concatenation Rule (Unique to Addition)
                    (SpecialType.System_String, _) => SpecialType.System_String,
                    (_, SpecialType.System_String) => SpecialType.System_String,

                    // 2. Both Unsigned 32-bit
                    (SpecialType.System_UInt32, SpecialType.System_UInt32) => SpecialType.System_UInt32,

                    // 3. Unsigned 32-bit mixed with smaller unsigned/char types -> Resolves to uint
                    (SpecialType.System_UInt32, SpecialType.System_Char) => SpecialType.System_UInt32,
                    (SpecialType.System_Char, SpecialType.System_UInt32) => SpecialType.System_UInt32,
                    (SpecialType.System_UInt32, SpecialType.System_UInt16) => SpecialType.System_UInt32,
                    (SpecialType.System_UInt16, SpecialType.System_UInt32) => SpecialType.System_UInt32,
                    (SpecialType.System_UInt32, SpecialType.System_Byte) => SpecialType.System_UInt32,
                    (SpecialType.System_Byte, SpecialType.System_UInt32) => SpecialType.System_UInt32,

                    // 4. Mixed Sign 32-bit (int vs uint / uint vs int) -> Promotes to long
                    (SpecialType.System_Int32, SpecialType.System_UInt32) => SpecialType.System_Int64,
                    (SpecialType.System_UInt32, SpecialType.System_Int32) => SpecialType.System_Int64,
                    (SpecialType.System_Int16, SpecialType.System_UInt32) => SpecialType.System_Int64,
                    (SpecialType.System_UInt32, SpecialType.System_Int16) => SpecialType.System_Int64,
                    (SpecialType.System_SByte, SpecialType.System_UInt32) => SpecialType.System_Int64,
                    (SpecialType.System_UInt32, SpecialType.System_SByte) => SpecialType.System_Int64,

                    // 5. Either side is a 64-bit Signed integer (long) -> Forces long
                    (SpecialType.System_Int64, _) => SpecialType.System_Int64,
                    (_, SpecialType.System_Int64) => SpecialType.System_Int64,

                    // 6. Either side is a 64-bit Unsigned integer (ulong) -> Forces ulong
                    (SpecialType.System_UInt64, _) => SpecialType.System_UInt64,
                    (_, SpecialType.System_UInt64) => SpecialType.System_UInt64,

                    // 7. Native Native-Sized Integers (nint / nuint)
                    (SpecialType.System_IntPtr, _) => SpecialType.System_IntPtr,
                    (_, SpecialType.System_IntPtr) => SpecialType.System_IntPtr,
                    (SpecialType.System_UIntPtr, _) => SpecialType.System_UIntPtr,
                    (_, SpecialType.System_UIntPtr) => SpecialType.System_UIntPtr,

                    // 8. Floating-point types override integers entirely
                    (SpecialType.System_Double, _) => SpecialType.System_Double,
                    (_, SpecialType.System_Double) => SpecialType.System_Double,
                    (SpecialType.System_Single, _) => SpecialType.System_Single,
                    (_, SpecialType.System_Single) => SpecialType.System_Single,
                    (SpecialType.System_Decimal, _) => SpecialType.System_Decimal,
                    (_, SpecialType.System_Decimal) => SpecialType.System_Decimal,

                    // 9. Fallback Default Rule
                    _ => SpecialType.System_Int32
                };
            }
            else if (node.IsKind(SyntaxKind.MultiplyExpression) || node.IsKind(SyntaxKind.MultiplyAssignmentExpression))
            {
                resultSpecialType = (lhsType.SpecialType, rhsType.SpecialType) switch
                {
                    // 1. Both Unsigned 32-bit
                    (SpecialType.System_UInt32, SpecialType.System_UInt32) => SpecialType.System_UInt32,

                    // 2. Unsigned 32-bit mixed with smaller unsigned/char types -> Resolves to uint
                    (SpecialType.System_UInt32, SpecialType.System_Char) => SpecialType.System_UInt32,
                    (SpecialType.System_Char, SpecialType.System_UInt32) => SpecialType.System_UInt32,
                    (SpecialType.System_UInt32, SpecialType.System_UInt16) => SpecialType.System_UInt32,
                    (SpecialType.System_UInt16, SpecialType.System_UInt32) => SpecialType.System_UInt32,
                    (SpecialType.System_UInt32, SpecialType.System_Byte) => SpecialType.System_UInt32,
                    (SpecialType.System_Byte, SpecialType.System_UInt32) => SpecialType.System_UInt32,

                    // 3. Mixed Sign 32-bit (int vs uint / uint vs int) -> Promotes to long
                    (SpecialType.System_Int32, SpecialType.System_UInt32) => SpecialType.System_Int64,
                    (SpecialType.System_UInt32, SpecialType.System_Int32) => SpecialType.System_Int64,
                    (SpecialType.System_Int16, SpecialType.System_UInt32) => SpecialType.System_Int64,
                    (SpecialType.System_UInt32, SpecialType.System_Int16) => SpecialType.System_Int64,
                    (SpecialType.System_SByte, SpecialType.System_UInt32) => SpecialType.System_Int64,
                    (SpecialType.System_UInt32, SpecialType.System_SByte) => SpecialType.System_Int64,

                    // 4. Either side is a 64-bit Signed integer (long) -> Forces long
                    (SpecialType.System_Int64, _) => SpecialType.System_Int64,
                    (_, SpecialType.System_Int64) => SpecialType.System_Int64,

                    // 5. Either side is a 64-bit Unsigned integer (ulong) -> Forces ulong
                    (SpecialType.System_UInt64, _) => SpecialType.System_UInt64,
                    (_, SpecialType.System_UInt64) => SpecialType.System_UInt64,

                    // 6. Native Native-Sized Integers (nint / nuint)
                    (SpecialType.System_IntPtr, _) => SpecialType.System_IntPtr,
                    (_, SpecialType.System_IntPtr) => SpecialType.System_IntPtr,
                    (SpecialType.System_UIntPtr, _) => SpecialType.System_UIntPtr,
                    (_, SpecialType.System_UIntPtr) => SpecialType.System_UIntPtr,

                    // 7. Floating-point types override integers entirely
                    (SpecialType.System_Double, _) => SpecialType.System_Double,
                    (_, SpecialType.System_Double) => SpecialType.System_Double,
                    (SpecialType.System_Single, _) => SpecialType.System_Single,
                    (_, SpecialType.System_Single) => SpecialType.System_Single,
                    (SpecialType.System_Decimal, _) => SpecialType.System_Decimal,
                    (_, SpecialType.System_Decimal) => SpecialType.System_Decimal,

                    // 8. Fallback Default Rule
                    _ => SpecialType.System_Int32
                };
            }
            else if (node.IsKind(SyntaxKind.DivideExpression) || node.IsKind(SyntaxKind.DivideAssignmentExpression))
            {
                resultSpecialType = (lhsType.SpecialType, rhsType.SpecialType) switch
                {
                    // 1. Both Unsigned 32-bit
                    (SpecialType.System_UInt32, SpecialType.System_UInt32) => SpecialType.System_UInt32,

                    // 2. Unsigned 32-bit mixed with smaller unsigned/char types -> Resolves to uint
                    (SpecialType.System_UInt32, SpecialType.System_Char) => SpecialType.System_UInt32,
                    (SpecialType.System_Char, SpecialType.System_UInt32) => SpecialType.System_UInt32,
                    (SpecialType.System_UInt32, SpecialType.System_UInt16) => SpecialType.System_UInt32,
                    (SpecialType.System_UInt16, SpecialType.System_UInt32) => SpecialType.System_UInt32,
                    (SpecialType.System_UInt32, SpecialType.System_Byte) => SpecialType.System_UInt32,
                    (SpecialType.System_Byte, SpecialType.System_UInt32) => SpecialType.System_UInt32,

                    // 3. Mixed Sign 32-bit (int vs uint / uint vs int) -> Promotes to long
                    (SpecialType.System_Int32, SpecialType.System_UInt32) => SpecialType.System_Int64,
                    (SpecialType.System_UInt32, SpecialType.System_Int32) => SpecialType.System_Int64,
                    (SpecialType.System_Int16, SpecialType.System_UInt32) => SpecialType.System_Int64,
                    (SpecialType.System_UInt32, SpecialType.System_Int16) => SpecialType.System_Int64,
                    (SpecialType.System_SByte, SpecialType.System_UInt32) => SpecialType.System_Int64,
                    (SpecialType.System_UInt32, SpecialType.System_SByte) => SpecialType.System_Int64,

                    // 4. Either side is a 64-bit Signed integer (long) -> Forces long
                    (SpecialType.System_Int64, _) => SpecialType.System_Int64,
                    (_, SpecialType.System_Int64) => SpecialType.System_Int64,

                    // 5. Either side is a 64-bit Unsigned integer (ulong) -> Forces ulong
                    (SpecialType.System_UInt64, _) => SpecialType.System_UInt64,
                    (_, SpecialType.System_UInt64) => SpecialType.System_UInt64,

                    // 6. Native Native-Sized Integers (nint / nuint)
                    (SpecialType.System_IntPtr, _) => SpecialType.System_IntPtr,
                    (_, SpecialType.System_IntPtr) => SpecialType.System_IntPtr,
                    (SpecialType.System_UIntPtr, _) => SpecialType.System_UIntPtr,
                    (_, SpecialType.System_UIntPtr) => SpecialType.System_UIntPtr,

                    // 7. Floating-point types override integers entirely
                    (SpecialType.System_Double, _) => SpecialType.System_Double,
                    (_, SpecialType.System_Double) => SpecialType.System_Double,
                    (SpecialType.System_Single, _) => SpecialType.System_Single,
                    (_, SpecialType.System_Single) => SpecialType.System_Single,
                    (SpecialType.System_Decimal, _) => SpecialType.System_Decimal,
                    (_, SpecialType.System_Decimal) => SpecialType.System_Decimal,

                    // 8. Fallback Default Rule
                    _ => SpecialType.System_Int32
                };
            }
            else if (node.IsKind(SyntaxKind.BitwiseOrExpression) || node.IsKind(SyntaxKind.BitwiseAndExpression) || node.IsKind(SyntaxKind.OrAssignmentExpression) || node.IsKind(SyntaxKind.AndAssignmentExpression))
            {
                resultSpecialType = (lhsType.SpecialType, rhsType.SpecialType) switch
                {
                    // 1. Boolean Logical Bitwise Rule (Unique to &, |, ^)
                    (SpecialType.System_Boolean, SpecialType.System_Boolean) => SpecialType.System_Boolean,

                    // 2. Either side is a 64-bit Unsigned integer (ulong) -> Forces ulong
                    (SpecialType.System_UInt64, _) => SpecialType.System_UInt64,
                    (_, SpecialType.System_UInt64) => SpecialType.System_UInt64,

                    // 3. Either side is a 64-bit Signed integer (long) -> Forces long
                    (SpecialType.System_Int64, _) => SpecialType.System_Int64,
                    (_, SpecialType.System_Int64) => SpecialType.System_Int64,

                    // 4. Native-Sized Integers (nint / nuint)
                    // Note: Mixed nint + nuint promotes to nint; nuint + smaller unsigned stays nuint
                    (SpecialType.System_IntPtr, _) => SpecialType.System_IntPtr,
                    (_, SpecialType.System_IntPtr) => SpecialType.System_IntPtr,
                    (SpecialType.System_UIntPtr, SpecialType.System_Int32) => SpecialType.System_IntPtr,
                    (SpecialType.System_Int32, SpecialType.System_UIntPtr) => SpecialType.System_IntPtr,
                    (SpecialType.System_UIntPtr, SpecialType.System_Int16) => SpecialType.System_IntPtr,
                    (SpecialType.System_Int16, SpecialType.System_UIntPtr) => SpecialType.System_IntPtr,
                    (SpecialType.System_UIntPtr, SpecialType.System_SByte) => SpecialType.System_IntPtr,
                    (SpecialType.System_SByte, SpecialType.System_UIntPtr) => SpecialType.System_IntPtr,
                    (SpecialType.System_UIntPtr, _) => SpecialType.System_UIntPtr,
                    (_, SpecialType.System_UIntPtr) => SpecialType.System_UIntPtr,

                    // 5. Both Unsigned 32-bit
                    (SpecialType.System_UInt32, SpecialType.System_UInt32) => SpecialType.System_UInt32,

                    // 6. Unsigned 32-bit mixed with smaller unsigned/char types -> Resolves to uint
                    (SpecialType.System_UInt32, SpecialType.System_Char) => SpecialType.System_UInt32,
                    (SpecialType.System_Char, SpecialType.System_UInt32) => SpecialType.System_UInt32,
                    (SpecialType.System_UInt32, SpecialType.System_UInt16) => SpecialType.System_UInt32,
                    (SpecialType.System_UInt16, SpecialType.System_UInt32) => SpecialType.System_UInt32,
                    (SpecialType.System_UInt32, SpecialType.System_Byte) => SpecialType.System_UInt32,
                    (SpecialType.System_Byte, SpecialType.System_UInt32) => SpecialType.System_UInt32,

                    // 7. Mixed Sign 32-bit (int vs uint / uint vs int) -> Promotes to long
                    (SpecialType.System_Int32, SpecialType.System_UInt32) => SpecialType.System_Int64,
                    (SpecialType.System_UInt32, SpecialType.System_Int32) => SpecialType.System_Int64,
                    (SpecialType.System_Int16, SpecialType.System_UInt32) => SpecialType.System_Int64,
                    (SpecialType.System_UInt32, SpecialType.System_Int16) => SpecialType.System_Int64,
                    (SpecialType.System_SByte, SpecialType.System_UInt32) => SpecialType.System_Int64,
                    (SpecialType.System_UInt32, SpecialType.System_SByte) => SpecialType.System_Int64,

                    // 8. Fallback Default Rule (byte, sbyte, short, ushort, char, int -> int)
                    _ => SpecialType.System_Int32
                };

            }
            bool isSignedResult = resultSpecialType switch
            {
                // Unsigned integer types
                SpecialType.System_Byte => false,
                SpecialType.System_UInt16 => false,
                SpecialType.System_UInt32 => false,
                SpecialType.System_UInt64 => false,
                SpecialType.System_UIntPtr => false, // nuint
                SpecialType.System_Char => false, // Treats data as 16-bit unsigned

                // Signed integer and floating-point types
                SpecialType.System_SByte => true,
                SpecialType.System_Int16 => true,
                SpecialType.System_Int32 => true,
                SpecialType.System_Int64 => true,
                SpecialType.System_IntPtr => true,  // nint
                SpecialType.System_Single => true,  // float
                SpecialType.System_Double => true,  // double
                SpecialType.System_Decimal => true,  // decimal

                // Non-numeric types (objects, strings, booleans, void, etc.)
                _ => false
            };

            //if (resultType != SpecialType.System_Int32 && resultType != SpecialType.System_UInt32 && resultType != SpecialType.System_IntPtr && resultType != SpecialType.System_UIntPtr) //>>>0 and | 0 are reserve for int operations
            //return false;

            var leftRank = lhsType.GetNumericRangeRank();
            var rightRank = rhsType.GetNumericRangeRank();
            var int32Rank = visitor.Global.SystemInt32.GetNumericRangeRank();
            //if both precision are less than int, no math operation on them can exceed int, no need to | 0
            if (isSignedResult && leftRank < int32Rank && rightRank < int32Rank)
                return false;
            bool isAssign = false;
            if (!noAssignment && (node.IsKind(SyntaxKind.AddAssignmentExpression) ||
                node.IsKind(SyntaxKind.SubtractAssignmentExpression) ||
                node.IsKind(SyntaxKind.MultiplyAssignmentExpression) ||
                node.IsKind(SyntaxKind.OrAssignmentExpression) ||
                node.IsKind(SyntaxKind.AndAssignmentExpression)))
            {
                visitor.VisitNode(left);
                visitor.CurrentTypeWriter.Write(node, " = ");
                isAssign = true;
            }
            if (!lhsType.IsLongNumericType() && !rhsType.IsLongNumericType())
            {
                if (!isChecked)
                {
                    visitor.CurrentTypeWriter.Write(node, "((");
                    visitor.VisitNode(left);
                    visitor.CurrentTypeWriter.Write(node, " ");
                    visitor.CurrentTypeWriter.Write(node, operatorToken);
                    visitor.CurrentTypeWriter.Write(node, " ");

                    if (right.IsT0 && (right.AsT0.IsKind(SyntaxKind.ConditionalExpression) || right.AsT0 is BinaryExpressionSyntax))
                    {
                        visitor.CurrentTypeWriter.Write(node, "(");
                    }
                    visitor.VisitNode(right);
                    if (right.IsT0 && (right.AsT0.IsKind(SyntaxKind.ConditionalExpression) || right.AsT0 is BinaryExpressionSyntax))
                    {
                        visitor.CurrentTypeWriter.Write(node, ")");
                    }

                    visitor.CurrentTypeWriter.Write(node, ")");
                    if (isSignedResult)
                    {
                        visitor.CurrentTypeWriter.Write(node, " | 0)");
                    }
                    else
                    {
                        visitor.CurrentTypeWriter.Write(node, " >>> 0)");
                    }
                }
                else
                {
                    visitor.CurrentTypeWriter.Write(node, visitor.Global.GlobalName);
                    visitor.CurrentTypeWriter.Write(node, ".");
                    visitor.CurrentTypeWriter.Write(node, Constants.IntegerCheckedName);
                    visitor.CurrentTypeWriter.Write(node, "(");
                    visitor.VisitNode(left);
                    visitor.CurrentTypeWriter.Write(node, " ");
                    visitor.CurrentTypeWriter.Write(node, operatorToken);
                    visitor.CurrentTypeWriter.Write(node, " ");
                    visitor.VisitNode(right);
                    visitor.CurrentTypeWriter.Write(node, ", ");
                    visitor.CurrentTypeWriter.Write(node, isSignedResult ? "1" : "0");
                    visitor.CurrentTypeWriter.Write(node, ")");
                }
            }
            else
            {
                //bool isSignedResult = lhsType.IsSignedNumericType() ||
                //               rhsType.IsSignedNumericType() ||
                //               lhsType.SpecialType == SpecialType.System_Int64 ||
                //               rhsType.SpecialType == SpecialType.System_Int64;
                visitor.CurrentTypeWriter.Write(node, $"{(visitor.IsClassNameInScope("BigInt") ? "window." : "")}BigInt.{(isSignedResult ? "asIntN" : "asUintN")}(64, ");
                visitor.VisitNode(left);
                visitor.CurrentTypeWriter.Write(node, " ");
                visitor.CurrentTypeWriter.Write(node, operatorToken);
                visitor.CurrentTypeWriter.Write(node, " ");
                visitor.VisitNode(right);
                visitor.CurrentTypeWriter.Write(node, ")");
            }
            return true;
        }

        public override bool TryEmit(CSharpSyntaxNode node, TranslatorSyntaxVisitor visitor)
        {
            if (/*node.IsKind(SyntaxKind.LeftShiftAssignmentExpression) ||*/ node.IsKind(SyntaxKind.RightShiftAssignmentExpression))
            {
                var left = ((AssignmentExpressionSyntax)node).Left;
                var right = ((AssignmentExpressionSyntax)node).Right;
                var leftType = visitor.Global.GetTypeSymbol(left, visitor);
                if (leftType.IsNumberNumericType() && leftType.IsUnsignedNumericType())
                {
                    visitor.Visit(left);
                    visitor.CurrentTypeWriter.Write(node, " ");
                    visitor.CurrentTypeWriter.Write(node, node.IsKind(SyntaxKind.LeftShiftAssignmentExpression) ? "<<<=" : ">>>=");
                    visitor.CurrentTypeWriter.Write(node, " ");
                    visitor.Visit(right);
                    return true;
                }
            }
            else if (node.IsKind(SyntaxKind.AddExpression) ||
                    node.IsKind(SyntaxKind.SubtractExpression) ||
                    node.IsKind(SyntaxKind.MultiplyExpression) ||
                    node.IsKind(SyntaxKind.BitwiseOrExpression) ||
                    node.IsKind(SyntaxKind.BitwiseAndExpression) ||
                    node.IsKind(SyntaxKind.AddAssignmentExpression) ||
                    node.IsKind(SyntaxKind.SubtractAssignmentExpression) ||
                    node.IsKind(SyntaxKind.MultiplyAssignmentExpression) ||
                    node.IsKind(SyntaxKind.OrAssignmentExpression) ||
                    node.IsKind(SyntaxKind.AndAssignmentExpression))
            {
                ExpressionSyntax left;
                ExpressionSyntax right;
                SyntaxToken operatorToken = default!;
                ITypeSymbol? resultType = null;
                if (node.IsKind(SyntaxKind.AddExpression) ||
                    node.IsKind(SyntaxKind.SubtractExpression) ||
                    node.IsKind(SyntaxKind.MultiplyExpression) ||
                    node.IsKind(SyntaxKind.BitwiseOrExpression) ||
                    node.IsKind(SyntaxKind.BitwiseAndExpression))
                {
                    left = ((BinaryExpressionSyntax)node).Left;
                    right = ((BinaryExpressionSyntax)node).Right;
                    operatorToken = ((BinaryExpressionSyntax)node).OperatorToken;
                    resultType = visitor.Global.GetTypeSymbol(node, visitor);
                }
                else
                {
                    left = ((AssignmentExpressionSyntax)node).Left;
                    right = ((AssignmentExpressionSyntax)node).Right;
                    if (node.IsKind(SyntaxKind.AddAssignmentExpression))
                        operatorToken = SyntaxFactory.Token(SyntaxKind.PlusToken);
                    else if (node.IsKind(SyntaxKind.SubtractAssignmentExpression))
                        operatorToken = SyntaxFactory.Token(SyntaxKind.MinusToken);
                    else if (node.IsKind(SyntaxKind.MultiplyAssignmentExpression))
                        operatorToken = SyntaxFactory.Token(SyntaxKind.AsteriskToken);
                    else if (node.IsKind(SyntaxKind.OrAssignmentExpression))
                        operatorToken = SyntaxFactory.Token(SyntaxKind.BarToken);
                    else if (node.IsKind(SyntaxKind.AndAssignmentExpression))
                        operatorToken = SyntaxFactory.Token(SyntaxKind.AmpersandToken);
                }
                var lhsType = visitor.Global.TryGetTypeSymbol(left, visitor);
                var rhsType = visitor.Global.TryGetTypeSymbol(right, visitor);
                if (lhsType != null &&
                    rhsType != null &&
                    lhsType.IsIntegerNumericType() &&
                    rhsType.IsIntegerNumericType())
                {
                    foreach (var sm in visitor.SemanticModels)
                    {
                        if (node.SyntaxTree == sm.SyntaxTree)
                        {
                            if (!ImplicitConversionSyntaxEmitter.NumberImplicitlyConvertsToLong(node, sm, visitor, null) &&
                                !ImplicitConversionSyntaxEmitter.NumberImplicitlyConvertsToLong(left, sm, visitor, null) &&
                                !ImplicitConversionSyntaxEmitter.NumberImplicitlyConvertsToLong(right, sm, visitor, null))
                            {
                                return TryWrite(node, lhsType, rhsType, left, right, operatorToken.Text, visitor, resultType: resultType);
                            }
                        }
                    }
                }
                else if (lhsType != null &&
                    rhsType != null &&
                    lhsType.IsNumericType() &&
                    rhsType.IsNumericType() &&
                    (lhsType.IsLongNumericType() || rhsType.IsLongNumericType()) &&
                    !lhsType.IsFloatingNumericType() &&
                    !rhsType.IsFloatingNumericType())
                {
                    foreach (var sm in visitor.SemanticModels)
                    {
                        if (node.SyntaxTree == sm.SyntaxTree)
                        {
                            return TryWrite(node, lhsType, rhsType, left, right, operatorToken.Text, visitor);
                        }
                    }
                }
            }
            return false;
        }
    }
}
