// ConsoleIn: reads numbers from the console and writes them to its OutPort
// "out" (RTC.TimedLong), as OpenRTM-aist's ConsoleIn example.

using System;
using System.Collections.Generic;
using OpenRTM;

namespace Examples
{
    public sealed class ConsoleIn : DataFlowComponentBase
    {
        public static readonly Dictionary<string, string> Spec = new()
        {
            ["implementation_id"] = "ConsoleIn",
            ["type_name"] = "ConsoleIn",
            ["description"] = "Console input component",
            ["version"] = "2.0.0",
            ["vendor"] = "rustorb",
            ["category"] = "example",
            ["activity_type"] = "PERIODIC",
            ["kind"] = "DataFlowComponent",
            ["max_instance"] = "1",
            ["language"] = "C#",
            ["lang_type"] = "compile",
        };

        private OutPort<RTC.TimedLong> output = null!;

        public override ReturnCode OnInitialize()
        {
            output = AddOutPort<RTC.TimedLong>("out");
            return ReturnCode.RtcOk;
        }

        public override ReturnCode OnExecute(int ecId)
        {
            Console.Write("Please input number: ");
            string? line = Console.ReadLine();
            if (line == null)
            {
                return ReturnCode.RtcOk;
            }
            if (!int.TryParse(line.Trim(), out int value))
            {
                Console.WriteLine($"Not a number: {line.Trim()}");
                return ReturnCode.RtcOk;
            }
            Console.WriteLine($"Sending to subscriber: {value}");
            output.Write(new RTC.TimedLong(RtcTime.Now(), value));
            return ReturnCode.RtcOk;
        }
    }
}
