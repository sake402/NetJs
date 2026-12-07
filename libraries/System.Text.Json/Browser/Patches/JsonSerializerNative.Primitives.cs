using NetJs;
using System;
using System.Globalization;

namespace System.Text.Json
{
    public static partial class JsonSerializerNative
    {
        public static bool UseNative { get; set; } = AppContext.TryGetSwitch("System.Text.Json.JsonSerializer.UseNative", out var useNative) && useNative;

        [NetJs.Template("JSON.stringify({0})")]
        public extern static string SerializeImpl(object? value);

        [NetJs.Template("JSON.parse({0})")]
        public extern static object? DeserializeImpl(string value);

        private static object TryBox(Type underlyingType, Type valueType, object value)
        {
            var valueTypePrototype = valueType.GetPrototype();
            var underlyingTypePrototype = underlyingType.GetPrototype();
            if (underlyingTypePrototype.KnownType == KnownTypeHandle.SystemObject &&
                valueTypePrototype.Flags.TypeHasFlag(TypeFlagsModel.IsValueType | TypeFlagsModel.IsJsPrimitive))
            {
                return NetJs.Script.Box(value, valueTypePrototype);
            }
            return value;
        }

        private static object ParseDateOnly(string s)
        {
            int i4 = 4;
            int i7 = 7;
            if (s.Length >= 10 && s[i4] == '-' && s[i7] == '-')
            {
                int year = int.Parse(s.NativeSubstring(0, 4));
                int month = int.Parse(s.NativeSubstring(5, 2));
                int day = int.Parse(s.NativeSubstring(8, 2));
                return new DateOnly(year, month, day).As<object>();
            }

            double ms = Script.Write<double>("Date.parse({0})", s);
            if (!Script.IsNaN(ms))
            {
                var dt = Script.Write<object>("new Date({0})", ms);
                int year = Script.Write<int>("{0}.getFullYear()", dt);
                int month = Script.Write<int>("{0}.getMonth() + 1", dt);
                int day = Script.Write<int>("{0}.getDate()", dt);
                return new DateOnly(year, month, day).As<object>();
            }

            return DateOnly.Parse(s, CultureInfo.InvariantCulture).As<object>();
        }

        private static object ParseDateTime(string s)
        {
            double ms = Script.Write<double>("Date.parse({0})", s);
            if (!Script.IsNaN(ms))
            {
                long ticks = 621355968000000000L + ((long)ms * 10000L);
                bool isUtc = s.NativeEndsWith("Z") || s.NativeEndsWith("z");
                return new DateTime(ticks, isUtc ? DateTimeKind.Utc : DateTimeKind.Local).As<object>();
            }
            return DateTime.Parse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).As<object>();
        }

        private static object ParseDateTimeOffset(string s)
        {
            double ms = Script.Write<double>("Date.parse({0})", s);
            if (!Script.IsNaN(ms))
            {
                long ticks = 621355968000000000L + ((long)ms * 10000L);
                return new DateTimeOffset(ticks, TimeSpan.Zero).As<object>();
            }
            return DateTimeOffset.Parse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).As<object>();
        }
    }
}
