using Microsoft.Win32.SafeHandles;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices.Marshalling;
using System.Text;

internal static partial class Interop
{
    internal static unsafe partial class Sys
    {
#if NET11_0_OR_GREATER
        internal static partial int UnlinkAt(SafeFileHandle directoryHandle, string path, UnlinkAtFlags flags)
        {
            return 0;
        }
#endif
    }
}
