// MyServiceProvider, run on its own:
//
//     dotnet run --project examples/SimpleService/MyServiceProvider -- [-f rtc.conf] [-o key:value ...]
using OpenRTM;

var manager = Manager.Init(args);
manager.ModuleInit(m =>
{
    m.RegisterFactory<Examples.MyServiceProvider>(Examples.MyServiceProvider.Spec);
    m.CreateComponent("MyServiceProvider");
});
manager.Activate();
manager.Run();
