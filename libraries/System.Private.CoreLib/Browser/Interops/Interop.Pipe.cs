using System;
using System.Collections.Generic;
using System.Text;

internal partial class Interop
{
    internal static unsafe partial class Sys
    {
#if NET11_0_OR_GREATER
        internal static unsafe partial int Pipe(int* pipefd, PipeFlags flags)
        {
            throw new NotImplementedException();
        }
#endif
    }
}
