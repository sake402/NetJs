using Microsoft.Win32.SafeHandles;
using System;
using System.Collections.Generic;
using System.Text;

internal static partial class Interop
{
    internal static unsafe partial class Sys
    {
#if MEMORY_MAPPED_FILES || NET11_0_OR_GREATER
        internal static partial IntPtr MMap(
#if NET11_0_OR_GREATER
            nint addr,
#else
            IntPtr addr,
#endif
            ulong len,
            MemoryMappedProtections prot, MemoryMappedFlags flags,
            SafeFileHandle fd, long offset)
        {
            return IntPtr.Zero;
        }

        internal static partial IntPtr MMap(
#if NET11_0_OR_GREATER
            nint addr,
#else
            IntPtr addr,
#endif
            ulong len,
            MemoryMappedProtections prot, MemoryMappedFlags flags,
            IntPtr fd, long offset)
        {
            return IntPtr.Zero;
        }
#endif
    }
}
