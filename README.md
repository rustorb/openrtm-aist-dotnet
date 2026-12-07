# openrtm-aist-dotnet

OpenRTM-aist for .NET: RT components (RTCs) written in C#, run by
OpenRTM-aist (C++) through [librtmc](https://github.com/rustorb/openrtm-aist-c),
its ORB-independent C API. The package is `OpenRTM.Aist` (namespace `OpenRTM`).

The CORBA side of a component (RTObject, ports, connectors, execution
contexts, naming) is the C++ one, on whichever ORB OpenRTM-aist was built
with (omniORB, rustorb, ...). C# gives the component logic. Values of data
ports and service ports cross librtmc as CDR bytes, which the .NET mapping of
[rustorb](https://github.com/rustorb/rustorb) (`Rustorb.Cdr`) converts to and
from the C# types that `rustorb-idl -bcsharp` generates. The design is
[docs/openrtm-ruby-dotnet.md](https://github.com/rustorb/rustorb/blob/main/docs/openrtm-ruby-dotnet.md)
in rustorb (Japanese). The Ruby version is
[openrtm-aist-ruby](https://github.com/rustorb/openrtm-aist-ruby).

```csharp
using System;
using System.Collections.Generic;
using OpenRTM;

var manager = Manager.Init(args);        // -f rtc.conf, -o key:value, ...
manager.ModuleInit(m =>
{
    m.RegisterFactory<ConsoleOut>(ConsoleOut.Spec);
    m.CreateComponent("ConsoleOut");
});
manager.Activate();
manager.Run();                           // until Ctrl-C or the manager stops

public sealed class ConsoleOut : DataFlowComponentBase
{
    public static readonly Dictionary<string, string> Spec = new()
    {
        ["implementation_id"] = "ConsoleOut", ["type_name"] = "ConsoleOut",
        ["category"] = "example", ["max_instance"] = "1",
        ["conf.default.prefix"] = "Received: ",
    };

    private InPort<RTC.TimedLong> input = null!;
    private Parameter<string> prefix = null!;

    public override ReturnCode OnInitialize()
    {
        input = AddInPort<RTC.TimedLong>("in");
        prefix = BindParameter("prefix", "Received: ");
        return ReturnCode.RtcOk;
    }

    public override ReturnCode OnExecute(int ecId)
    {
        while (input.IsNew && input.TryRead(out RTC.TimedLong v))
        {
            Console.WriteLine($"{prefix.Value}{v.data}");
        }
        return ReturnCode.RtcOk;
    }
}
```

## What there is

| | |
| --- | --- |
| `Manager` | `Init(args)`, `ModuleInit(m => ...)`, `Activate`, `Run` (blocking, or `block: false` then `Shutdown` / `Join`), `Terminate`, `RegisterFactory<T>(spec)` or `RegisterFactory(spec, () => new T(...))`, `CreateComponent`, `DeleteComponent`, `GetComponent`, `GetConfig(key)` |
| `DataFlowComponentBase` | the lifecycle methods `OnInitialize`, `OnFinalize`, `OnStartup`, `OnShutdown`, `OnActivated`, `OnDeactivated`, `OnExecute`, `OnAborting`, `OnError`, `OnReset`, `OnStateUpdate`, `OnRateChanged` (only the overridden ones are called); `Manager`, `InstanceName`, `Ior`, `Exit`, `Activate`, `Deactivate`, `GetState`, `GetRate`, `SetRate`; the component logger (`RtcInfo`, `RtcError`, ...) |
| configuration | `BindParameter(name, default)` gives a `Parameter<T>` whose `Value` has the type of the default (string, bool, integer and floating types, enums, or arrays of them, comma separated) and follows the active configuration set; `OnConfigUpdate(name, value)`, `ActivateConfigSet` |
| data ports | `AddInPort<T>(name)` → `TryRead`, `Read`, `IsNew`, `IsEmpty`; `AddOutPort<T>(name)` → `Write(value)`. Any IDL type from `rustorb-idl -bcsharp` (found through its `<Type>Helper`, or given as a `DataType<T>`), with the C++ connectors (push / pull, buffers, `serializer.cdr.endian`) |
| service ports | `AddCorbaPort(name)`, then `RegisterProvider<IFooOperations>(instance, type, servant)` (any implementation of the operations interface, a `FooPOA` subclass included) and `RegisterConsumer<IFooOperations>(instance, type)`, a `CorbaConsumer<T>` whose `Ptr` has the interface's methods (and `IsConnected`, `Invoke(name, args)`). The IDL is compiled with `rustorb-idl -bcsharp -Wboperations`. Operations with object references are not supported yet (librtmc) |
| RTC data types | `RTC.TimedLong` etc. from `BasicDataType.idl`, `ExtendedDataTypes.idl`, `InterfaceDataTypes.idl` (in `src/OpenRTM.Aist/Idl`). Other IDL: `rustorb-idl -bcsharp` |
| `RtcTime.Now()` | the `tm` of a data type |
| `Rtmc.AbiVersion`, `Rtmc.OrbName`, `Rtmc.OpenRtmVersion` | the librtmc and OpenRTM-aist under the package |

An exception thrown by a lifecycle method goes to the component's logger and
to stderr, and makes the call return `RTC_ERROR`. In a provided interface, a
`Corba.UserException` of the operation goes to the caller as itself, a
`Corba.SystemException` as itself, and any other exception as
`Corba.UNKNOWN`. As in C++, a provided interface answers while its component
is active, and an InPort's default ring buffer gives its last value again
when it has no new one (check `IsNew` first). A call through a consumer that
no provider is connected to is `NotConnectedException`.

Examples (as OpenRTM-aist's): [ConsoleIn](examples/ConsoleIn),
[ConsoleOut](examples/ConsoleOut), [SeqIn](examples/SeqIn),
[SeqOut](examples/SeqOut),
[MyServiceProvider / MyServiceConsumer](examples/SimpleService).

```sh
dotnet run --project examples/ConsoleOut -- -o naming.enable:NO
```

## Threads

OpenRTM-aist calls the component from its own threads (each execution
context, the ORB's request threads, the manager). librtmc calls the .NET code
through function pointers (`[UnmanagedCallersOnly]`), and the runtime takes
those threads in by itself, so there is no dispatcher in between: lifecycle
methods and service requests run on OpenRTM's threads, at the same time as
each other and as the application's threads. Ctrl-C stops a running manager
(`Console.CancelKeyPress`), and a manager left running stops, with every
component finalized, before the process exits.

No reflection-based marshaling is used (`LibraryImport` and function
pointers). Finding a data type's helper (`AddInPort<T>`), an interface's
operation table (`ServiceInterface.Of<T>`) and the consumer proxy
(`DispatchProxy`) use reflection.

## Building

Needs an installed OpenRTM-aist 2.x, librtmc (ABI 0.3 or a later 0.x) built
against it, rustorb's .NET runtime with `Rustorb.Cdr` (after 0.8.2; until a
release has it, a rustorb checkout in `RustorbDir`) with its
`librustorb_ffi`, and .NET 8 or later, on Linux or macOS.

```sh
cargo build --release -p rustorb-ffi --manifest-path ../rustorb/Cargo.toml
pip install -r tools/rustorb-idl.txt
export RustorbDir=$PWD/../rustorb
export RUSTORB_FFI_LIBRARY=$RustorbDir/target/release/librustorb_ffi.so
export RTMC_DIR=/opt/rtmc OPENRTM_DIR=/opt/openrtm
dotnet build OpenRTM.Aist.sln
dotnet test tests/OpenRTM.Aist.Tests
```

librtmc is found through `RTMC_LIBRARY` (a path), then `$RTMC_DIR/lib`, then
next to the assembly and where the OS loader looks; OpenRTM-aist's `libRTC2`
in `$OPENRTM_DIR/lib` is loaded first, for an install out of the loader's
path. The package checks librtmc's ABI version in `Manager.Init`.
`tools/gen-idl.sh` regenerates the checked-in code of the IDL files.

CI (`.github/workflows/ci.yml`) builds OpenRTM-aist on omniORB, librtmc and
rustorb's .NET runtime at pinned commits, runs the tests and an example, and
packs the package.

## License

MIT OR Apache-2.0 ([LICENSE-MIT](LICENSE-MIT), [LICENSE-APACHE](LICENSE-APACHE)).
The code in `src/OpenRTM.Aist/Idl` is generated from OpenRTM-aist's IDL files.
