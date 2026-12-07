using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Linq;

namespace NetJs.Translator.CSharpToJavascript.SyntaxEmitter.Json
{
    /// <summary>
    /// Redirects static calls on System.Text.Json.JsonSerializer (Serialize, Deserialize, etc.)
    /// to the matching overload on System.Text.Json.JsonSerializerNative.
    /// </summary>
    sealed class JsonSerializerNativeRedirectSyntaxEmitter : SyntaxEmitter<InvocationExpressionSyntax>
    {
        public override bool TryEmit(InvocationExpressionSyntax node, TranslatorSyntaxVisitor visitor)
        {
            if (visitor.Global.Project.GetSwitch("System.Text.Json.JsonSerializer.UseNative") != true)
                return false;

            var method = visitor.Global.TryGetSymbol(node, visitor) as IMethodSymbol;
            if (method == null || !method.IsStatic)
                return false;

            // Match System.Text.Json.JsonSerializer
            var containingType = method.ContainingType;
            if (containingType == null ||
                containingType.Name != "JsonSerializer" ||
                containingType.ContainingNamespace?.ToDisplayString() != "System.Text.Json")
            {
                return false;
            }

            // Do not rewrite calls originating from inside System.Text.Json
            if (visitor.Global.Compilation.Assembly?.Name == "System.Text.Json" || visitor.Global.Compilation.Assembly?.Name == "NetJs.System.Text.Json")
            {
                return false;
            }

            // Look up System.Text.Json.JsonSerializerNative in the compilation
            var nativeSerializerType = visitor.Global.TryGetSymbol("System.Text.Json.JsonSerializerNative", visitor) as INamedTypeSymbol;
            if (nativeSerializerType == null)
                return false;

            // Find the matching overload on JsonSerializerNative by name, generic arity, and parameter types
            var originalMethod = method.OriginalDefinition;
            var targetMethod = nativeSerializerType
                .GetMembers(originalMethod.Name)
                .OfType<IMethodSymbol>()
                .FirstOrDefault(candidate => 
                    candidate.IsStatic &&
                    candidate.TypeParameters.Length == originalMethod.TypeParameters.Length &&
                    ParametersMatch(originalMethod, candidate));

            if (targetMethod == null)
                return false;

            // Construct generic type arguments if the call is generic (e.g. Deserialize<TValue> / Serialize<TValue>)
            if (method.IsGenericMethod && targetMethod.IsGenericMethod)
            {
                targetMethod = targetMethod.Construct(method.TypeArguments.ToArray());
            }

            var arguments = node.ArgumentList.Arguments.Select(a => a.Expression).ToArray();

            visitor.WriteMethodInvocation(
                node,
                targetMethod,
                null,
                lhsExpression: null,
                lhsSymbol: null,
                parameterArgs: arguments.Select(a => new CodeNode(a)));

            return true;
        }

        private static bool ParametersMatch(IMethodSymbol source, IMethodSymbol target)
        {
            if (source.Parameters.Length != target.Parameters.Length)
                return false;

            for (int i = 0; i < source.Parameters.Length; i++)
            {
                var srcParamType = source.Parameters[i].Type;
                var dstParamType = target.Parameters[i].Type;

                // Compare generic type parameters by ordinal position (e.g. TValue at index 0)
                if (srcParamType is ITypeParameterSymbol srcTp && dstParamType is ITypeParameterSymbol dstTp)
                {
                    if (srcTp.Ordinal != dstTp.Ordinal)
                        return false;
                    continue;
                }

                // Compare concrete / constructed generic types (e.g. JsonTypeInfo<TValue>, ReadOnlySpan<byte>, Stream, etc.)
                if (!SymbolEqualityComparer.Default.Equals(srcParamType.OriginalDefinition, dstParamType.OriginalDefinition))
                    return false;
            }

            return true;
        }
    }
}
