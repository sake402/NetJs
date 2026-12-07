using System;
using System.Collections.Generic;
using System.Text;

internal static partial class Interop
{
    internal static unsafe partial class Sys
    {
#if MEMORY_MAPPED_FILES || NET11_0_OR_GREATER
        internal static partial int MUnmap(
#if NET11_0_OR_GREATER
            nint addr,
#else
            IntPtr addr,
#endif
        ulong len)
        {
            return 0;
        }
#endif
    }
}
