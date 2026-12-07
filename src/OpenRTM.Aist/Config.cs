// Configuration parameters cross librtmc as strings; a bound parameter
// takes the .NET type of its default value.
//
// Licensed under MIT OR Apache-2.0.

using System;
using System.Globalization;
using System.Linq;

namespace OpenRTM
{
    /// <summary>What every bound parameter has.</summary>
    public abstract class ParameterBase
    {
        private protected ParameterBase(string name)
        {
            Name = name;
        }

        public string Name { get; }

        /// <summary>false until OpenRTM has given the parameter a
        /// value.</summary>
        public bool HasValue { get; private protected set; }

        internal abstract void Update(string value);
    }

    /// <summary>A bound configuration parameter (RTObject.BindParameter): its
    /// value, converted from OpenRTM's string to T, follows the active
    /// configuration set.</summary>
    public sealed class Parameter<T> : ParameterBase
    {
        private readonly object gate = new();
        private T value;

        internal Parameter(string name, T defaultValue) : base(name)
        {
            value = defaultValue;
            DefaultValue = defaultValue;
        }

        public T DefaultValue { get; }

        /// <summary>The current value.</summary>
        public T Value
        {
            get
            {
                lock (gate)
                {
                    return value;
                }
            }
        }

        public static implicit operator T(Parameter<T> p) => p.Value;

        public override string ToString() => Config.ToParam(Value);

        internal override void Update(string text)
        {
            T v = (T)Config.Convert(text, typeof(T));
            lock (gate)
            {
                value = v;
            }
            HasValue = true;
        }
    }

    internal static class Config
    {
        private static readonly string[] TrueWords = { "true", "yes", "on", "1" };

        internal static string ToParam(object? value) => value switch
        {
            null => "",
            string s => s,
            bool b => b ? "true" : "false",
            Array a => string.Join(",", a.Cast<object?>().Select(ToParam)),
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? "",
        };

        /// <summary>The string as a value of type (FormatException,
        /// OverflowException or ArgumentException when it does not
        /// convert).</summary>
        internal static object Convert(string text, Type type)
        {
            if (type == typeof(string))
            {
                return text;
            }
            if (type.IsArray)
            {
                Type element = type.GetElementType()!;
                string[] items = text.Length == 0 ? Array.Empty<string>() : text.Split(',');
                var a = Array.CreateInstance(element, items.Length);
                for (int i = 0; i < items.Length; i++)
                {
                    a.SetValue(Convert(items[i].Trim(), element), i);
                }
                return a;
            }
            string t = text.Trim();
            if (type == typeof(bool))
            {
                return TrueWords.Contains(t.ToLowerInvariant());
            }
            if (type.IsEnum)
            {
                return Enum.Parse(type, t, ignoreCase: true);
            }
            Type? nullable = Nullable.GetUnderlyingType(type);
            if (nullable != null)
            {
                return t.Length == 0 ? null! : Convert(t, nullable);
            }
            return System.Convert.ChangeType(t, type, CultureInfo.InvariantCulture);
        }
    }
}
