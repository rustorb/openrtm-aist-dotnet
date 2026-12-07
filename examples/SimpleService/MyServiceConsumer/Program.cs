// MyServiceConsumer, run on its own:
//
//     dotnet run --project examples/SimpleService/MyServiceConsumer -- [-f rtc.conf] [-o key:value ...]
using OpenRTM;

var manager = Manager.Init(args);
manager.ModuleInit(m =>
{
    m.RegisterFactory<Examples.MyServiceConsumer>(Examples.MyServiceConsumer.Spec);
    m.CreateComponent("MyServiceConsumer");
});
manager.Activate();
manager.Run();
