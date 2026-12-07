// SeqIn, run on its own:
//
//     dotnet run --project examples/SeqIn -- [-f rtc.conf] [-o key:value ...]
using OpenRTM;

var manager = Manager.Init(args);
manager.ModuleInit(m =>
{
    m.RegisterFactory<Examples.SeqIn>(Examples.SeqIn.Spec);
    m.CreateComponent("SeqIn");
});
manager.Activate();
manager.Run();
