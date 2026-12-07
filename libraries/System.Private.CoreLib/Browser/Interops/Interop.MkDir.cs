using System;
using System.Collections.Generic;
using System.Runtime.InteropServices.Marshalling;
using System.Text;

internal static partial class Interop
{
    internal static unsafe partial class Sys
    {
#if NET11_0_OR_GREATER
        internal
#else
        private 
#endif
        static partial int MkDir(
#if NET11_0_OR_GREATER
            ReadOnlySpan<char> path,
#else
            ref byte path, 
#endif
            int mode)
        {
            return 0;
        }
    }
}
