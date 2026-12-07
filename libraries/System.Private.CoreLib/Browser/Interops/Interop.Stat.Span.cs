using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Text;

internal static partial class Interop
{
    internal static unsafe partial class Sys
    {
       
        internal static partial int Stat(
#if NET11_0_OR_GREATER
            ReadOnlySpan<char> path,
#else
            ref byte path, 
#endif
            out FileStatus output)
        {
            output = default(FileStatus);
            return -1;
        }

        internal static partial int LStat(
#if NET11_0_OR_GREATER
            ReadOnlySpan<char> path,
#else
            ref byte path, 
#endif
            out FileStatus output)
        {
            output = default(FileStatus);
            return -1;
        }

    }
}
