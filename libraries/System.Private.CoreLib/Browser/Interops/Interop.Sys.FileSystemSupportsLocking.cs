// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

internal static partial class Interop
{
    internal static partial class Sys
    {
#if NET11_0_OR_GREATER
        internal static partial bool FileSystemSupportsLocking(SafeFileHandle fd, LockOperations lockOperation, bool accessWrite)
        {
            return false;
        }
#endif
    }
}
