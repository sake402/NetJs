using Microsoft.Win32.SafeHandles;
using System;
using System.Collections.Generic;
using System.Text;

internal static partial class Interop
{
    internal static unsafe partial class Sys
    {
#if !NET11_0_OR_GREATER
        private static partial uint GetFileSystemType(SafeFileHandle fd)
        {
            return 0;
        }
#endif
    }
}
