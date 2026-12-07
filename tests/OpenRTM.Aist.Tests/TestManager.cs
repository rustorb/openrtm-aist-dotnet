// The one manager of the test process: every test component is registered
// and the connected ones are created and preconnected when it starts. The
// tests share it, one at a time (the "manager" collection).

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Examples;
using OpenRTM;
using Xunit;

namespace OpenRTM.Tests
{
    [CollectionDefinition("manager", DisableParallelization = true)]
    public sealed class ManagerCollection
    {
    }

    public static class TestManager
    {
        public static readonly string[] Options =
        {
            "-o", "naming.enable:NO",
            "-o", "manager.corba_servant:NO",
            "-o", "manager.shutdown_on_nortcs:NO",
            "-o", "manager.shutdown_auto:NO",
            "-o", "logger.enable:NO",
            "-o", "corba.endpoints:127.0.0.1:",
        };

        private static readonly string[] Preconnect = new[]
        {
            // DataPortTests
            "writer0.out?port=echo0.in",
            "echo0.out?port=reader0.in",
            "writer0.seq?port=reader0.seq&serializer.cdr.endian=big",
            "writer0.str?port=reader0.str&dataflow_type=pull",
            // ServiceTests
            "provider0.calc?port=consumer0.calc",
            // ExampleTests
            "ConsoleIn0.out?port=ConsoleOut0.in",
            "MyServiceProvider0.MyService?port=MyServiceConsumer0.MyService",
        }.Concat(SeqOut.Ports.Select(p => $"SeqOut0.{p}?port=SeqIn0.{p}")).ToArray();

        private static readonly Lazy<Manager> manager = new(Start);
        private static readonly Dictionary<string, RTObject> components = new();

        public static Manager Manager => manager.Value;

        /// <summary>A component created at the start, by its instance
        /// name.</summary>
        public static T Get<T>(string instanceName) where T : RTObject
        {
            _ = manager.Value;
            return (T)components[instanceName];
        }

        private static Manager Start()
        {
            var m = Manager.Init(Options.Concat(new[]
            {
                "-o", "manager.components.preconnect:" + string.Join(",", Preconnect),
                "-o", "exec_cxt.periodic.rate:100",
            }).ToArray());
            m.ModuleInit(mgr =>
            {
                Register<Writer>(mgr, "Writer");
                Register<Echo>(mgr, "Echo");
                Register<Reader>(mgr, "Reader");
                Register<CalcProvider>(mgr, "Provider");
                Register<CalcConsumer>(mgr, "Consumer");
                mgr.RegisterFactory<Counter>(Counter.Spec);
                mgr.RegisterFactory<Faulty>(new Dictionary<string, string> { ["implementation_id"] = "Faulty", ["type_name"] = "Faulty", ["max_instance"] = "10" });
                mgr.RegisterFactory<Unmakeable>(new Dictionary<string, string> { ["implementation_id"] = "Unmakeable", ["type_name"] = "Unmakeable" });
                mgr.RegisterFactory<ConsoleIn>(ConsoleIn.Spec);
                mgr.RegisterFactory<ConsoleOut>(ConsoleOut.Spec);
                mgr.RegisterFactory<SeqIn>(SeqIn.Spec);
                mgr.RegisterFactory<SeqOut>(SeqOut.Spec);
                mgr.RegisterFactory<MyServiceProvider>(MyServiceProvider.Spec);
                mgr.RegisterFactory<MyServiceConsumer>(MyServiceConsumer.Spec);
                foreach (string c in new[] { "Writer?instance_name=writer0", "Echo?instance_name=echo0", "Reader?instance_name=reader0",
                                             "Provider?instance_name=provider0", "Consumer?instance_name=consumer0",
                                             "ConsoleIn", "ConsoleOut", "SeqIn", "SeqOut", "MyServiceProvider", "MyServiceConsumer" })
                {
                    RTObject o = mgr.CreateComponent(c)!;
                    components[o.InstanceName] = o;
                }
            });
            m.Activate();
            m.Run(block: false);
            return m;
        }

        private static void Register<T>(Manager m, string name) where T : RTObject, new() =>
            m.RegisterFactory<T>(new Dictionary<string, string> { ["implementation_id"] = name, ["type_name"] = name });

        /// <summary>Waits (up to timeout seconds) until cond is true.</summary>
        public static bool WaitUntil(Func<bool> cond, double timeout = 5)
        {
            var sw = Stopwatch.StartNew();
            while (!cond())
            {
                if (sw.Elapsed.TotalSeconds > timeout)
                {
                    return false;
                }
                Thread.Sleep(10);
            }
            return true;
        }

        /// <summary>The next item of the queue, waiting up to timeout
        /// seconds (default then).</summary>
        public static T Pop<T>(BlockingCollection<T> queue, double timeout = 5) =>
            queue.TryTake(out T item, TimeSpan.FromSeconds(timeout)) ? item : default;
    }
}
