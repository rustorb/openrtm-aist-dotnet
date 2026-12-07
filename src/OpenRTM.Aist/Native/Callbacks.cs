// The functions librtmc calls, on OpenRTM-aist's threads. The runtime takes
// those threads in by itself; no exception leaves a callback.
//
// Licensed under MIT OR Apache-2.0.

using System;
using System.Runtime.InteropServices;

namespace OpenRTM.Native;

internal static unsafe class Callbacks
{
    internal static void Fill(ComponentVtable* vt, uint mask)
    {
        vt->size = (uint)sizeof(ComponentVtable);
        vt->create = &Create;
        vt->destroy = &Destroy;
        // Only the lifecycle methods the class overrides are called.
        if ((mask & 1u << 0) != 0) vt->on_initialize = &OnInitialize;
        if ((mask & 1u << 1) != 0) vt->on_finalize = &OnFinalize;
        if ((mask & 1u << 2) != 0) vt->on_startup = &OnStartup;
        if ((mask & 1u << 3) != 0) vt->on_shutdown = &OnShutdown;
        if ((mask & 1u << 4) != 0) vt->on_activated = &OnActivated;
        if ((mask & 1u << 5) != 0) vt->on_deactivated = &OnDeactivated;
        if ((mask & 1u << 6) != 0) vt->on_execute = &OnExecute;
        if ((mask & 1u << 7) != 0) vt->on_aborting = &OnAborting;
        if ((mask & 1u << 8) != 0) vt->on_error = &OnError;
        if ((mask & 1u << 9) != 0) vt->on_reset = &OnReset;
        if ((mask & 1u << 10) != 0) vt->on_state_update = &OnStateUpdate;
        if ((mask & 1u << 11) != 0) vt->on_rate_changed = &OnRateChanged;
        vt->on_config_update = &OnConfigUpdate;
    }

    [UnmanagedCallersOnly]
    internal static void ModuleInit(nint ctx, nint m)
    {
        try
        {
            Manager.Instance?.RunModuleInit();
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"openrtm: module init: {e}");
        }
    }

    [UnmanagedCallersOnly]
    private static nint Create(nint factoryUser, nint comp)
    {
        var f = (Manager.Factory)GCHandle.FromIntPtr(factoryUser).Target!;
        RTObject? obj = null;
        try
        {
            obj = f.Make();
            if (obj == null)
            {
                Console.Error.WriteLine("openrtm: a component factory returned null");
                return 0;
            }
            obj.Attach(f.Manager, comp);
            return GCHandle.ToIntPtr(GCHandle.Alloc(obj));
        }
        catch (Exception e)
        {
            if (e is System.Reflection.TargetInvocationException { InnerException: { } inner })
            {
                e = inner; // new T() of RegisterFactory<T>
            }
            obj?.Detach();
            Console.Error.WriteLine($"openrtm: creating a component: {e.GetType().Name}: {e.Message}");
            return 0;
        }
    }

    [UnmanagedCallersOnly]
    private static void Destroy(nint user)
    {
        GCHandle h = GCHandle.FromIntPtr(user);
        try
        {
            ((RTObject)h.Target!).Detach();
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"openrtm: destroying a component: {e.Message}");
        }
        finally
        {
            h.Free();
        }
    }

    private static RTObject Of(nint user) => (RTObject)GCHandle.FromIntPtr(user).Target!;

    private static int Call(nint user, string where, Func<RTObject, ReturnCode> f)
    {
        RTObject c = Of(user);
        try
        {
            return (int)f(c);
        }
        catch (Exception e)
        {
            c.Report(where, e);
            return (int)ReturnCode.RtcError;
        }
    }

    [UnmanagedCallersOnly]
    private static int OnInitialize(nint user) => Call(user, nameof(RTObject.OnInitialize), c => c.OnInitialize());

    [UnmanagedCallersOnly]
    private static int OnFinalize(nint user) => Call(user, nameof(RTObject.OnFinalize), c => c.OnFinalize());

    [UnmanagedCallersOnly]
    private static int OnStartup(nint user, int ec) => Call(user, nameof(RTObject.OnStartup), c => c.OnStartup(ec));

    [UnmanagedCallersOnly]
    private static int OnShutdown(nint user, int ec) => Call(user, nameof(RTObject.OnShutdown), c => c.OnShutdown(ec));

    [UnmanagedCallersOnly]
    private static int OnActivated(nint user, int ec) => Call(user, nameof(RTObject.OnActivated), c => c.OnActivated(ec));

    [UnmanagedCallersOnly]
    private static int OnDeactivated(nint user, int ec) => Call(user, nameof(RTObject.OnDeactivated), c => c.OnDeactivated(ec));

    [UnmanagedCallersOnly]
    private static int OnExecute(nint user, int ec) => Call(user, nameof(RTObject.OnExecute), c => c.OnExecute(ec));

    [UnmanagedCallersOnly]
    private static int OnAborting(nint user, int ec) => Call(user, nameof(RTObject.OnAborting), c => c.OnAborting(ec));

    [UnmanagedCallersOnly]
    private static int OnError(nint user, int ec) => Call(user, nameof(RTObject.OnError), c => c.OnError(ec));

    [UnmanagedCallersOnly]
    private static int OnReset(nint user, int ec) => Call(user, nameof(RTObject.OnReset), c => c.OnReset(ec));

    [UnmanagedCallersOnly]
    private static int OnStateUpdate(nint user, int ec) => Call(user, nameof(RTObject.OnStateUpdate), c => c.OnStateUpdate(ec));

    [UnmanagedCallersOnly]
    private static int OnRateChanged(nint user, int ec) => Call(user, nameof(RTObject.OnRateChanged), c => c.OnRateChanged(ec));

    [UnmanagedCallersOnly]
    private static void OnConfigUpdate(nint user, byte* name, byte* value)
    {
        RTObject c = Of(user);
        try
        {
            c.ConfigUpdate(Marshal.PtrToStringUTF8((nint)name) ?? "", Marshal.PtrToStringUTF8((nint)value) ?? "");
        }
        catch (Exception e)
        {
            c.Report(nameof(RTObject.OnConfigUpdate), e);
        }
    }
}
