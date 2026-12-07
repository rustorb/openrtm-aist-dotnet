// SeqOut, run on its own:
//
//     dotnet run --project examples/SeqOut -- [-f rtc.conf] [-o key:value ...]
using OpenRTM;

var manager = Manager.Init(args);
manager.ModuleInit(m =>
{
    m.RegisterFactory<Examples.SeqOut>(Examples.SeqOut.Spec);
    m.CreateComponent("SeqOut");
});
manager.Activate();
manager.Run();
