using NetJs;
using System;
using System.Collections.Generic;
using System.Text;

namespace Window
{
    [NetJs.External]
    public class Set<T>
    {
        public extern Set();
        public extern bool has(T key);
        public extern void add(T key);
        public extern void delete(T key);
    }
}
