using System;
using System.Collections.Generic;
using System.Text;

namespace NetJs.Translator
{
    public class PackageDependencyModel
    {
        public string Name { get; set; } = string.Empty;
        public string? Version { get; set; }
    }
    public class PackageModel
    {
        public IEnumerable<PackageDependencyModel>? Dependencies { get; set; }
    }
}
