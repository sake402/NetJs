using System;
using System.Collections.Generic;
using System.Text;

internal static partial class Interop
{
    internal static partial class Globalization
    {
        internal static
#if !NET11_0_OR_GREATER
            unsafe
#endif
            partial int ToAscii(
            uint flags,
#if NET11_0_OR_GREATER
            ReadOnlySpan<char> src,
#else
            char* src,
#endif
            int srcLen,
#if NET11_0_OR_GREATER
            Span<char> dstBuffer,
#else
            char* dstBuffer,
#endif
            int dstBufferCapacity)
        {
            int i = 0;
            for (i = 0; i < srcLen && i < dstBufferCapacity; i++)
            {
                if (src[i] <= 127)
                    dstBuffer[i] = src[i];
                else
                    dstBuffer[i] = '\0'; //TODO: Transliterating Unicode to ASCII to limit loss of information
            }
            return i;
        }

        internal static
#if !NET11_0_OR_GREATER
            unsafe
#endif
            partial int ToUnicode(
            uint flags,
#if NET11_0_OR_GREATER
            ReadOnlySpan<char> src,
#else
            char* src,
#endif
            int srcLen,
#if NET11_0_OR_GREATER
            Span<char> dstBuffer,
#else
            char* dstBuffer,
#endif
            int dstBufferCapacity)
        {
            int i = 0;
            for (i = 0; i < srcLen && i < dstBufferCapacity; i++)
            {
                dstBuffer[i] = src[i];
            }
            return i;
        }

    }
}
