// SeqOut: writes random values of each basic type and sequences of them to
// its OutPorts (the port names and types of OpenRTM-aist's SeqOut example).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Omg.Types;
using OpenRTM;

namespace Examples
{
    public sealed class SeqOut : DataFlowComponentBase
    {
        public static readonly Dictionary<string, string> Spec = new()
        {
            ["implementation_id"] = "SeqOut",
            ["type_name"] = "SeqOut",
            ["description"] = "Sequence OutPort component",
            ["version"] = "2.0.0",
            ["vendor"] = "rustorb",
            ["category"] = "example",
            ["activity_type"] = "PERIODIC",
            ["kind"] = "DataFlowComponent",
            ["max_instance"] = "10",
            ["language"] = "C#",
            ["lang_type"] = "compile",
        };

        /// <summary>The port names, in the order they are printed.</summary>
        public static readonly string[] Ports =
        {
            "Octet", "Short", "Long", "Float", "Double", "OctetSeq", "ShortSeq", "LongSeq", "FloatSeq", "DoubleSeq",
        };

        private readonly Random random = new();
        private readonly List<Action> writes = new();

        public override ReturnCode OnInitialize()
        {
            // Octets are letters (A-Z), as in OpenRTM-aist-Python's SeqOut:
            // its SeqIn decodes an octet sequence as UTF-8.
            Add<RTC.TimedOctet, byte>("Octet", () => (byte)random.Next('A', 'Z' + 1), (t, v) => new RTC.TimedOctet(t, v));
            Add<RTC.TimedShort, short>("Short", () => (short)random.Next(short.MinValue, short.MaxValue + 1), (t, v) => new RTC.TimedShort(t, v));
            Add<RTC.TimedLong, int>("Long", () => random.Next(int.MinValue, int.MaxValue), (t, v) => new RTC.TimedLong(t, v));
            Add<RTC.TimedFloat, float>("Float", () => (float)(random.NextDouble() * 1000), (t, v) => new RTC.TimedFloat(t, v));
            Add<RTC.TimedDouble, double>("Double", () => random.NextDouble() * 1000, (t, v) => new RTC.TimedDouble(t, v));
            AddSeq<RTC.TimedOctetSeq, byte>("OctetSeq", () => (byte)random.Next('A', 'Z' + 1), (t, v) => new RTC.TimedOctetSeq(t, v));
            AddSeq<RTC.TimedShortSeq, short>("ShortSeq", () => (short)random.Next(short.MinValue, short.MaxValue + 1), (t, v) => new RTC.TimedShortSeq(t, v));
            AddSeq<RTC.TimedLongSeq, int>("LongSeq", () => random.Next(int.MinValue, int.MaxValue), (t, v) => new RTC.TimedLongSeq(t, v));
            AddSeq<RTC.TimedFloatSeq, float>("FloatSeq", () => (float)(random.NextDouble() * 1000), (t, v) => new RTC.TimedFloatSeq(t, v));
            AddSeq<RTC.TimedDoubleSeq, double>("DoubleSeq", () => random.NextDouble() * 1000, (t, v) => new RTC.TimedDoubleSeq(t, v));
            return ReturnCode.RtcOk;
        }

        public override ReturnCode OnExecute(int ecId)
        {
            foreach (Action write in writes)
            {
                write();
            }
            Console.WriteLine();
            return ReturnCode.RtcOk;
        }

        private void Add<T, V>(string name, Func<V> make, Func<RTC.Time, V, T> wrap) where V : IFormattable
        {
            OutPort<T> port = AddOutPort<T>(name);
            writes.Add(() =>
            {
                V v = make();
                port.Write(wrap(RtcTime.Now(), v));
                Console.WriteLine($"{name,-10} {Format(v)}");
            });
        }

        private void AddSeq<T, V>(string name, Func<V> make, Func<RTC.Time, ISequence<V>, T> wrap) where V : IFormattable
        {
            OutPort<T> port = AddOutPort<T>(name);
            writes.Add(() =>
            {
                var s = new Sequence<V>(Enumerable.Range(0, 10).Select(_ => make()));
                port.Write(wrap(RtcTime.Now(), s));
                Console.WriteLine($"{name,-10} [{string.Join(", ", s.Select(x => Format(x)))}]");
            });
        }

        internal static string Format(IFormattable v) => v.ToString(null, CultureInfo.InvariantCulture);
    }
}
