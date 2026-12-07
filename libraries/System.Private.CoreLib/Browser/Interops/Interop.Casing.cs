using System;
using System.Collections.Generic;
using System.Text;

[NetJs.Reflectable(false)]
internal static partial class Interop
{
    internal static unsafe partial class Globalization
    {
#if NET11_0_OR_GREATER
        internal static unsafe partial void InitOrdinalLowerCasingPage(int pageNumber, char* pTarget)
        {

        }
#endif
    }
}
