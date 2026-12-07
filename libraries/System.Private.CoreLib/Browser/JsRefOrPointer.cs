using System;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Window;

namespace NetJs
{
    //public interface IRefOrPointer
    //{
    //    //int? _arrayOffset { get; }
    //}
    //class GetterSetter
    //{
    //    internal NativeFunction<int?, object> _getter = default!;
    //    internal NativeAction<object, int?> _setter = default!;
    //}
    public abstract class JsRefOrPointer
    {
        //Faster dataSourcetype instead of slow casting every time
        [NetJs.External]
        //[Flags]
        internal enum DataSourceType
        {
            _object,
            _array,
            _dataView,
            _parentRef,
            //_getter_setter = 0x80,
        }

        protected internal object? _virtualAddress;
        internal uint GetVirtualAddress()
        {
            if (_virtualAddress != null)
            {
                if (NetJs.Script.TypeOf(_virtualAddress).NativeEquals("function"))
                {
                    var vadd = _virtualAddress.As<NativeFunction<JsRefOrPointer, uint>>();
                    _virtualAddress = null;
                    _virtualAddress = vadd(this).As<object>();
                }
                return _virtualAddress.As<uint>();
            }
            return 0;
        }
        internal void SetVirtualAddress(uint add)
        {
            if (_virtualAddress == null || NetJs.Script.TypeOf(_virtualAddress).NativeEquals("function"))
            {
                _virtualAddress = add.As<NativeFunction<JsRefOrPointer, uint>>();
            }
            else if (_virtualAddress.As<uint>() != add)
            {
                throw null!;
            }
        }
        internal JsRefOrPointer? _root;
        internal object? _dataSource;
        internal object? _object;
        internal object[]? _array;
        internal DataView? _dataView;
        internal JsRefOrPointer? _parentRef;
        internal DataSourceType? _dataSourceType;
        internal void setDatasource(DataSourceType? type, [NetJs.Box(false)] object? dataSource)
        {
            _dataSource = dataSource;
            _dataSourceType = type;
            switch (type)
            {
                case DataSourceType._object:
                    _object = _dataSource.As<object[]>();
                    break;
                case DataSourceType._array:
                    _array = _dataSource.As<object[]>();
                    break;
                case DataSourceType._parentRef:
                    _parentRef = _dataSource.As<JsRefOrPointer>();
                    break;
                case DataSourceType._dataView:
                    _dataView = _dataSource.As<DataView>();
                    break;
            }
        }
        internal Type _dataSourceTypeInfo;
        internal int? _byteOffset;
        //make this a field too for performance reasons. Field read is faster than calling property get
        //internal int? _arrayOffset;
        internal void setByteOffset(int? byteOffset)
        {
            _byteOffset = byteOffset;
            //_arrayOffset = _byteOffset == null ? null : byteOffset.As<int>() / _sizeOfItem;
        }
        internal void setArrayOffset(int? arrayOffset)
        {
            _byteOffset = arrayOffset == null ? null : arrayOffset.As<int>() * _sizeOfItem;
            //_arrayOffset = arrayOffset;
        }
        //internal int? _arrayOffset => _byteOffset == null ? null : _byteOffset.As<int>() / SizeOfItem;
        internal int _sizeOfItem;
        //public int SizeOfItem => _sizeOfItem ??= Marshal.CalculateSizeOf(Type.As<RuntimeType>());
        internal Type _type = default!;

        internal void setType(Type type)
        {
            _type = type;
            _dataSourceTypeInfo = type;
            _sizeOfItem = Marshal.CalculateSizeOf(type.As<RuntimeType>());
        }
        static internal readonly JsPointer _pinnedPointer = new JsPointer(null!, null!, null!);
        //public abstract Type Type { get; }
        //public abstract object? RefValue { get; set; }
        //[NetJs.Name(NetJs.Constants.Clone)]
        //public abstract RefOrPointer Clone();
        protected internal bool _isPointer;
        public static int Compare(JsRefOrPointer? first, JsRefOrPointer? second)
        {
            if (first == null)
                return second == null ? 0 : -1;
            if (second == null)
                return 1;
            if (first._object != null && second._object != null)
            {
                //object pointer, not sure how to compare this yet
                //Shold return zero if referencing the same object though
                return -1;
            }
            //Comparing two array pointers should point to same memory allocation
            Debug.Assert(first.Overlaps(second), "Reference/Pointer must overlap to compare them");
            return ((first._byteOffset ?? 0) - (second._byteOffset ?? 0)) / first._sizeOfItem;
        }
        public JsRefOrPointer GetRefWithBackingArrayOrObject(out int byteOffset/*, out int arrayOffset*/)
        {
            JsRefOrPointer? where = this;
            int bOffset = 0;
            //int arrOffset = 0;
            while (where != null)
            {
                bOffset += where._byteOffset ?? 0;
                //arrOffset += where._arrayOffset ?? 0;
                if (where._array != null)
                {
                    //arrayOffset = arrOffset;
                    byteOffset = bOffset;
                    return where;
                }
                else if (where._dataView != null)
                {
                    //arrayOffset = arrOffset;
                    byteOffset = bOffset;
                    return where;
                }
                else if (where._object != null)
                {
                    //if (where.Type.As<RuntimeType>()._prototype.Flags.TypeHasFlag(TypeFlagsModel.IsInlineArray) ||
                    //    where.Type.As<RuntimeType>()._prototype.Flags.TypeHasFlag(TypeFlagsModel.IsPureStruct))
                    //{
                    //arrayOffset = arrOffset;
                    byteOffset = bOffset;
                    return where;
                    //}
                }
                else if (where._parentRef != null)
                {
                    where = where._parentRef;
                }
                else
                {
                    //arrayOffset = arrOffset;
                    byteOffset = bOffset;
                    return where;
                }
            }
            //arrayOffset = arrOffset;
            byteOffset = bOffset;
            return this;
        }

        [NetJs.Name(Constants.DefaultTypeName)]
        public static JsRefOrPointer Default()
        {
            return _pinnedPointer;
        }

        internal NativeFunction<int?, object> _getter;
        internal NativeAction<object, int?> _setter;
        internal JsRefOrPointer(JsRefOrPointer parent, Type type)
        {
            //TODO: We dont want too much nested ref, walk to the root and use that
            //var root = parent.GetRefWithBackingArrayOrObject(out var byteOffset, out _);
            setDatasource(DataSourceType._parentRef, parent);
            if (type != null)
            {
                setType(type);
            }
        }
        //protected RefOrPointer() { }
        internal JsRefOrPointer(NativeFunction<int?, object> getter, NativeAction<object, int?> setter, Type type)
        {
            _getter = getter;
            _setter = setter;
            if (type != null)
            {
                setType(type);
            }
            //_dataSource = new GetterSetter { _getter = getter.As<NativeFunction<int?, object>>(), _setter = setter.As<NativeAction<object, int?>>() };
            //_dataSourceType = DataSourceType._getter_setter;
        }

        //internal NativeFunction<int?, T>? _getter
        //{
        //    get
        //    {
        //        if (_dataSourceType != null && (_dataSourceType.As<DataSourceType>() & DataSourceType._getter_setter) != 0)
        //        {
        //            return _dataSource.As<GetterSetter>()._getter.As<NativeFunction<int?, T>>();
        //        }
        //        return null;
        //    }
        //}
        //internal NativeAction<T, int?>? _setter
        //{
        //    get
        //    {
        //        if (_dataSourceType != null && (_dataSourceType.As<DataSourceType>() & DataSourceType._getter_setter) != 0)
        //        {
        //            return _dataSource.As<GetterSetter>()._setter.As<NativeAction<T, int?>>();
        //        }
        //        return null;
        //    }
        //}
        //internal object? _object
        //{
        //    get
        //    {
        //        if ((_dataSourceType/* & ~DataSourceType._getter_setter*/) == DataSourceType._object)
        //        {
        //            //if ((_dataSourceType & DataSourceType._getter_setter) != 0)
        //            //{
        //            //    return _dataSource.As<GetterSetter>()._getter.As<NativeFunction<int?, T>>()(null);
        //            //}
        //            return _dataSource;
        //        }
        //        if (_dataSource == null || _dataSourceType != null)
        //            return ((object?)null);
        //        if (NetJs.Script.InstanceOf<JsRefOrPointer>(_dataSource))
        //            return ((object?)null);
        //        if (_type.As<RuntimeType>()._prototype.KnownType == KnownTypeHandle.SystemVoid)//void *
        //        {
        //            if (!Array.Is(_dataSource, null))
        //            {
        //                _dataSourceType = DataSourceType._object;
        //                return _dataSource;
        //            }
        //            return ((object?)null); //is an array
        //        }
        //        if (_type.IsInstanceOfType(_dataSource))
        //        {
        //            _dataSourceType = DataSourceType._object;
        //            return _dataSource;
        //        }
        //        return ((object?)null);
        //    }
        //}

        //internal object[]? _array
        //{
        //    get
        //    {
        //        if ((_dataSourceType/* & ~DataSourceType._getter_setter*/) == DataSourceType._array)
        //        {
        //            //if ((_dataSourceType & DataSourceType._getter_setter) != 0)
        //            //{
        //            //    return _dataSource.As<GetterSetter>()._getter.As<NativeFunction<int?, T[]>>()(null);
        //            //}
        //            return _dataSource.As<object[]>();
        //        }
        //        if (_dataSource == null || _dataSourceType != null)
        //            return null;
        //        if (_dataSource != null && _dataSource[NetJs.Constants.IsProxy].As<bool>() == true) //compat with proxy array (ArrayProxyHandler), which is not a real array, but a proxy to an array
        //        {
        //            var handler = _dataSource[NetJs.Constants.ProxyHandler];
        //            if (handler is IArrayProxyHandler)
        //            {
        //                _dataSourceType = DataSourceType._array;
        //                return _dataSource.As<object[]>();
        //            }
        //        }
        //        if (_type.MakeArrayType().IsInstanceOfType(_dataSource))
        //        {
        //            _dataSourceType = DataSourceType._array;
        //            return _dataSource.As<object[]>();
        //        }
        //        return null;
        //    }
        //}
        //internal DataView? __dataView
        //{
        //    get
        //    {
        //        if ((_dataSourceType/* & ~DataSourceType._getter_setter*/) == DataSourceType._dataView)
        //            return _dataSource.As<DataView>();
        //        if (_dataSource == null || _dataSourceType != null)
        //            return null;
        //        if (_dataSource is DataView dv)
        //        {
        //            _dataSourceType = DataSourceType._dataView;
        //            return dv;
        //        }
        //        return null;
        //    }
        //}

        //internal JsRefOrPointer? _parentRef
        //{
        //    get
        //    {
        //        if ((_dataSourceType/* & ~DataSourceType._getter_setter*/) == DataSourceType._parentRef)
        //            return _dataSource.As<JsRefOrPointer>();
        //        if (_dataSource == null || _dataSourceType != null)
        //            return null;
        //        //TChar* p = stringPointer;
        //        //ref p
        //        //dataType is a reference, like int*, this make this ref itself an int** or ref int*. It is an _object(allows us to replace the whole _object) reference to p
        //        //if (typeof(RefOrPointer).IsAssignableFrom(_type))
        //        var kt = _type.As<RuntimeType>()._prototype.KnownType;
        //        if (kt == KnownTypeHandle.SystemReference || kt == KnownTypeHandle.SystemPointer)
        //            return null;
        //        if (NetJs.Script.InstanceOf<JsRefOrPointer>(_dataSource))
        //        {
        //            _dataSourceType = DataSourceType._parentRef;
        //            return _dataSource.As<JsRefOrPointer>();
        //        }
        //        return null;
        //    }
        //}

        [Name(NetJs.Constants.RefValueName)]
        object? v
        {
            get => GetAt();
            [param: NetJs.Box(false)]
            set => SetAt(value);
        }

        //public override Type Type => _type ??= _type;
        bool IsConvertibleToNativeByteArray => _type.As<RuntimeType>()._prototype.Flags.TypeHasFlag(TypeFlagsModel.IsInlineArray) ||
            _type.As<RuntimeType>()._prototype.Flags.TypeHasFlag(TypeFlagsModel.IsPureStruct);
        public object? Value
        {
            get => GetAt();
            [param: NetJs.Box(false)]
            set => SetAt(value);
        }

        public object? RefValue
        {
            get => GetAt(0);
            [param: NetJs.Box(false)]
            set => SetAt(value!, 0);
        }

        //byte[]? GetNativeByteArray()
        //{
        //    if (_object != null && IsConvertibleToNativeByteArray)
        //    {
        //        return RuntimeHelpers.StructToByteArray(_object);
        //    }
        //    return null;
        //}

        public Array? GetBackingArray()
        {
            if (_object != null && IsConvertibleToNativeByteArray)
            {
                return _object.fieldsToObjectArray;
            }
            return _array;
        }

        public object[] ToArray(int length = -1)
        {
            var root = GetRefWithBackingArrayOrObject(out var byteOffset/*, out var arrayOffset*/).As<JsRefOrPointer>();
            var arr = root._array;
            var obj = root._object;
            if (arr == null && obj != null)
                return [obj];
            if (arr == null)
                throw new InvalidOperationException("Not based on an array");
            if (byteOffset == 0 && length < 0)
                return arr.As<object[]>();
            int start = byteOffset / _sizeOfItem;
            if (length < 0)
                length = arr.Length - start;
            var newArray = Array.CreateInstance(_type, length).As<object[]>();
            Array.Copy(arr, start, newArray, 0, length);
            return newArray;
        }

        internal DataView? _builtDataView;
        public DataView GetDataView()
        {
            if (this == JsRefOrPointer._pinnedPointer.As<JsRefOrPointer>())
                return null!;
            if (_dataView != null)
                return _dataView;
            if (_dataSourceType == DataSourceType._parentRef || NetJs.Script.InstanceOf<JsRefOrPointer>(_dataSource))
            {
                _dataSourceType = DataSourceType._parentRef;
                return _dataSource.As<JsRefOrPointer>().GetDataView();
            }
            if (_builtDataView != null)
                return _builtDataView;
            var array = GetBackingArray().As<object[]>();
            if (array == null && _object == null)
                throw new InvalidOperationException("Not based on an array/object");
            var type = _type;
            if (array != null)
            {
                var elementType = Array.GetArrayElementType(array);
                type = elementType ?? type;
            }
            var knownType = type.As<RuntimeType>()._prototype.KnownType;
            if (knownType == KnownTypeHandle.SystemEnum)
            {
                knownType = type.As<RuntimeType>()._prototype.As<EnumPrototype>().UnderlyingType.KnownType;
            }
            if (!knownType.IsNumeric())
                throw new InvalidOperationException("Not supported on non-numeric types");
            //if (_byteOffset != 0)
            //throw new InvalidOperationException("Not supported on non-root ref");
            object[] arr = array ?? NetJs.Script.CreateArrayFromValues(_object!);
            var buffer = RuntimeHelpers.ArrayBufferFrom(arr, knownType) ?? throw new NotSupportedException("Size not supported");
            _builtDataView = new DataView(buffer);
            //_dataView["array"] = arr;
            return _builtDataView;
        }

        //void UpdateOriginalArray()
        //{
        //    if (_dataView != null)
        //    {
        //        var knownType = Type.As<RuntimeType>()._model.As<TypeModel>().KnownType;
        //        //update the original array from the dataView
        //        //var originalArray = _dataView["array"].As<Array>();
        //        Array originalArray = _array!;
        //        if (NetJs.Script.IsDefined(originalArray))
        //        {
        //            for (int i = 0; i < originalArray.Length; i++)
        //            {
        //                var ix = i * SizeOfItem;
        //                var value = knownType switch
        //                {
        //                    KnownTypeHandle.SystemByte => _dataView.getUint8(ix).As<object>(),
        //                    KnownTypeHandle.SystemInt16 => _dataView.getInt16(ix, true).As<object>(),
        //                    KnownTypeHandle.SystemUInt16 or KnownTypeHandle.SystemChar => _dataView.getUint16(ix, true).As<object>(),
        //                    KnownTypeHandle.SystemInt32 or KnownTypeHandle.SystemIntPtr => _dataView.getInt32(ix, true).As<object>(),
        //                    KnownTypeHandle.SystemUint32 or KnownTypeHandle.SystemUintPtr => _dataView.getUint32(ix, true).As<object>(),
        //                    KnownTypeHandle.SystemInt64 => _dataView.getBigInt64(ix, true).As<object>(),
        //                    KnownTypeHandle.SystemUint64 => _dataView.getBigUint64(ix, true).As<object>(),
        //                    KnownTypeHandle.SystemFloat => _dataView.getFloat32(ix, true).As<object>(),
        //                    KnownTypeHandle.SystemDouble => _dataView.getFloat64(ix, true).As<object>(),
        //                    // Handle other sizes as needed
        //                    _ => throw new NotSupportedException("Size not supported")
        //                };
        //                originalArray[i] = value;
        //            }
        //        }
        //    }
        //}


        //void UpdateOriginalArrayItem(int arrayStartIndex, int byteStartIndex, int itemCount)
        //{
        //    if (_dataView != null)
        //    {
        //        RuntimeHelpers.UpdateArrayFromDataView(_array!, Type, _dataView, arrayStartIndex, byteStartIndex, itemCount);
        //        ////copy it, this dataView could be invalidated, while modifying the underlying array
        //        //var dataView = _dataView;
        //        //var knownType = Type.As<RuntimeType>()._prototype.KnownType;
        //        //if (knownType == KnownTypeHandle.SystemEnum)
        //        //{
        //        //    knownType = Type.As<RuntimeType>()._prototype.As<EnumPrototype>().UnderlyingType.KnownType;
        //        //}
        //        //Array originalArray = _array!;
        //        ////byte should start in the right place. eg for 2 sized item [0,1] => 0, [2,3]=>2
        //        //byteStartIndex = (byteStartIndex / SizeOfItem) * SizeOfItem;
        //        //do
        //        //{
        //        //    var value = RuntimeHelpers.ReadDataView<object>(dataView, knownType, byteStartIndex);
        //        //    //var value = knownType switch
        //        //    //{
        //        //    //    KnownTypeHandle.SystemSByte => dataView.getInt8(byteStartIndex).As<object>(),
        //        //    //    KnownTypeHandle.SystemByte => dataView.getUint8(byteStartIndex).As<object>(),
        //        //    //    KnownTypeHandle.SystemInt16 => dataView.getInt16(byteStartIndex, true).As<object>(),
        //        //    //    KnownTypeHandle.SystemUInt16 or KnownTypeHandle.SystemChar => dataView.getUint16(byteStartIndex, true).As<object>(),
        //        //    //    KnownTypeHandle.SystemInt32 or KnownTypeHandle.SystemIntPtr => dataView.getInt32(byteStartIndex, true).As<object>(),
        //        //    //    KnownTypeHandle.SystemUint32 or KnownTypeHandle.SystemUIntPtr => dataView.getUint32(byteStartIndex, true).As<object>(),
        //        //    //    KnownTypeHandle.SystemInt64 => dataView.getBigInt64(byteStartIndex, true).As<object>(),
        //        //    //    KnownTypeHandle.SystemUint64 => dataView.getBigUint64(byteStartIndex, true).As<object>(),
        //        //    //    KnownTypeHandle.SystemSingle => dataView.getFloat32(byteStartIndex, true).As<object>(),
        //        //    //    KnownTypeHandle.SystemDouble => dataView.getFloat64(byteStartIndex, true).As<object>(),
        //        //    //    // Handle other sizes as needed
        //        //    //    _ => throw new NotSupportedException("Size not supported")
        //        //    //};
        //        //    originalArray[arrayStartIndex] = value;
        //        //    byteStartIndex += SizeOfItem;
        //        //    arrayStartIndex++;
        //        //} while (--count > 0);
        //    }
        //}

        //object? GetInRootWithoutLocalOffset(int? overAllArrayOffset, int? byteOffset)
        //{
        //    Debug.Assert(_dataSourceType != DataSourceType._parentRef);
        //    //var type = _root?._type ?? _type;
        //    var obj = _object.As<object>();
        //    if (obj != null)
        //    {
        //        if (_dataSourceTypeInfo.As<RuntimeType>()._prototype.Flags.TypeHasFlag(TypeFlagsModel.IsInlineArray))
        //        {
        //            return obj.fieldsToObjectArray[overAllArrayOffset ?? 0];
        //        }
        //        else if (obj.GetClassPrototype().Flags.TypeHasFlag(TypeFlagsModel.IsValueType) &&
        //            _dataSourceTypeInfo.As<RuntimeType>()._prototype.KnownType.IsNumeric())
        //        {
        //            return obj!.GetField(overAllArrayOffset ?? 0, _dataSourceTypeInfo.As<RuntimeType>()._prototype);
        //        }
        //    }
        //    if (overAllArrayOffset != null)
        //    {
        //        var arr = _array;
        //        if (arr != null)
        //        {
        //            var arrayElementType = Array.GetArrayElementType(arr);
        //            if (arrayElementType is not null && arrayElementType != _dataSourceTypeInfo)
        //            {
        //                if (BitCaster.CanCast(arrayElementType) && BitCaster.CanCast(_dataSourceTypeInfo))
        //                {
        //                    byteOffset ??= overAllArrayOffset.As<int>() * _sizeOfItem;
        //                    var value = BitCaster.ReInterpretRead(arrayElementType, _dataSourceTypeInfo, arr, byteOffset.As<int>());
        //                    return value;
        //                }
        //            }
        //        }
        //    }
        //    return _getter!(overAllArrayOffset);
        //}

        //void SetInRootWithoutLocalOffset(object value, int? overAllArrayOffset, int? byteOffset)
        //{
        //    Debug.Assert(_dataSourceType != DataSourceType._parentRef);
        //    //var type = _root?._type ?? _type;
        //    var obj = _object.As<object>();
        //    if (obj != null)
        //    {
        //        if (_dataSourceTypeInfo.As<RuntimeType>()._prototype.Flags.TypeHasFlag(TypeFlagsModel.IsInlineArray))
        //        {
        //            unchecked
        //            {
        //                obj.fieldsToObjectArray[overAllArrayOffset ?? 0] = value.As<object>()!;
        //                return;
        //            }
        //        }
        //        else if (_object!.GetClassPrototype().Flags.TypeHasFlag(TypeFlagsModel.IsValueType) && _dataSourceTypeInfo.As<RuntimeType>()._prototype.KnownType.IsNumeric())
        //        {
        //            obj.SetField(overAllArrayOffset ?? 0, _dataSourceTypeInfo.As<RuntimeType>()._prototype, value.As<object>());
        //            return;
        //        }
        //    }
        //    if (overAllArrayOffset != null)
        //    {
        //        var arr = _array;
        //        if (arr != null)
        //        {
        //            var arrayElementType = Array.GetArrayElementType(arr);
        //            if (arrayElementType != null && arrayElementType != _dataSourceTypeInfo)
        //            {
        //                if (BitCaster.CanCast(arrayElementType) && BitCaster.CanCast(_dataSourceTypeInfo))
        //                {
        //                    byteOffset ??= overAllArrayOffset.Value * _sizeOfItem;
        //                    BitCaster.ReInterpretWrite(arrayElementType, _dataSourceTypeInfo, arr, value!.As<object>(), byteOffset.As<int>());
        //                    return;
        //                }
        //            }
        //        }
        //    }
        //    _setter!(value, overAllArrayOffset);
        //}

        public object? GetInRootWithBitCast(Type TTo/*, int? arrResolveayOffset*/, int? byteOffset)
        {
            if ((_array != null || _object != null) &&
                byteOffset != null &&
                TTo != _dataSourceTypeInfo &&
                BitCaster.CanCast(_dataSourceTypeInfo) &&
                BitCaster.CanCast(TTo))
            {
                var arr = _array ?? NetJs.Script.CreateArrayFromValues(_object!);
                return BitCaster.ReInterpretRead(_dataSourceTypeInfo, TTo, arr, byteOffset.As<int>());
            }
            //Debug.Assert(_dataSourceType != DataSourceType._parentRef);
            //var type = _root?._type ?? _type;
            var obj = _object;
            int? arrayOffset = byteOffset == null ? null : byteOffset.As<int>() / (TTo.As<RuntimeType>()._prototype.Size.As<int?>() ?? 4);
            if (byteOffset != null && obj != null)
            {
                if (_dataSourceTypeInfo.As<RuntimeType>()._prototype.Flags.TypeHasFlag(TypeFlagsModel.IsInlineArray))
                {
                    unchecked
                    {
                        return obj.fieldsToObjectArray[arrayOffset ?? 0];
                    }
                }
                else if (obj.GetClassPrototype().Flags.TypeHasFlag(TypeFlagsModel.IsValueType) && _dataSourceTypeInfo.As<RuntimeType>()._prototype.KnownType.IsNumeric())
                {
                    return obj!.GetField(arrayOffset ?? 0, _dataSourceTypeInfo.As<RuntimeType>()._prototype);
                }
            }
            //if (arrayOffset != null)
            //{
            //    var arr = _array;
            //    if (arr != null)
            //    {
            //        //var arrayElementType = Array.GetArrayElementType(arr);
            //        //if (arrayElementType is not null && arrayElementType != _dataSourceTypeInfo)
            //        //{
            //        if (BitCaster.CanCast(arrayElementType) && BitCaster.CanCast(_dataSourceTypeInfo))
            //        {
            //            byteOffset ??= arrayOffset.As<int>() * _sizeOfItem;
            //            var value = BitCaster.ReInterpretRead(arrayElementType, _dataSourceTypeInfo, arr, byteOffset.As<int>());
            //            return value;
            //        }
            //        //}
            //    }
            //}
            return _getter!(arrayOffset);
            //var t = GetInRootWithoutLocalOffset(arrayOffset, byteOffset);
            //if (TTo.IsAssignableFrom(_dataSourceTypeInfo) && TTo.IsInstanceOfType(t))
            //    return t;
            //throw null!;
            //return Unsafe.BitCast<object, TTo>(t);
        }

        public void SetInRootWithBitCast(Type TFrom, object value/*, int? arrayOffset*/, int? byteOffset)
        //where TFrom : allows ref struct
        {
            //var from = _type.As<RuntimeType>()._prototype;
            //var to = TFrom.As<RuntimeType>()._prototype;
            //var type = _root?._type ?? _type;
            int? arrayOffset = byteOffset == null ? null : byteOffset.As<int>() / (TFrom.As<RuntimeType>()._prototype.Size.As<int?>() ?? 4);
            if ((_array != null || _object != null) &&
                byteOffset != null &&
                TFrom != _dataSourceTypeInfo &&
                BitCaster.CanCast(_dataSourceTypeInfo) &&
                BitCaster.CanCast(TFrom))
            {
                var arr = _array ?? NetJs.Script.CreateArrayFromValues(_object!);
                BitCaster.ReInterpretWrite(_dataSourceTypeInfo, TFrom, arr, value, byteOffset.As<int>());
                if (_array == null)
                {
                    unchecked
                    {
                        //_dataSource = arr[0].As<object>();
                        _setter(arr[0], arrayOffset);
                    }
                }
            }
            else
            {
                //if (_type.IsAssignableFrom(TFrom) && _dataSourceTypeInfo.IsInstanceOfType(value))
                //{
                var obj = _object;
                if (obj != null)
                {
                    if (_dataSourceTypeInfo.As<RuntimeType>()._prototype.Flags.TypeHasFlag(TypeFlagsModel.IsInlineArray))
                    {
                        unchecked
                        {
                            obj.fieldsToObjectArray[arrayOffset ?? 0] = value.As<object>()!;
                            return;
                        }
                    }
                    else if (_object!.GetClassPrototype().Flags.TypeHasFlag(TypeFlagsModel.IsValueType) && _dataSourceTypeInfo.As<RuntimeType>()._prototype.KnownType.IsNumeric())
                    {
                        obj.SetField(arrayOffset ?? 0, _dataSourceTypeInfo.As<RuntimeType>()._prototype, value.As<object>());
                        return;
                    }
                }
                //if (arrayOffset != null)
                //{
                //    var arr = _array;
                //    if (arr != null)
                //    {
                //        var arrayElementType = Array.GetArrayElementType(arr);
                //        if (arrayElementType != null && arrayElementType != _dataSourceTypeInfo)
                //        {
                //            if (BitCaster.CanCast(arrayElementType) && BitCaster.CanCast(_dataSourceTypeInfo))
                //            {
                //                byteOffset ??= arrayOffset.Value * _sizeOfItem;
                //                BitCaster.ReInterpretWrite(arrayElementType, _dataSourceTypeInfo, arr, value!.As<object>(), byteOffset.As<int>());
                //                return;
                //            }
                //        }
                //    }
                //}
                _setter!(value, arrayOffset);
                //SetInRootWithoutLocalOffset(value, arrayOffset, byteOffset);
                //}
                //else
                //    throw null!;
                //SetInRootWithoutLocalOffset(BitCaster.ReInterpretRead(typeof(TFrom), _type, [value], byteOffset)/* Unsafe.BitCast<TFrom, T>(value)*/, arrayOffset, byteOffset);
            }
        }

        //TTo GetWithBitCast<TTo>(int _offset)
        //{
        //    var t = GetAt(_offset);
        //    if (t is TTo tto)
        //        return tto;
        //    return Unsafe.BitCast<T, TTo>(t);
        //}

        //void SetWithBitCast<TFrom>(TFrom value, int? _offset = null)
        //{
        //    //if (typeof(TTo) == typeof(object))
        //    //SetAt(value, _offset);
        //    //else
        //    if (value is T t)
        //        SetAt(t, _offset);
        //    else
        //        SetAt(Unsafe.BitCast<TFrom, T>(value), _offset);
        //}

        public object? GetAt(int? _offset = null)
        {
            if (NetJs.Script.TypeOf(_offset).NativeEquals("bigint"))
                _offset = NetJs.Script.Write<int>("Number(_offset)");
            int offset = _offset ?? 0;
            if (_dataSourceType == DataSourceType._parentRef && _parentRef != null)
            {
                var arrayRootRef = GetRefWithBackingArrayOrObject(out var byteOffset);
                if (byteOffset < 0)
                    byteOffset = 0;
                byteOffset += offset * _sizeOfItem;
                var value = arrayRootRef.GetInRootWithBitCast(_type, byteOffset);
                return value;
            }
            var mbyteOffset = offset * _sizeOfItem + (_byteOffset ?? 0);
            return GetInRootWithBitCast(_type, _byteOffset == null && _offset == null ? null : mbyteOffset);
        }

        public void SetAt([NetJs.Box(false)] object? value, int? _offset = null)
        {
            Debug.Assert(!NetJs.Script.IsBoxed(value) || _type.As<RuntimeType>()._prototype.KnownType == KnownTypeHandle.SystemObject);
            if (NetJs.Script.TypeOf(_offset).NativeEquals("bigint"))
                _offset = NetJs.Script.Write<int>("Number(_offset)");
            int offset = _offset ?? 0;
            if (_parentRef != null)
            {
                var arrayRootRef = GetRefWithBackingArrayOrObject(out var byteOffset/*, out var arrayOffset*/);
                if (byteOffset < 0)
                    byteOffset = 0;
                byteOffset += offset * _sizeOfItem;
                int arrayOffsetInRoot = byteOffset / arrayRootRef._sizeOfItem;
                arrayRootRef.SetInRootWithBitCast(_type, value,/* arrayOffsetInRoot,*/ byteOffset);
            }
            else
            {
                //offset += _arrayOffset ?? 0;
                //var mbyteOffset = offset * _sizeOfItem;
                var mbyteOffset = offset * _sizeOfItem + (_byteOffset ?? 0);
                SetInRootWithBitCast(_type, value, /*_byteOffset == null && _offset == null ? null : offset,*/ mbyteOffset);
            }
        }

        //private T v
        //{
        //    get
        //    {
        //        return Value;
        //    }
        //    set
        //    {
        //        Value = value;
        //    }
        //}

        [NetJs.Name(NetJs.Constants.Clone)]
        public JsRefOrPointer Clone()
        {
            if (this == JsRefOrPointer._pinnedPointer)
                return this;
            //var clone = Object.Assign(Object.Create(Object.GetPrototypeOf(this)), this).As<RefOrPointer>();
            //clone._root = _root ?? this;
            //clone._castCache = null;

            JsRefOrPointer clone = _isPointer ? new JsPointer(_getter, _setter, _type) : new JsRef(_getter, _setter, _type);
            clone._dataSource = _dataSource;
            clone._array = _array;
            clone._object = _object;
            clone._parentRef = _parentRef;
            clone._dataView = _dataView;
            clone._dataSourceType = _dataSourceType;
            clone._dataSourceTypeInfo = _dataSourceTypeInfo;
            clone._sizeOfItem = _sizeOfItem;
            clone._type = _type;
            clone.setByteOffset(_byteOffset);
            clone._builtDataView = _builtDataView;
            clone._virtualAddress = _virtualAddress;
            clone._root = _root ?? this;
            return clone;
        }

        //public void CopyTo(JsRefOrPointer dst, int count)
        //{
        //    if (!Array.Is(Value, null) || !Array.Is(dst.Value, null))
        //    {
        //        throw new InvalidOperationException("Both ref must be an array");
        //    }
        //    for (int i = 0; i < count; i++)
        //    {
        //        dst.Value.As<Array>()[(dst._arrayOffset ?? 0) + i] = Value.As<Array>()[(_arrayOffset ?? 0) + i];
        //    }
        //}

        public JsRefOrPointer this[int offset]
        {
            get
            {
                return Add(offset);
            }
        }

        public JsRefOrPointer AddByteOffset(int byteOffset)
        {
            if (byteOffset == 0)
                return this;
            var root = GetRefWithBackingArrayOrObject(out var totalByteOffset/*, out _*/);
            //if (root._virtualAddress == null)
            //{
            //    root._virtualAddress = /*static (root) => */InteropUtility.castPtr2Address(root).As<object>();
            //}
            JsRefOrPointer clone = root.Clone();
            clone._type = _type; //even though we clone the root, the type must be this type
            clone._sizeOfItem = _sizeOfItem; //even though we clone the root, the type must be this type
            clone.setByteOffset(totalByteOffset + byteOffset);
            clone._virtualAddress = null; //byteOffset changed, cloned virtual address is not valid any longer
            //clone._virtualAddress = /*(NativeFunction<RefOrPointer, uint>)((clone) =>*/ InteropUtility.attachValueToHandle(root.GetVirtualAddress() + byteOffset.As<uint>(), clone).As<object>();
            return clone;
        }

        public JsRefOrPointer And(int mask)
        {
            if (mask.As<uint>() == 0xFFFFFFFF)
                return this;
            var root = GetRefWithBackingArrayOrObject(out var totalByteOffset/*, out _*/);
            JsRefOrPointer clone = root.Clone();
            clone._type = _type; //even though we clone the root, the type must be this type
            clone._sizeOfItem = _sizeOfItem; //even though we clone the root, the type must be this type
            clone.setByteOffset(totalByteOffset & mask);
            clone._virtualAddress = null; //byteOffset changed, cloned virtual address is not valid any longer
            return clone;
        }

        public JsRefOrPointer Or(int mask)
        {
            if (mask == 0)
                return this;
            var root = GetRefWithBackingArrayOrObject(out var totalByteOffset/*, out _*/);
            JsRefOrPointer clone = root.Clone();
            clone._type = _type; //even though we clone the root, the type must be this type
            clone._sizeOfItem = _sizeOfItem; //even though we clone the root, the type must be this type
            clone.setByteOffset(totalByteOffset | mask);
            clone._virtualAddress = null; //byteOffset changed, cloned virtual address is not valid any longer
            return clone;
        }

        public JsRefOrPointer Xor(int mask)
        {
            if (mask == 0)
                return this;
            var root = GetRefWithBackingArrayOrObject(out var totalByteOffset/*, out _*/);
            JsRefOrPointer clone = root.Clone();
            clone._type = _type; //even though we clone the root, the type must be this type
            clone._sizeOfItem = _sizeOfItem; //even though we clone the root, the type must be this type
            clone.setByteOffset(totalByteOffset ^ mask);
            clone._virtualAddress = null; //byteOffset changed, cloned virtual address is not valid any longer
            return clone;
        }

        public JsRefOrPointer Add(long offset)
        {
            int iOffset = NetJs.Script.TypeOf(offset).NativeEquals("number") ? offset.As<int>() : NetJs.Script.Write<int>("Number(offset)");
            if (iOffset == 0)
                return this;
            return AddByteOffset(iOffset * _sizeOfItem);
        }


        //public RefOrPointer<T> AddByteOffset(int offset)
        //{
        //    if (offset == 0 && _byteOffset != null)
        //        return this;
        //    var root = GetRefWithBackingArrayOrObject(out var totalByteOffset, out _);
        //    RefOrPointer<T> clone = IsPointer ? new Pointer<T>(root) : new Ref<T>(root);
        //    clone._dataSource = root;
        //    clone._dataSourceType = DataSourceType._parentRef;
        //    clone._byteOffset = totalByteOffset + offset;
        //    clone._sizeOfItem = _sizeOfItem; //No point recomputing this if it is already computedy
        //    clone._type = _type;
        //    clone._getter = null!;
        //    clone._setter = null!;
        //    return clone;
        //}

        //public RefOrPointer<T> Add(long offset)
        //{
        //    if (offset == 0 && _byteOffset != null)
        //        return this;
        //    int iOffset = NetJs.Script.TypeOf(offset).NativeEquals("number") ? offset.As<int>() : NetJs.Script.Write<int>("Number(offset)");
        //    var root = GetRefWithBackingArrayOrObject(out var totalByteOffset, out _);
        //    RefOrPointer<T> clone = IsPointer ? new Pointer<T>(root) : new Ref<T>(root);
        //    clone._dataSource = root;
        //    clone._dataSourceType = DataSourceType._parentRef;
        //    clone._byteOffset = totalByteOffset + iOffset * SizeOfItem;
        //    clone._sizeOfItem = _sizeOfItem; //No point recomputing this if it is already computed
        //    clone._type = _type;
        //    clone._getter = null!;
        //    clone._setter = null!;
        //    return clone;
        //}

        public void Advance(long offset)
        {
            int iOffset = (int)offset;
            setArrayOffset(iOffset);
        }

        public bool Overlaps(JsRefOrPointer? second)
        {
            if (second == null)
                return false;
            if (_dataSource == second._dataSource)
                return true;
            //Subtracting two pointers should point to same memory allocation
            //var array1 = _array;
            //var array2 = second._array;
            //if (array1 is not null || array2 is not null)
            //return ReferenceEquals(array1, array2);
            var root1 = GetRefWithBackingArrayOrObject(out _/*, out _*/);
            var root2 = second.GetRefWithBackingArrayOrObject(out _/*, out _*/);
            return ReferenceEquals(root1, root2) || root1._dataSource == root2._dataSource;
            //var parent1 = _parentRef;
            //var parent2 = second._parentRef;
            //if (parent1 is not null && parent2 is not null)
            //    return parent1.Overlaps(parent2);
            //return ReferenceEquals(parent1, parent2);
        }

        public long Subtract(JsRefOrPointer second, bool byteOffset = false)
        {
            if (this == second)
                return 0;
            //Subtracting two pointers should point to same memory allocation
            Debug.Assert(Overlaps(second), "Reference/Pointer must overlap before comparing them");
            if (byteOffset)
            {
                return (_byteOffset ?? 0) - (second._byteOffset ?? 0);
            }
            return ((_byteOffset ?? 0) - (second._byteOffset ?? 0)) / _sizeOfItem;
        }

        //public static implicit operator T(Ref<T> reference)
        //{
        //    return reference.Value;
        //}

        //public static implicit operator =(Ref<T> reference, T value)
        //{
        //    return reference.Value;
        //}

        public override string? ToString()
        {
            return Value?.ToString() ?? base.ToString();
        }


        //[NetJs.Template("{0}")]
        //[NetJs.Unbox(true)]
        //public static extern unsafe ref T As<T>(void* obj);

        //[NetJs.Template("{0}")]
        //public static extern unsafe ref T FromPointer(void* pointer);

        //[NetJs.Template("{0}")]
        //public static extern unsafe T* ToPointer(ref T valueRef);

        ///// <summary>
        ///// We already ascetain that size if from and to are the same, just check if safe to cast their bits
        ///// </summary>
        ///// <param name="tfrom"></param>
        ///// <param name="tto"></param>
        ///// <returns></returns>
        //protected static bool BitsIsDirectlyConvertible(Type tfrom, Type tto)
        //{
        //    var tFrom = tfrom.As<RuntimeType>()._prototype!.KnownType;
        //    var tTo = tto.As<RuntimeType>()._prototype!.KnownType;
        //    if (tFrom.IsNumeric() && tTo.IsNumeric())
        //        return true;
        //    return false;
        //}

        //Minimize GC pressure with caching of refs from a ref;
        internal SimpleDictionary<JsRefOrPointer>? _castCache;
        public JsRefOrPointer? Cast(Type TTo)
        {
            var toType = TTo.As<RuntimeType>()._prototype;
            var fromType = _type.As<RuntimeType>()._prototype;
            if (fromType == toType)
                return this;
            var toCacheKey = toType.TypeHandle;
            var fromCacheKey = fromType.TypeHandle;
            if (_castCache != null)
            {
                var val = _castCache[toCacheKey.As<int>()];
                if (NetJs.Script.IsDefined(val))
                    return val;
            }
            JsRefOrPointer AddToCache(JsRefOrPointer result)
            {
                _castCache ??= new();
                _castCache[toCacheKey.As<int>()] = result;
                result._castCache ??= new();
                result._castCache[fromCacheKey.As<int>()] = this;
                return result;
            }
            var toSize = Marshal.CalculateSizeOf(TTo.As<RuntimeType>());
            var fromSize = _sizeOfItem;
            //var thisIsPointer = fromModel.Name.NativeStartsWith(nameof(Pointer<>));

            //If both are numeric type, create a new TTo ref such that it can read from the TFrom ref
            bool castingNumericToNumeric = toType.KnownType.IsNumeric() && fromType.KnownType.IsNumeric();
            if (castingNumericToNumeric)
            {
                var root = GetRefWithBackingArrayOrObject(out var byteOffset/*, out var arrayOffset*/);
                if (byteOffset < 0)
                    byteOffset = 0;
                if (_isPointer)
                    return AddToCache(new JsPointer(this, TTo));
                else
                    return AddToCache(new JsRef(this, TTo));
            }

            //Casting a struct pointer to a numeric pointer ((byte*)&guid) should return a reference to the backing fields array of the struct
            if (_object.As<object>() != null &&
                fromType.Flags.TypeHasFlag(TypeFlagsModel.IsValueType | TypeFlagsModel.IsPureStruct) &&
                toType.KnownType.IsNumeric())
            {
                return AddToCache(_object!.GetFieldRefOrPointer(TTo, 0, _isPointer));
            }

            //If we are casting a struct to a struct, non primitive
            //OR
            //If we are tring to cast a numeric array to a structlayout object,
            //allow it by pulling the provided array into the backing field array of the target type
            bool castingPureStructToStruct =
                toType.Flags.TypeHasFlag(TypeFlagsModel.IsValueType | TypeFlagsModel.IsPureStruct) &&
                fromType.Flags.TypeHasFlag(TypeFlagsModel.IsValueType | TypeFlagsModel.IsPureStruct) &&
                !toType.KnownType.IsPrimitive() &&
                !fromType.KnownType.IsPrimitive();

            if (castingPureStructToStruct)
            {
                var root = GetRefWithBackingArrayOrObject(out int byteOffset/*, out int arrayOffset*/);
                if (root._object != null)
                {
                    var sourceStruct = root._object;
                    var dstStruct = toType.New(false);
                    dstStruct._fields = sourceStruct.fieldsAsDataView.Offset(byteOffset, toSize);
                    return AddToCache(RuntimeHelpers.CreateObjectReference(TTo, (i) =>
                    {
                        return dstStruct;
                    }, (value, i) =>
                    {
                        var valueBits = value!.fieldsAsDataView;
                        dstStruct.fieldsAsDataView.CopyFrom(valueBits);
                        //dstStruct = value;
                    }));
                }
                else
                {
                    var sourceStructs = root._array;
                    var bits = sourceStructs!.map(s => s.fieldsAsDataView._array);
                    var combinedArray = JSProxy.Create<Array>(new ArrayCombinerProxyHandler(bits, 0, -1));
                    var combinedBits = new BitCasterView(combinedArray, byteOffset);
                    var dstStruct = toType.New(false);
                    dstStruct._fields = combinedBits;
                    return AddToCache(RuntimeHelpers.CreateObjectReference(TTo, (i) =>
                    {
                        return dstStruct;
                    }, (value, i) =>
                    {
                        var valueBits = value!.fieldsAsDataView;
                        dstStruct.fieldsAsDataView.CopyFrom(valueBits);
                        //dstStruct = value;
                    }));
                }
            }
            bool castingNumericToPureStruct =
                toType.Flags.TypeHasFlag(TypeFlagsModel.IsValueType | TypeFlagsModel.IsPureStruct) &&
                !toType.KnownType.IsNumeric() &&
                fromType.KnownType.IsNumeric();
            if (castingNumericToPureStruct)
            {
                var root = GetRefWithBackingArrayOrObject(out int byteOffset/*, out int arrayOffset*/);
                var arr = root._array ?? NetJs.Script.CreateArrayFromValues(root._object);
                var dstStruct = toType.New(false);
                var bits = new BitCasterView(arr, byteOffset, -1, _type);
                dstStruct._fields = bits;
                if (root._array == null) //we are using numeric object
                {
                    if (_setter != null)
                    {
                        bits.OnWrite += (s, e) =>
                        {
                            //update the stack based value on bits changed
                            var newValue = bits.read(_type, 0);
                            //_dataSource = newValue;
                            _setter(newValue, null);
                        };
                    }
                }
                return AddToCache(RuntimeHelpers.CreateObjectReference(TTo, (i) =>
                {
                    return dstStruct;
                }, (value, i) =>
                {
                    var valueBits = value!.fieldsAsDataView;
                    dstStruct.fieldsAsDataView.CopyFrom(valueBits);
                    //dstStruct = value;
                }));
            }
            bool castingPureStructToNumeric =
                fromType.Flags.TypeHasFlag(TypeFlagsModel.IsValueType | TypeFlagsModel.IsPureStruct) &&
                !fromType.KnownType.IsNumeric() &&
                toType.KnownType.IsNumeric();
            if (castingPureStructToNumeric)
            {
                var root = GetRefWithBackingArrayOrObject(out int byteOffset/*, out int arrayOffset*/);
                var sourceStruct = root._object ?? throw null!;
                return AddToCache(RuntimeHelpers.CreateObjectReference(TTo, (i) =>
                {
                    return sourceStruct.fieldsAsDataView.read(TTo, byteOffset + (i ?? 0) * toSize);
                }, (value, i) =>
                {
                    sourceStruct.fieldsAsDataView.write(value, byteOffset + (i ?? 0) * toSize);
                }));
            }
            return null;
        }

        public JsRefOrPointer? Cast<TTo>()
        {
            return Cast(typeof(TTo));
        }
    }

    public class JsRef : JsRefOrPointer
    {
        internal JsRef(JsRefOrPointer parent, Type type) : base(parent, type)
        {
            _isPointer = false;
        }
        internal JsRef(NativeFunction<int?, object> getter, NativeAction<object, int?> setter, Type type) : base(getter, setter, type)
        {
            _isPointer = false;
        }

        [Name(NetJs.Constants.IsTypeName)]
        public static bool Is(object? value, NativeAction<JsRef> result)
        {
            if (value == null)
                return false;
            var ps = Object.GetOwnPropertyNames(value);
            unchecked
            {
                //Haadle simple inline ref created by transpiler, not a real ref or pointer object, just has a property named Constants.RefValueName to hold the value
                if (ps.Length == 1 && ps[0] == NetJs.Constants.RefValueName)
                {
                    var val = NetJs.Script.Write<object>($"value.{NetJs.Constants.RefValueName}");
                    return val == null;// || val is T;
                }
            }
            if (NetJs.Script.TypeOf(value).NativeEquals("number"))
            {
                // Reference to fake non-null pointer. Such a reference can be used
                // for pinning but must never be dereferenced. This is useful for interop with methods that do not accept null pointers for zero-sized buffers.
                ref object t = ref Unsafe.NullRef<object>();
                result(NetJs.Script.Write<JsRef>("t"));
                return value.As<int>() == 0 || value.As<int>() == 1;
            }
            return false;
        }
    }

    public class JsPointer : JsRefOrPointer
    {
        internal JsPointer(JsRefOrPointer parent, Type type) : base(parent, type)
        {
            _isPointer = true;
        }

        internal JsPointer(NativeFunction<int?, object> getter, NativeAction<object, int?> setter, Type type) : base(getter, setter, type)
        {
            _isPointer = true;
        }

        [Name(NetJs.Constants.IsTypeName)]
        public static bool Is(object? value, NativeAction<JsRefOrPointer?> result)
        {
            if (value == null)
                return false;
            var ps = Object.GetOwnPropertyNames(value);
            unchecked
            {
                //Haadle simple inline ref created by transpiler, not a real ref or pointer object, just has a property named Constants.RefValueName to hold the value
                if (ps.Length == 1 && ps[0] == NetJs.Constants.RefValueName)
                {
                    var val = NetJs.Script.Write<object>($"value.{NetJs.Constants.RefValueName}");
                    return val == null;// || val is T;
                }
            }
            if (NetJs.Script.TypeOf(value).NativeEquals("number"))
            {
                if (value.As<int>() == 0 || value.As<int>() == 1)
                {
                    if (value.As<int>() == 0)
                        result(null);
                    else
                    {
                        result(JsRefOrPointer._pinnedPointer.As<JsRefOrPointer>());
                    }
                    return true;
                }
            }
            return false;
        }
    }
    public class JsPointer<T> : JsPointer
    {
        internal JsPointer(JsRefOrPointer parent, Type type) : base(parent, type)
        {
        }

        internal JsPointer(NativeFunction<int?, object> getter, NativeAction<object, int?> setter, Type type) : base(getter, setter, type)
        {
        }

        [Name(NetJs.Constants.IsTypeName)]
        public static new bool Is(object? value, NativeAction<JsRefOrPointer?> result)
        {
            if (NetJs.Script.TypeOf(value).NativeEquals("number"))
            {
                if (typeof(T).As<RuntimeType>()._prototype.KnownType == KnownTypeHandle.SystemVoid)
                    return true;
            }
            if (value is JsRefOrPointer rref)
            {
                var newReff = rref.Cast<T>();
                if (newReff != null)
                {
                    result(newReff.As<JsPointer>());
                }
                return true;
            }
            if (Array<T>.Is(value))
            {
                result(RuntimeHelpers.CreateArrayReference(typeof(T), value.As<Array>(), createRef: false));
                return true;
            }
            return JsPointer.Is(value, result);
        }
    }

    public class JsRef<T> : JsRef
    {
        internal JsRef(JsRefOrPointer parent, Type type) : base(parent, type)
        {
        }

        internal JsRef(NativeFunction<int?, object> getter, NativeAction<object, int?> setter, Type type) : base(getter, setter, type)
        {
        }

        [Name(NetJs.Constants.IsTypeName)]
        public static new bool Is(object? value, NativeAction<JsRef> result)
        {
            if (value is JsRefOrPointer rref)
            {
                var newReff = rref.Cast<T>();
                if (newReff != null)
                {
                    result(newReff.As<JsRef>());
                }
                return true;
            }
            return JsRef.Is(value, result);
        }
    }
}
