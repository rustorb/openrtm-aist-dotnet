// MyServiceProvider: provides SimpleService::MyService on its service port
// "MyService", as OpenRTM-aist's MyServiceProvider example.

using System;
using System.Collections.Generic;
using System.Globalization;
using Omg.Types;
using OpenRTM;

namespace Examples
{
    /// <summary>The implementation of the service (any class with the
    /// operations of IMyServiceOperations; a MyServicePOA subclass works
    /// too).</summary>
    public sealed class MyServiceImpl : SimpleService.IMyServiceOperations
    {
        private readonly object gate = new();
        private readonly Sequence<string> echoList = new();
        private readonly Sequence<float> valueList = new();
        private float value;

        public string echo(string msg)
        {
            lock (gate)
            {
                echoList.Add(msg);
            }
            Console.WriteLine("MyService::echo() was called.");
            Console.WriteLine($"Message: {msg}");
            return msg;
        }

        public ISequence<string> get_echo_history()
        {
            Console.WriteLine("MyService::get_echo_history() was called.");
            lock (gate)
            {
                return new Sequence<string>(echoList);
            }
        }

        public void set_value(float v)
        {
            lock (gate)
            {
                value = v;
                valueList.Add(v);
            }
            Console.WriteLine("MyService::set_value() was called.");
            Console.WriteLine($"Current value: {v.ToString(CultureInfo.InvariantCulture)}");
        }

        public float get_value()
        {
            Console.WriteLine("MyService::get_value() was called.");
            lock (gate)
            {
                return value;
            }
        }

        public ISequence<float> get_value_history()
        {
            Console.WriteLine("MyService::get_value_history() was called.");
            lock (gate)
            {
                return new Sequence<float>(valueList);
            }
        }
    }

    public sealed class MyServiceProvider : DataFlowComponentBase
    {
        public static readonly Dictionary<string, string> Spec = new()
        {
            ["implementation_id"] = "MyServiceProvider",
            ["type_name"] = "MyServiceProvider",
            ["description"] = "MyService Provider Sample component",
            ["version"] = "2.0.0",
            ["vendor"] = "rustorb",
            ["category"] = "example",
            ["activity_type"] = "PERIODIC",
            ["kind"] = "DataFlowComponent",
            ["max_instance"] = "1",
            ["language"] = "C#",
            ["lang_type"] = "compile",
        };

        private readonly MyServiceImpl service = new();

        public override ReturnCode OnInitialize()
        {
            CorbaPort port = AddCorbaPort("MyService");
            port.RegisterProvider<SimpleService.IMyServiceOperations>("myservice", "SimpleService::MyService", service);
            return ReturnCode.RtcOk;
        }
    }
}
