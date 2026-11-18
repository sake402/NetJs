using LivingThing.Core.Frameworks.Common.OneOf;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.Text;

namespace NetJs.Translator.CSharpToJavascript.SyntaxEmitter
{
    sealed class AsyncReturnSyntaxEmitter : SyntaxEmitter<ReturnStatementSyntax>
    {
        public override bool TryEmit(ReturnStatementSyntax node, TranslatorSyntaxVisitor visitor)
        {
            var method = visitor.GetMethodClosure(node); 
            if (method != null)
            {
                visitor.CurrentTypeWriter.Write(node, "return ", true);
                visitor.WriteMethodInvocation(node, "NetJs.AsyncResolver.Result", arguments: [new CodeNode(() => {
                    visitor.CurrentTypeWriter.Write(node, "$asnycContext");
                }), node.Expression??new CodeNode(() => {
                
                })]);
                visitor.CurrentTypeWriter.WriteLine(node, ";");
                return true;
            }
            return false;
        }
    }
}
