using System;
using System.Collections.Generic;
using System.Text;

internal static partial class Interop
{
    internal static unsafe partial class Sys
    {
        internal static unsafe partial
#if NET11_0_OR_GREATER
            byte**
#else
            IntPtr 
#endif
            GetEnviron()
        {
#if NET11_0_OR_GREATER
            return null;
#else
            return IntPtr.Zero;
#endif
        }

        internal static unsafe partial void FreeEnviron(
#if NET11_0_OR_GREATER
            byte** environ
#else
            IntPtr environ
#endif
            )
        {
        }

    }
}
