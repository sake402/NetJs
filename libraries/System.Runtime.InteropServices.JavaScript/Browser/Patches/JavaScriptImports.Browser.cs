using System;
using System.Collections.Generic;
using System.Text;

namespace System.Runtime.InteropServices.JavaScript
{
    internal static unsafe partial class JavaScriptImports
    {
        [NetJs.NoJSImport]
        //[NetJs.MemberReplace(nameof(HasProperty))]
        [NetJs.Template("{propertyName} in {self}")]
        public static partial bool HasProperty(JSObject self, string propertyName) { return false; }
        [NetJs.NoJSImport]
        //[NetJs.MemberReplace(nameof(GetTypeOfProperty))]
        [NetJs.Template("typeof {self}[{propertyName}]")]
        public static partial string GetTypeOfProperty(JSObject self, string propertyName) { return ""; }
        [NetJs.NoJSImport]
        //[NetJs.MemberReplace(nameof(GetPropertyAsBoolean))]
        [NetJs.Template("{self}[{propertyName}]")]
        public static partial bool GetPropertyAsBoolean(JSObject self, string propertyName) { return false; }
        [NetJs.NoJSImport]
        //[NetJs.MemberReplace(nameof(GetPropertyAsInt32))]
        [NetJs.Template("{self}[{propertyName}]")]
        public static partial int GetPropertyAsInt32(JSObject self, string propertyName) { return 0; }
        [NetJs.NoJSImport]
        //[NetJs.MemberReplace(nameof(GetPropertyAsDouble))]
        [NetJs.Template("{self}[{propertyName}]")]
        public static partial double GetPropertyAsDouble(JSObject self, string propertyName) { return 0; }
        [NetJs.NoJSImport]
        //[NetJs.MemberReplace(nameof(GetPropertyAsString))]
        [NetJs.Template("{self}[{propertyName}]")]
        public static partial string GetPropertyAsString(JSObject self, string propertyName) { return ""; }
        [NetJs.NoJSImport]
        //[NetJs.MemberReplace(nameof(GetPropertyAsJSObject))]
        [NetJs.Template("{self}[{propertyName}]")]
        public static partial JSObject GetPropertyAsJSObject(JSObject self, string propertyName) { return null; }
        [NetJs.NoJSImport]
        //[NetJs.MemberReplace(nameof(GetPropertyAsByteArray))]
        [NetJs.Template("{self}[{propertyName}]")]
        public static partial byte[] GetPropertyAsByteArray(JSObject self, string propertyName) { return null; }

        [NetJs.NoJSImport]
        //[NetJs.MemberReplace(nameof(SetPropertyBool))]
        [NetJs.Template("{self}[{propertyName}] = {value}")]
        public static partial void SetPropertyBool(JSObject self, string propertyName, bool value) { }
        [NetJs.NoJSImport]
        //[NetJs.MemberReplace(nameof(SetPropertyInt))]
        [NetJs.Template("{self}[{propertyName}] = {value}")]
        public static partial void SetPropertyInt(JSObject self, string propertyName, int value) { }
        [NetJs.NoJSImport]
        //[NetJs.MemberReplace(nameof(SetPropertyDouble))]
        [NetJs.Template("{self}[{propertyName}] = {value}")]
        public static partial void SetPropertyDouble(JSObject self, string propertyName, double value) { }
        [NetJs.NoJSImport]
        //[NetJs.MemberReplace(nameof(SetPropertyString))]
        [NetJs.Template("{self}[{propertyName}] = {value}")]
        public static partial void SetPropertyString(JSObject self, string propertyName, string value) { }
        [NetJs.NoJSImport]
        //[NetJs.MemberReplace(nameof(SetPropertyJSObject))]
        [NetJs.Template("{self}[{propertyName}] = {value}")]
        public static partial void SetPropertyJSObject(JSObject self, string propertyName, JSObject value) { }
        [NetJs.NoJSImport]
        //[NetJs.MemberReplace(nameof(SetPropertyBytes))]
        [NetJs.Template("{self}[{propertyName}] = {value}")]
        public static partial void SetPropertyBytes(JSObject self, string propertyName, byte[] value) { }

        [NetJs.NoJSImport]
        //[NetJs.MemberReplace(nameof(GetGlobalThis))]
        [NetJs.Template("globalThis")]
        public static partial JSObject GetGlobalThis() { return null; }
        [NetJs.NoJSImport]
        //[NetJs.MemberReplace(nameof(GetDotnetInstance))]
        [NetJs.Template("{}")]
        public static partial JSObject GetDotnetInstance() { return null; }
        [NetJs.NoJSImport]
        //[NetJs.MemberReplace(nameof(DynamicImport))]
        [NetJs.Template("{}")]
        public static partial System.Threading.Tasks.Task<JSObject> DynamicImport(string moduleName, string moduleUrl) { return null; }

        [NetJs.NoJSImport]
        //[NetJs.MemberReplace(nameof(BindCSFunction))]
        [NetJs.Template("")]
        public static partial void BindCSFunction(IntPtr monoMethod, string assemblyName, string namespaceName, string shortClassName, string methodName, int signatureHash, IntPtr signature) { }

#if DEBUG
        [NetJs.NoJSImport]
        //[NetJs.MemberReplace("Log")]
        [NetJs.Template("globalThis.console.log")]
        public static partial void Log(string message) { }
#endif
    }
}
