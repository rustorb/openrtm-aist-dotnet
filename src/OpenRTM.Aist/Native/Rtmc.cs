// The C API of librtmc (rustorb/openrtm-aist-c, include/rtmc/rtmc.h), ABI
// 0.3, through LibraryImport and function pointers (no reflection-based
// marshaling).
//
// Licensed under MIT OR Apache-2.0.

using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace OpenRTM.Native;

internal static class Status
{
    internal const int OK = 0;
    internal const int BAD_PARAMETER = 1;
    internal const int BAD_STATE = 2;
    internal const int NOT_FOUND = 3;
    internal const int NO_RESOURCE = 4;
    internal const int RTC_ERROR = 5;
    internal const int CORBA_EXCEPTION = 6;
    internal const int INTERNAL_ERROR = 7;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ComponentVtable
{
    internal uint size;
    internal delegate* unmanaged<nint, nint, nint> create;
    internal delegate* unmanaged<nint, void> destroy;
    internal delegate* unmanaged<nint, int> on_initialize;
    internal delegate* unmanaged<nint, int> on_finalize;
    internal delegate* unmanaged<nint, int, int> on_startup;
    internal delegate* unmanaged<nint, int, int> on_shutdown;
    internal delegate* unmanaged<nint, int, int> on_activated;
    internal delegate* unmanaged<nint, int, int> on_deactivated;
    internal delegate* unmanaged<nint, int, int> on_execute;
    internal delegate* unmanaged<nint, int, int> on_aborting;
    internal delegate* unmanaged<nint, int, int> on_error;
    internal delegate* unmanaged<nint, int, int> on_reset;
    internal delegate* unmanaged<nint, int, int> on_state_update;
    internal delegate* unmanaged<nint, int, int> on_rate_changed;
    internal delegate* unmanaged<nint, byte*, byte*, void> on_config_update;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct RtmcBytes
{
    internal byte* data;
    internal nuint len;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ParamDesc
{
    internal byte* name;
    internal int mode;
    internal RtmcBytes type;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct OperationDesc
{
    internal byte* name;
    internal int oneway;
    internal RtmcBytes result_type;
    internal ParamDesc* @params;
    internal uint param_count;
    internal RtmcBytes* exceptions;
    internal uint exception_count;
}

internal static unsafe partial class Rtmc
{
    internal const string Lib = "rtmc";

    /// <summary>The ABI this binding was written for.</summary>
    internal const uint AbiMajor = 0;
    internal const uint AbiMinor = 3;

    internal const uint INIT_KEEP_HOST_SIGNALS = 1;

    internal const int CALL_OK = 0;
    internal const int CALL_USER_EXCEPTION = 1;
    internal const int CALL_SYSTEM_EXCEPTION = 2;

#pragma warning disable CA2255 // the resolver must be set before the first P/Invoke
    [ModuleInitializer]
    internal static void Init()
    {
        NativeLibrary.SetDllImportResolver(typeof(Rtmc).Assembly, Resolve);
    }
#pragma warning restore CA2255

    private static string LibraryFile(string name)
    {
        if (OperatingSystem.IsWindows())
        {
            return name + ".dll";
        }
        return OperatingSystem.IsMacOS() ? "lib" + name + ".dylib" : "lib" + name + ".so";
    }

    // librtmc: RTMC_LIBRARY (a path), then RTMC_DIR/lib (or bin on
    // Windows), then next to the assembly and where the OS loader looks.
    // OpenRTM-aist's libRTC2 in OPENRTM_DIR/lib is loaded first, so that an
    // install out of the loader's path is found.
    private static nint Resolve(string name, Assembly assembly, DllImportSearchPath? path)
    {
        if (name != Lib)
        {
            return 0;
        }
        string? openrtm = Environment.GetEnvironmentVariable("OPENRTM_DIR");
        if (!string.IsNullOrEmpty(openrtm) && !OperatingSystem.IsWindows())
        {
            string dir = Path.Combine(openrtm, "lib");
            if (Directory.Exists(dir))
            {
                foreach (string f in Directory.GetFiles(dir, OperatingSystem.IsMacOS() ? "libRTC2*.dylib" : "libRTC2.so.*"))
                {
                    if (NativeLibrary.TryLoad(f, out _))
                    {
                        break;
                    }
                }
            }
        }
        string? env = Environment.GetEnvironmentVariable("RTMC_LIBRARY");
        if (!string.IsNullOrEmpty(env))
        {
            return NativeLibrary.Load(env);
        }
        string? prefix = Environment.GetEnvironmentVariable("RTMC_DIR");
        if (!string.IsNullOrEmpty(prefix))
        {
            string file = Path.Combine(prefix, OperatingSystem.IsWindows() ? "bin" : "lib", LibraryFile(Lib));
            if (File.Exists(file))
            {
                return NativeLibrary.Load(file);
            }
        }
        return NativeLibrary.TryLoad(name, assembly, path, out nint handle) ? handle : 0;
    }

    private static volatile bool abiChecked;

    /// <summary>Fails when the loaded librtmc has another major version or an
    /// older minor one.</summary>
    internal static void CheckAbi()
    {
        if (abiChecked)
        {
            return;
        }
        uint v = rtmc_abi_version();
        uint major = v >> 16, minor = v & 0xffff;
        if (major != AbiMajor || minor < AbiMinor)
        {
            throw new RtmcException(Status.BAD_STATE,
                $"librtmc has ABI {major}.{minor}; OpenRTM.Aist needs {AbiMajor}.{AbiMinor} or a later {AbiMajor}.x");
        }
        abiChecked = true;
    }

    // --- strings and errors ---

    internal static string? TakeString(byte* p)
    {
        if (p == null)
        {
            return null;
        }
        try
        {
            return Marshal.PtrToStringUTF8((nint)p);
        }
        finally
        {
            rtmc_free(p);
        }
    }

    internal static string LastError() => Marshal.PtrToStringUTF8((nint)rtmc_last_error()) ?? "";

    internal static void Check(int status)
    {
        if (status != Status.OK)
        {
            throw new RtmcException(status, LastError());
        }
    }

    // --- version ---

    [LibraryImport(Lib)]
    internal static partial uint rtmc_abi_version();

    [LibraryImport(Lib)]
    internal static partial byte* rtmc_openrtm_version();

    [LibraryImport(Lib)]
    internal static partial byte* rtmc_orb_name();

    [LibraryImport(Lib)]
    internal static partial byte* rtmc_last_error();

    [LibraryImport(Lib)]
    internal static partial void rtmc_free(void* p);

    // --- manager ---

    [LibraryImport(Lib)]
    internal static partial int rtmc_manager_init(int argc, byte** argv, uint flags, nint* @out);

    [LibraryImport(Lib)]
    internal static partial nint rtmc_manager_instance();

    [LibraryImport(Lib)]
    internal static partial int rtmc_manager_set_module_init(nint m, delegate* unmanaged<nint, nint, void> fn, nint ctx);

    [LibraryImport(Lib)]
    internal static partial int rtmc_manager_activate(nint m);

    [LibraryImport(Lib)]
    internal static partial int rtmc_manager_run(nint m, int block);

    [LibraryImport(Lib)]
    internal static partial void rtmc_manager_terminate();

    [LibraryImport(Lib)]
    internal static partial int rtmc_manager_join(nint m);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int rtmc_manager_get_config(nint m, string key, byte** @out);

    [LibraryImport(Lib)]
    internal static partial int rtmc_manager_register_factory(nint m, byte** profile, ComponentVtable* vt, nint factoryUser);

    [LibraryImport(Lib)]
    internal static partial uint rtmc_manager_free_factory_slots();

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int rtmc_manager_create_component(nint m, string args, nint* @out);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int rtmc_manager_delete_component(nint m, string instanceName);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int rtmc_manager_get_component(nint m, string instanceName, nint* @out);

    // --- component ---

    [LibraryImport(Lib)]
    internal static partial nint rtmc_component_user(nint c);

    [LibraryImport(Lib)]
    internal static partial int rtmc_component_instance_name(nint c, byte** @out);

    [LibraryImport(Lib)]
    internal static partial int rtmc_component_ior(nint c, byte** @out);

    [LibraryImport(Lib)]
    internal static partial int rtmc_component_exit(nint c);

    [LibraryImport(Lib)]
    internal static partial int rtmc_component_activate(nint c, int ecId);

    [LibraryImport(Lib)]
    internal static partial int rtmc_component_deactivate(nint c, int ecId);

    [LibraryImport(Lib)]
    internal static partial int rtmc_component_state(nint c, int ecId, int* @out);

    [LibraryImport(Lib)]
    internal static partial int rtmc_component_get_rate(nint c, int ecId, double* @out);

    [LibraryImport(Lib)]
    internal static partial int rtmc_component_set_rate(nint c, int ecId, double hz);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int rtmc_component_log(nint c, int level, string message);

    [LibraryImport(Lib)]
    internal static partial int rtmc_component_log_enabled(nint c, int level);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int rtmc_component_bind_parameter(nint c, string name, string defaultValue);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int rtmc_component_get_parameter(nint c, string name, byte** @out);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int rtmc_component_activate_config_set(nint c, string setId);

    // --- data ports ---

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int rtmc_component_add_inport(nint c, string name, string dataType, nint* @out);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int rtmc_component_add_outport(nint c, string name, string dataType, nint* @out);

    [LibraryImport(Lib)]
    internal static partial uint rtmc_inport_connector_count(nint p);

    [LibraryImport(Lib)]
    internal static partial uint rtmc_outport_connector_count(nint p);

    [LibraryImport(Lib)]
    internal static partial int rtmc_inport_is_new(nint p);

    [LibraryImport(Lib)]
    internal static partial int rtmc_inport_is_empty(nint p);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int rtmc_inport_read(nint p, string? connector, byte** data, nuint* len, int* littleEndian, int* outRead);

    [LibraryImport(Lib)]
    internal static partial int rtmc_sink_write(nint sink, void* data, nuint len);

    [LibraryImport(Lib)]
    internal static partial int rtmc_outport_write(nint p, delegate* unmanaged<nint, int, nint, int> encode, nint ctx, int* outOk);

    // --- service ports ---

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int rtmc_interface_create(string repoId, byte** baseIds, OperationDesc* ops, uint opCount, int littleEndian, nint* @out);

    [LibraryImport(Lib)]
    internal static partial void rtmc_interface_release(nint iface);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int rtmc_component_add_corbaport(nint c, string name, nint* @out);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int rtmc_corbaport_register_provider(nint port, string instanceName, string typeName, nint iface,
        delegate* unmanaged<nint, uint, RtmcBytes*, uint, int, nint, int> dispatch, delegate* unmanaged<nint, void> release, nint user);

    [LibraryImport(Lib)]
    internal static partial int rtmc_reply_set_result(nint reply, byte* any, nuint len, int littleEndian);

    [LibraryImport(Lib)]
    internal static partial int rtmc_reply_set_out(nint reply, uint index, byte* any, nuint len, int littleEndian);

    [LibraryImport(Lib)]
    internal static partial int rtmc_reply_set_user_exception(nint reply, byte* any, nuint len, int littleEndian);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int rtmc_reply_set_system_exception(nint reply, string name, uint minor, int completed);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int rtmc_corbaport_register_consumer(nint port, string instanceName, string typeName, nint iface, nint* @out);

    [LibraryImport(Lib)]
    internal static partial int rtmc_consumer_is_connected(nint c);

    [LibraryImport(Lib)]
    internal static partial int rtmc_consumer_invoke(nint c, uint opIndex, RtmcBytes* args, uint argCount, int littleEndian, nint* @out);

    [LibraryImport(Lib)]
    internal static partial int rtmc_call_outcome(nint call);

    [LibraryImport(Lib)]
    internal static partial int rtmc_call_result(nint call, RtmcBytes* @out);

    [LibraryImport(Lib)]
    internal static partial int rtmc_call_out(nint call, uint index, RtmcBytes* @out);

    [LibraryImport(Lib)]
    internal static partial int rtmc_call_user_exception(nint call, RtmcBytes* @out);

    [LibraryImport(Lib)]
    internal static partial int rtmc_call_system_exception(nint call, byte** repoId, uint* minor, int* completed);

    [LibraryImport(Lib)]
    internal static partial void rtmc_call_free(nint call);
}

/// <summary>Native memory for the arguments of one call: UTF-8 strings,
/// byte buffers and arrays, freed together.</summary>
internal sealed unsafe class NativeArena : IDisposable
{
    private readonly System.Collections.Generic.List<nint> blocks = new();

    internal void* Alloc(int bytes)
    {
        nint p = Marshal.AllocHGlobal(Math.Max(bytes, 1));
        blocks.Add(p);
        return (void*)p;
    }

    internal T* Array<T>(int count) where T : unmanaged
    {
        var p = (T*)Alloc(sizeof(T) * Math.Max(count, 1));
        new Span<T>(p, Math.Max(count, 1)).Clear();
        return p;
    }

    internal byte* Utf8(string? s)
    {
        if (s == null)
        {
            return null;
        }
        int n = System.Text.Encoding.UTF8.GetByteCount(s);
        var p = (byte*)Alloc(n + 1);
        System.Text.Encoding.UTF8.GetBytes(s, new Span<byte>(p, n));
        p[n] = 0;
        return p;
    }

    /// <summary>A NULL-terminated array of UTF-8 strings.</summary>
    internal byte** Utf8Array(System.Collections.Generic.IReadOnlyList<string> items)
    {
        var a = Array<nint>(items.Count + 1);
        for (int i = 0; i < items.Count; i++)
        {
            a[i] = (nint)Utf8(items[i]);
        }
        a[items.Count] = 0;
        return (byte**)a;
    }

    internal RtmcBytes Bytes(byte[]? b)
    {
        if (b == null)
        {
            return default;
        }
        var p = (byte*)Alloc(b.Length);
        b.AsSpan().CopyTo(new Span<byte>(p, b.Length));
        return new RtmcBytes { data = p, len = (nuint)b.Length };
    }

    public void Dispose()
    {
        foreach (nint p in blocks)
        {
            Marshal.FreeHGlobal(p);
        }
        blocks.Clear();
    }
}
