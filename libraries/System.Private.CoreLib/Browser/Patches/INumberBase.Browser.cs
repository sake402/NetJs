namespace System.Numerics
{
    [NetJs.ForcePartial(typeof(INumberBase<>))]
    public partial interface INumberBase_Partial<TSelf>
    {
        [NetJs.Name(NetJs.Constants.IsTypeName)]
        public static bool Is(object value, NativeAction<object>? result)
        {
            bool isBoxed = NetJs.Script.IsBoxed(value);
            var valueTypePrototype = Object.GetClassPrototypeOf(value);
            //if (isBoxed && 
            //    valueTypePrototype.Kind != TypeKindModel.Enum && 
            //    value.GetType() != typeof(TSelf))
            //    return false;
            var tSelfPrototype = NetJs.Script.GetPrototype<TSelf>();
            var unboxedValue = NetJs.Script.Unbox(value);
            if (isBoxed)
            {
                if (valueTypePrototype.Kind == TypeKindModel.Enum)
                {
                    if (valueTypePrototype.As<EnumPrototype>().UnderlyingType.KnownType.IsNumeric() && valueTypePrototype.As<EnumPrototype>().UnderlyingType.KnownType == tSelfPrototype.KnownType)
                    {
                        if (NetJs.Script.IsDefined(result) && result != null)
                            result(unboxedValue);
                        return true;
                    }
                    return false;
                }
            }
            var nativeType = NetJs.Script.TypeOf(unboxedValue);
            if ((nativeType.NativeEquals("number") || nativeType.NativeEquals("bigint")) && tSelfPrototype.KnownType.IsNumeric() && (!isBoxed || valueTypePrototype == tSelfPrototype))
            {
                if (NetJs.Script.IsDefined(result) && result != null)
                    result(unboxedValue);
                return true;
            }
            //if ((t.NativeEquals("number") && tSelfPrototype.KnownType.IsNumeric()) ||
            //    (t.NativeEquals("bigint") && tSelfPrototype.KnownType.IsLongIntegerNumeric()))
            //    return true;
            return false;
        }
    }
}