// Runs a manager with one component, ticker0 (activated at once), as
// args[0] says:
//   block      prints "ready", then runs (blocking) until Ctrl-C (SIGINT)
//   terminate  runs (blocking); another thread calls Terminate after 0.5 s
//   leave      runs without blocking and returns from Main
// then prints "stopped". The component prints "activated" and "finalized".
using System;
using System.Collections.Generic;
using System.Threading;
using OpenRTM;

var manager = Manager.Init(new[]
{
    "-o", "naming.enable:NO", "-o", "manager.corba_servant:NO", "-o", "manager.shutdown_on_nortcs:NO",
    "-o", "manager.shutdown_auto:NO", "-o", "logger.enable:NO", "-o", "corba.endpoints:127.0.0.1:",
    "-o", "manager.components.preactivation:ticker0",
});
manager.ModuleInit(m =>
{
    m.RegisterFactory<Ticker>(new Dictionary<string, string> { ["implementation_id"] = "Ticker", ["type_name"] = "Ticker" });
    m.CreateComponent("Ticker?instance_name=ticker0");
});
manager.Activate();
switch (args.Length > 0 ? args[0] : "")
{
    case "block":
        Console.WriteLine("ready");
        Console.Out.Flush();
        manager.Run();
        break;
    case "terminate":
        new Thread(() =>
        {
            Thread.Sleep(500);
            manager.Terminate();
        }).Start();
        manager.Run();
        break;
    case "leave":
        manager.Run(block: false);
        break;
}
Console.WriteLine("stopped");
Console.Out.Flush();

sealed class Ticker : DataFlowComponentBase
{
    public override ReturnCode OnActivated(int ecId)
    {
        Console.WriteLine("activated");
        Console.Out.Flush();
        return ReturnCode.RtcOk;
    }

    public override ReturnCode OnFinalize()
    {
        Console.WriteLine("finalized");
        Console.Out.Flush();
        return ReturnCode.RtcOk;
    }
}
