using NetJs;
using Microsoft.Win32.SafeHandles;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Runtime.Intrinsics;
using System.Text;

internal static partial class Interop
{
    internal static partial class Normaliz
    {

        internal static
#if !NET11_0_OR_GREATER
            unsafe
#endif
            partial int IdnToAscii(
                                        uint dwFlags,
#if NET11_0_OR_GREATER
                                        ReadOnlySpan<char> lpUnicodeCharStr,
#else
                                        char* lpUnicodeCharStr,
#endif
                                        int cchUnicodeChar,
#if NET11_0_OR_GREATER
                                        Span<char> lpASCIICharStr,
#else
                                        char* lpASCIICharStr,
#endif
                                        int cchASCIIChar)
        {
            return -1;
        }

        internal static
#if !NET11_0_OR_GREATER
            unsafe
#endif
            partial int IdnToUnicode(
                                        uint dwFlags,
#if NET11_0_OR_GREATER
                                        ReadOnlySpan<char> lpASCIICharStr,
#else
                                        char* lpASCIICharStr,
#endif
                                        int cchASCIIChar,
#if NET11_0_OR_GREATER
                                        Span<char> lpUnicodeCharStr,
#else
                                        char* lpUnicodeCharStr,
#endif
                                        int cchUnicodeChar)
        {
            return -1;
        }

        internal static unsafe partial BOOL IsNormalizedString(NormalizationForm normForm, char* source, int length)
        {
            return BOOL.FALSE;
        }

        internal static unsafe partial int NormalizeString(
                                        NormalizationForm normForm,
                                        char* source,
                                        int sourceLength,
                                        char* destination,
                                        int destinationLength)
        {
            return -1;
        }

    }
}
