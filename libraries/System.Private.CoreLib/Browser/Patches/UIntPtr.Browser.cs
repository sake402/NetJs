
namespace System
{
    [NetJs.ForcePartial(typeof(UIntPtr))]
    [NetJs.StaticCallConvention]
    public readonly partial struct UIntPtr_Partial
    {
        //[NetJs.MemberReplace(nameof(GetHashCode))]
        //public int GetHashCodeImplUIntPtr()
        //{
        //    return (int)NetJs.Script.Write<nuint>("m_value");
        //}

        readonly nuint _m_value;
        [NetJs.MemberReplace("_value")]
        internal nuint MValue
        {
            get
            {
                if (NetJs.Script.TypeOf(this).NativeEquals("number"))
                    return this.As<nuint>();
                return _m_value;
            }
            set
            {
                NetJs.Script.Write("this._m_value = value");
            }
        }

        public static UIntPtr_Partial? operator +(UIntPtr_Partial a, UIntPtr_Partial? b)
        {
            if (b.As<nuint?>() == null)
                return null;
            return (a.As<nuint>() + b.As<nuint>()).As<UIntPtr_Partial>();
        }

        public static UIntPtr_Partial? operator +(UIntPtr_Partial? a, UIntPtr_Partial? b)
        {
            if (a.As<nuint?>() == null || b.As<nuint?>() == null)
                return null;
            return (a.As<nuint>() + b.As<nuint>()).As<UIntPtr_Partial>();
        }

        public static UIntPtr_Partial? operator -(UIntPtr_Partial a, UIntPtr_Partial? b)
        {
            if (b.As<nuint?>() == null)
                return null;
            return (a.As<nuint>() - b.As<nuint>()).As<UIntPtr_Partial>();
        }

        public static UIntPtr_Partial? operator -(UIntPtr_Partial? a, UIntPtr_Partial? b)
        {
            if (a.As<nuint?>() == null || b.As<nuint?>() == null)
                return null;
            return (a.As<nuint>() - b.As<nuint>()).As<UIntPtr_Partial>();
        }

        public static UIntPtr_Partial? operator *(UIntPtr_Partial a, UIntPtr_Partial? b)
        {
            if (b.As<nuint?>() == null)
                return null;
            return (a.As<nuint>() * b.As<nuint>()).As<UIntPtr_Partial>();
        }

        public static UIntPtr_Partial? operator *(UIntPtr_Partial? a, UIntPtr_Partial? b)
        {
            if (a.As<nuint?>() == null || b.As<nuint?>() == null)
                return null;
            return (a.As<nuint>() * b.As<nuint>()).As<UIntPtr_Partial>();
        }

        public static UIntPtr_Partial? operator /(UIntPtr_Partial a, UIntPtr_Partial? b)
        {
            if (b.As<nuint?>() == null)
                return null;
            return (a.As<nuint>() / b.As<nuint>()).As<UIntPtr_Partial>();
        }

        public static UIntPtr_Partial? operator /(UIntPtr_Partial? a, UIntPtr_Partial? b)
        {
            if (a.As<nuint?>() == null || b.As<nuint?>() == null)
                return null;
            return (a.As<nuint>() / b.As<nuint>()).As<UIntPtr_Partial>();
        }

        public static bool operator >(UIntPtr_Partial a, UIntPtr_Partial? b)
        {
            if (b.As<nuint?>() == null)
                return false;
            return a.As<nuint>() > b.As<nuint>();
        }

        public static bool operator >(UIntPtr_Partial? a, UIntPtr_Partial? b)
        {
            if (a.As<nuint?>() == null || b.As<nuint?>() == null)
                return false;
            return a.As<nuint>() > b.As<nuint>();
        }

        public static bool operator <(UIntPtr_Partial a, UIntPtr_Partial? b)
        {
            if (b.As<nuint?>() == null)
                return false;
            return a.As<nuint>() < b.As<nuint>();
        }

        public static bool operator <(UIntPtr_Partial? a, UIntPtr_Partial? b)
        {
            if (a.As<nuint?>() == null || b.As<nuint?>() == null)
                return false;
            return a.As<nuint>() < b.As<nuint>();
        }

        public static bool operator >=(UIntPtr_Partial a, UIntPtr_Partial? b)
        {
            if (b.As<nuint?>() == null)
                return false;
            return a.As<nuint>() >= b.As<nuint>();
        }

        public static bool operator >=(UIntPtr_Partial? a, UIntPtr_Partial? b)
        {
            if (a.As<nuint?>() == null || b.As<nuint?>() == null)
                return false;
            return a.As<nuint>() >= b.As<nuint>();
        }

        public static bool operator <=(UIntPtr_Partial a, UIntPtr_Partial? b)
        {
            if (b.As<nuint?>() == null)
                return false;
            return a.As<nuint>() <= b.As<nuint>();
        }

        public static bool operator <=(UIntPtr_Partial? a, UIntPtr_Partial? b)
        {
            if (a.As<nuint?>() == null || b.As<nuint?>() == null)
                return false;
            return a.As<nuint>() <= b.As<nuint>();
        }
        public static UIntPtr_Partial? operator &(UIntPtr_Partial a, UIntPtr_Partial? b)
        {
            if (b.As<nuint?>() == null)
                return null;
            return (a.As<nuint>() & b.As<nuint>()).As<UIntPtr_Partial>();
        }

        public static UIntPtr_Partial? operator &(UIntPtr_Partial? a, UIntPtr_Partial? b)
        {
            if (a.As<nuint?>() == null || b.As<nuint?>() == null)
                return null;
            return (a.As<nuint>() & b.As<nuint>()).As<UIntPtr_Partial>();
        }

        public static UIntPtr_Partial? operator |(UIntPtr_Partial a, UIntPtr_Partial? b)
        {
            if (b.As<nuint?>() == null)
                return null;
            return (a.As<nuint>() | b.As<nuint>()).As<UIntPtr_Partial>();
        }

        public static UIntPtr_Partial? operator |(UIntPtr_Partial? a, UIntPtr_Partial? b)
        {
            if (a.As<nuint?>() == null || b.As<nuint?>() == null)
                return null;
            return (a.As<nuint>() | b.As<nuint>()).As<UIntPtr_Partial>();
        }
    }
}