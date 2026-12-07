// ConsoleOut: prints what comes to its InPort "in" (RTC.TimedLong), as
// OpenRTM-aist's ConsoleOut example. The configuration parameter "prefix"
// starts each line.

using System;
using System.Collections.Generic;
using OpenRTM;

namespace Examples
{
    public sealed class ConsoleOut : DataFlowComponentBase
    {
        public static readonly Dictionary<string, string> Spec = new()
        {
            ["implementation_id"] = "ConsoleOut",
            ["type_name"] = "ConsoleOut",
            ["description"] = "Console output component",
            ["version"] = "2.0.0",
            ["vendor"] = "rustorb",
            ["category"] = "example",
            ["activity_type"] = "PERIODIC",
            ["kind"] = "DataFlowComponent",
            ["max_instance"] = "1",
            ["language"] = "C#",
            ["lang_type"] = "compile",
            ["conf.default.prefix"] = "Received: ",
        };

        private InPort<RTC.TimedLong> input = null!;
        private Parameter<string> prefix = null!;

        public InPort<RTC.TimedLong> In => input;

        public override ReturnCode OnInitialize()
        {
            input = AddInPort<RTC.TimedLong>("in");
            prefix = BindParameter("prefix", "Received: ");
            return ReturnCode.RtcOk;
        }

        public override ReturnCode OnExecute(int ecId)
        {
            while (input.IsNew)
            {
                RTC.TimedLong? v = input.Read();
                if (v != null)
                {
                    Console.WriteLine($"{prefix.Value}{v.data} (TimeStamp: {v.tm.sec}[s] {v.tm.nsec}[ns])");
                }
            }
            return ReturnCode.RtcOk;
        }
    }
}
