// MyServiceConsumer: calls SimpleService::MyService through its service port
// "MyService" with commands from the console, as OpenRTM-aist's
// MyServiceConsumer example.

using System;
using System.Collections.Generic;
using System.Globalization;
using OpenRTM;

namespace Examples
{
    public sealed class MyServiceConsumer : DataFlowComponentBase
    {
        public static readonly Dictionary<string, string> Spec = new()
        {
            ["implementation_id"] = "MyServiceConsumer",
            ["type_name"] = "MyServiceConsumer",
            ["description"] = "MyService Consumer Sample component",
            ["version"] = "2.0.0",
            ["vendor"] = "rustorb",
            ["category"] = "example",
            ["activity_type"] = "PERIODIC",
            ["kind"] = "DataFlowComponent",
            ["max_instance"] = "1",
            ["language"] = "C#",
            ["lang_type"] = "compile",
        };

        private const string Usage =
            "Command list:\n" +
            " echo [msg]       : echo message.\n" +
            " set_value [value]: set value.\n" +
            " get_value        : get current value.\n" +
            " get_echo_history : get input messsage history.\n" +
            " get_value_history: get input value history.\n";

        private CorbaConsumer<SimpleService.IMyServiceOperations> myservice = null!;

        public override ReturnCode OnInitialize()
        {
            CorbaPort port = AddCorbaPort("MyService");
            myservice = port.RegisterConsumer<SimpleService.IMyServiceOperations>("myservice", "SimpleService::MyService");
            return ReturnCode.RtcOk;
        }

        public override ReturnCode OnExecute(int ecId)
        {
            Console.Write($"\n{Usage}\n> ");
            string? line = Console.ReadLine();
            if (line == null)
            {
                return ReturnCode.RtcOk;
            }
            string[] words = line.Trim().Split(' ', 2);
            string arg = words.Length > 1 ? words[1] : "";
            try
            {
                switch (words[0])
                {
                    case "echo":
                        Console.WriteLine($"echo() finished: {myservice.Ptr.echo(arg)}");
                        break;
                    case "set_value":
                        float.TryParse(arg, NumberStyles.Float, CultureInfo.InvariantCulture, out float v);
                        myservice.Ptr.set_value(v);
                        Console.WriteLine($"Set remote value: {arg}");
                        break;
                    case "get_value":
                        Console.WriteLine($"Current remote value: {myservice.Ptr.get_value().ToString(CultureInfo.InvariantCulture)}");
                        break;
                    case "get_echo_history":
                        foreach (string m in myservice.Ptr.get_echo_history())
                        {
                            Console.WriteLine(m);
                        }
                        break;
                    case "get_value_history":
                        foreach (float x in myservice.Ptr.get_value_history())
                        {
                            Console.WriteLine(x.ToString(CultureInfo.InvariantCulture));
                        }
                        break;
                    case "":
                        break;
                    default:
                        Console.WriteLine("Invalid command or argument(s).");
                        break;
                }
            }
            catch (NotConnectedException)
            {
                Console.WriteLine("No service connected.");
            }
            catch (Corba.SystemException e)
            {
                Console.WriteLine($"The call failed: {e.GetType().Name}");
            }
            return ReturnCode.RtcOk;
        }
    }
}
