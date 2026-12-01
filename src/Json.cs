using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;

namespace Cirak
{
    /// <summary>JSON ve gevşek tip dönüşümleri (.NET Framework'ün kendi JavaScriptSerializer'ı; ek DLL yok).</summary>
    public static class J
    {
        static readonly JavaScriptSerializer S = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 200 };

        public static string Ser(object value) => S.Serialize(value);

        public static Dictionary<string, object> Obj(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new Dictionary<string, object>();
            try
            {
                return S.DeserializeObject(json) as Dictionary<string, object> ?? new Dictionary<string, object>();
            }
            catch
            {
                return new Dictionary<string, object>();
            }
        }

        public static Dictionary<string, object> D(object v) => v as Dictionary<string, object> ?? new Dictionary<string, object>();

        public static object Get(Dictionary<string, object> d, string key) => d != null && d.TryGetValue(key, out var v) ? v : null;

        public static List<object> List(object v)
        {
            var list = new List<object>();
            if (v is string || v == null) return list;
            if (v is IEnumerable e) foreach (var x in e) list.Add(x);
            return list;
        }

        public static string Str(object v)
        {
            if (v == null || v is DBNull) return "";
            if (v is IFormattable f) return f.ToString(null, CultureInfo.InvariantCulture);
            return v.ToString();
        }

        public static int Int(object v)
        {
            if (v == null || v is DBNull) return 0;
            switch (v)
            {
                case int i: return i;
                case long l: return (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, l));
                case short s: return s;
                case byte b: return b;
                case decimal m: return (int)Math.Truncate(m);
                case double d: return double.IsNaN(d) ? 0 : (int)Math.Truncate(d);
                case bool bo: return bo ? 1 : 0;
            }
            var t = Str(v).Trim();
            if (int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) return n;
            if (double.TryParse(t.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var dd)) return (int)Math.Truncate(dd);
            return 0;
        }

        /// <summary>Para: 2 haneye yuvarlanmış double (JSON'da "275" ya da "12.5" olarak yazılır).</summary>
        public static double Money(object v, bool signed = false)
        {
            if (v == null || v is DBNull) return 0;
            double d;
            switch (v)
            {
                case decimal m: d = (double)m; break;
                case double x: d = x; break;
                case float f: d = f; break;
                case int i: d = i; break;
                case long l: d = l; break;
                default:
                    double.TryParse(Str(v).Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out d);
                    break;
            }
            if (double.IsNaN(d) || double.IsInfinity(d) || (!signed && d < 0)) return 0;
            return Math.Round(d, 2, MidpointRounding.AwayFromZero);
        }

        public static bool Bool(object v)
        {
            if (v is bool b) return b;
            var s = Str(v).Trim();
            return s == "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase);
        }
    }
}
