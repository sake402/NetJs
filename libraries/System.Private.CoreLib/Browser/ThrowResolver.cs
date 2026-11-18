using System;
using System.Diagnostics;

namespace NetJs
{
    [NetJs.Boot]
    [NetJs.Reflectable(false)]
    public static class ThrowResolver
    {
        static bool hasException;
        static Exception? currentException;
        public static Exception? Throw(Exception? e)
        {
            hasException = true;
            currentException = e;
            return e;
        }

        public static bool HasException(out Exception? e, bool clear = true)
        {
            bool has = hasException;
            e = currentException;
            if (clear)
            {
                hasException = false;
                currentException = null;
            }
            return has;
        }

        public static void Caught(Exception e)
        {
            //Debug.Assert(currentException == null || e == currentException);
            hasException = false;
            currentException = null;
        }
    }
}