using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace System.Runtime.CompilerServices
{
    public static partial class AsyncHelpers
    {
#if NET11_0_OR_GREATER
        private static partial void SystemJS_MarkAsyncMain()
        {

        }

        private static unsafe partial void SystemJS_RejectMainPromise(
             string pMessage, int messageLength,
            string pStackTrace, int stackTraceLength)
        {

        }

        private static partial void SystemJS_ResolveMainPromise(int exitCode)
        {

        }
#endif
    }
}