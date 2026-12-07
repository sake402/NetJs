using System;
using System.Collections.Generic;
using System.Text;

namespace NetJs.Translator.CSharpToJavascript
{
    internal class BlockShortCircuitException : Exception
    {
        public string Expression { get; }

        public BlockShortCircuitException(string expression)
        {
            Expression = expression;
        }
    }
}
