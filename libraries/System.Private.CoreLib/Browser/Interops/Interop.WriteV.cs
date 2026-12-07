// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

internal static partial class Interop
{
    internal static partial class Sys
    {
#if NET11_0_OR_GREATER
        internal static unsafe partial long WriteV(SafeHandle fd, IOVector* vectors, int vectorCount)
        {
            return -1;
        }
#endif
    }
}
