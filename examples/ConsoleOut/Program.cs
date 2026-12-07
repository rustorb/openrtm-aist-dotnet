// ConsoleOut, run on its own:
//
//     dotnet run --project examples/ConsoleOut -- [-f rtc.conf] [-o key:value ...]
using OpenRTM;

var manager = Manager.Init(args);
manager.ModuleInit(m =>
{
    m.RegisterFactory<Examples.ConsoleOut>(Examples.ConsoleOut.Spec);
    m.CreateComponent("ConsoleOut");
});
manager.Activate();
manager.Run();
