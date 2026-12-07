using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection.Emit;
using System.Text;

[NetJs.Reflectable(false)]
//[NetJs.IgnoreGeneric]
class IEnumerableIterator<T> : IGenerator<T>
    where T : allows ref struct
{
    IEnumerator enumerator;
    bool boxing;
    readonly GeneratorIteratorResult result = new GeneratorIteratorResult();
    public IEnumerableIterator(IEnumerable enumerable, bool boxing)
    {
        this.enumerator = boxing ? enumerable.GetEnumerator() : enumerable.As<IEnumerable<T>>().GetEnumerator();
        this.boxing = boxing;
    }

    bool alreadyDone;
    public IGeneratorIteratorResult<T> Next()
    {
        if (alreadyDone)
        {
            result.Done = true;
            result.Value = default!;
            return result.As<IGeneratorIteratorResult<T>>();
        }
        if (boxing)
        {
            var nxt = enumerator.MoveNext();
            alreadyDone = !nxt;
            result.Done = alreadyDone;
            result.Value = (nxt ? enumerator.Current : null).As<object>();
            return result.As<IGeneratorIteratorResult<T>>();
        }
        else
        {
            var nxt = enumerator.As<IEnumerator<T>>().MoveNext();
            alreadyDone = !nxt; 
            result.Done = alreadyDone;
            result.Value = (nxt ? enumerator.As<IEnumerator<T>>().Current : default(T))!.As<T, object>();
            return result.As<IGeneratorIteratorResult<T>>();
        }
    }
}

namespace System.Collections
{
    [NetJs.ForcePartial(typeof(IEnumerable))]
    public partial interface IEnumerable_Partial
    {
        [NetJs.Name("[Symbol.iterator]")]
        [NetJs.TrimmerKeep]
        public IGenerator<object?> Iterator()
        {
            if (Array.Is(this, null))
            {
                return NetJs.Script.Write<IGenerator<object?>>("Array.prototype[Symbol.iterator].call(this)"); //Native array iterator will be faster
            }
            return new IEnumerableIterator<object>(this.As<IEnumerable>(), true);
        }
    }
}


namespace System.Collections.Generic
{
    [NetJs.ForcePartial(typeof(IEnumerable<>))]
    public partial interface IEnumerable_Partial<out T>
    {
        [NetJs.Name("[Symbol.iterator]")]
        [NetJs.TrimmerKeep]
        public IGenerator<T?> Iterator()
        {
            if (Array.Is(this, null))
            {
                return NetJs.Script.Write<IGenerator<T?>>("Array.prototype[Symbol.iterator].call(this)"); //Native array iterator will be faster
            }
            return new IEnumerableIterator<T>(this.As<IEnumerable<T>>(), false);
        }
    }
}

//namespace System.Collections.Generic
//{
//    [NetJs.ForcePartial(typeof(IEnumerable<>))]
//    public partial interface IEnumerable_Partial<out T>
//        where T : allows ref struct
//    {
//        [NetJs.Name("[Symbol.iterator]")]
//        public IGenerator<T> Iterator()
//        {
//            return new IEnumerableIterator<T>(this.As<IEnumerable<T>>());
//        }
//    }


//    [NetJs.IgnoreGeneric]
//    class IEnumerableIterator<T> : IGenerator<T>
//        where T : allows ref struct
//    {
//        IEnumerator<T> enumerator;

//        public IEnumerableIterator(IEnumerable<T> enumerator)
//        {
//            this.enumerator = enumerator.GetEnumerator();
//        }

//        bool alreadyDone;
//        public IGeneratorIteratorResult<T> Next()
//        {
//            if (alreadyDone)
//                return new GeneratorIteratorResult<object> { Done = true }.As<IGeneratorIteratorResult<T>>();
//            var nxt = enumerator.MoveNext();
//            alreadyDone = !nxt;
//            var val = enumerator.Current;
//            return new GeneratorIteratorResult<object>
//            {
//                Done = false,
//                Value = val.As<object>()
//            }.As<IGeneratorIteratorResult<T>>();
//        }
//    }
//}