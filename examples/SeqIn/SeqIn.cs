// SeqIn: prints what comes to its InPorts (the port names and types of
// OpenRTM-aist's SeqIn example).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenRTM;

namespace Examples
{
    public sealed class SeqIn : DataFlowComponentBase
    {
        public static readonly Dictionary<string, string> Spec = new()
        {
            ["implementation_id"] = "SeqIn",
            ["type_name"] = "SeqIn",
            ["description"] = "Sequence InPort component",
            ["version"] = "2.0.0",
            ["vendor"] = "rustorb",
            ["category"] = "example",
            ["activity_type"] = "PERIODIC",
            ["kind"] = "DataFlowComponent",
            ["max_instance"] = "10",
            ["language"] = "C#",
            ["lang_type"] = "compile",
        };

        // name -> (has new data, print one value)
        private readonly List<(string Name, Func<bool> IsNew, Func<string?> Read)> ports = new();

        /// <summary>Whether every port has unread data.</summary>
        public bool AllNew => ports.All(p => p.IsNew());

        public override ReturnCode OnInitialize()
        {
            Add<RTC.TimedOctet>("Octet", v => F(v.data));
            Add<RTC.TimedShort>("Short", v => F(v.data));
            Add<RTC.TimedLong>("Long", v => F(v.data));
            Add<RTC.TimedFloat>("Float", v => F(v.data));
            Add<RTC.TimedDouble>("Double", v => F(v.data));
            Add<RTC.TimedOctetSeq>("OctetSeq", v => L(v.data.Select(x => F(x))));
            Add<RTC.TimedShortSeq>("ShortSeq", v => L(v.data.Select(x => F(x))));
            Add<RTC.TimedLongSeq>("LongSeq", v => L(v.data.Select(x => F(x))));
            Add<RTC.TimedFloatSeq>("FloatSeq", v => L(v.data.Select(x => F(x))));
            Add<RTC.TimedDoubleSeq>("DoubleSeq", v => L(v.data.Select(x => F(x))));
            return ReturnCode.RtcOk;
        }

        public override ReturnCode OnExecute(int ecId)
        {
            bool got = false;
            foreach (var (name, isNew, read) in ports)
            {
                if (!isNew())
                {
                    continue;
                }
                string? text = read();
                if (text != null)
                {
                    Console.WriteLine($"{name,-10} {text}");
                    got = true;
                }
            }
            if (got)
            {
                Console.WriteLine();
            }
            return ReturnCode.RtcOk;
        }

        private void Add<T>(string name, Func<T, string> show) where T : class
        {
            InPort<T> port = AddInPort<T>(name);
            ports.Add((name, () => port.IsNew, () => port.TryRead(out T v) ? show(v) : null));
        }

        private static string F(IFormattable v) => v.ToString(null, CultureInfo.InvariantCulture);

        private static string L(IEnumerable<string> items) => "[" + string.Join(", ", items) + "]";
    }
}
