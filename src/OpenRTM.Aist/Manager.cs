// The OpenRTM-aist manager of the process.
//
// Licensed under MIT OR Apache-2.0.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using OpenRTM.Native;

namespace OpenRTM
{
    /// <summary>The OpenRTM-aist manager of this process (there is one).</summary>
    /// <example><code>
    /// var manager = Manager.Init(args);
    /// manager.ModuleInit(m =>
    /// {
    ///     m.RegisterFactory&lt;ConsoleOut&gt;(ConsoleOut.Spec);
    ///     m.CreateComponent("ConsoleOut");
    /// });
    /// manager.Activate();
    /// manager.Run();
    /// </code></example>
    public sealed unsafe class Manager
    {
        private static readonly object initLock = new();
        private static Manager? instance;

        private readonly nint handle;
        private Action<Manager>? moduleInit;
        private int running; // 1 between Run and the end of Join
        private readonly object joinLock = new();

        private Manager(nint handle)
        {
            this.handle = handle;
        }

        /// <summary>Manager::init with the command line (-f rtc.conf, -o
        /// "key:value", ...). A second call returns the same manager. Ctrl-C
        /// stops a running manager.</summary>
        public static Manager Init(string[]? args = null)
        {
            lock (initLock)
            {
                if (instance != null)
                {
                    return instance;
                }
                Native.Rtmc.CheckAbi();
                var argv = new List<string> { Environment.GetCommandLineArgs().FirstOrDefault() ?? "dotnet" };
                argv.AddRange(args ?? Array.Empty<string>());
                nint m;
                using (var arena = new NativeArena())
                {
                    byte** a = arena.Utf8Array(argv);
                    Native.Rtmc.Check(Native.Rtmc.rtmc_manager_init(argv.Count, a, Native.Rtmc.INIT_KEEP_HOST_SIGNALS, &m));
                }
                instance = new Manager(m);
                Console.CancelKeyPress += instance.OnCancelKeyPress;
                AppDomain.CurrentDomain.ProcessExit += instance.OnProcessExit;
                return instance;
            }
        }

        /// <summary>The manager after Init, or null.</summary>
        public static Manager? Instance => instance;

        /// <summary>Sets what runs once, in Activate, with this manager
        /// (typically registering factories and creating components).</summary>
        public Manager ModuleInit(Action<Manager> init)
        {
            moduleInit = init ?? throw new ArgumentNullException(nameof(init));
            Native.Rtmc.Check(Native.Rtmc.rtmc_manager_set_module_init(handle, &Callbacks.ModuleInit, 0));
            return this;
        }

        public Manager Activate()
        {
            Native.Rtmc.Check(Native.Rtmc.rtmc_manager_activate(handle));
            return this;
        }

        /// <summary>Runs the manager. With block (the default) it returns once
        /// the manager has stopped: on Terminate, when the last component
        /// exits (manager.shutdown_on_nortcs) or on Ctrl-C. Otherwise it
        /// returns at once, and Shutdown stops it.</summary>
        public Manager Run(bool block = true)
        {
            if (Interlocked.CompareExchange(ref running, 1, 0) != 0)
            {
                throw new RtmcException(Status.BAD_STATE, "the manager is already running");
            }
            int st = Native.Rtmc.rtmc_manager_run(handle, 0);
            if (st != Status.OK)
            {
                running = 0;
                Native.Rtmc.Check(st);
            }
            if (block)
            {
                Join();
            }
            return this;
        }

        public bool IsRunning => Volatile.Read(ref running) == 1;

        /// <summary>Asks the manager to stop (from any thread).</summary>
        public void Terminate() => Native.Rtmc.rtmc_manager_terminate();

        /// <summary>Waits until a manager run with block: false has stopped.
        /// Every component is gone (OnFinalize has run) when it
        /// returns.</summary>
        public void Join()
        {
            lock (joinLock)
            {
                if (Volatile.Read(ref running) != 1)
                {
                    return;
                }
                try
                {
                    Native.Rtmc.Check(Native.Rtmc.rtmc_manager_join(handle));
                }
                finally
                {
                    Volatile.Write(ref running, 2);
                }
            }
        }

        /// <summary>Terminate, then Join.</summary>
        public void Shutdown()
        {
            if (Volatile.Read(ref running) != 1)
            {
                return;
            }
            Terminate();
            Join();
        }

        /// <summary>A manager configuration value ("" when unset).</summary>
        public string GetConfig(string key)
        {
            byte* s;
            Native.Rtmc.Check(Native.Rtmc.rtmc_manager_get_config(handle, key, &s));
            return Native.Rtmc.TakeString(s) ?? "";
        }

        /// <summary>Registers a component type: spec is its profile
        /// ("implementation_id", "type_name", ..., and "conf.default.&lt;name&gt;"
        /// entries); factory makes the component.</summary>
        public void RegisterFactory(IEnumerable<KeyValuePair<string, string>> spec, Func<RTObject> factory) =>
            RegisterFactory(spec, factory, null);

        /// <summary>Registers a component type made by new T().</summary>
        public void RegisterFactory<T>(IEnumerable<KeyValuePair<string, string>> spec) where T : RTObject, new() =>
            RegisterFactory(spec, () => new T(), typeof(T));

        private void RegisterFactory(IEnumerable<KeyValuePair<string, string>> spec, Func<RTObject> factory, Type? type)
        {
            ArgumentNullException.ThrowIfNull(spec);
            ArgumentNullException.ThrowIfNull(factory);
            var f = new Factory(this, factory, type == null ? uint.MaxValue : RTObject.LifecycleMask(type));
            var vt = new ComponentVtable();
            Callbacks.Fill(&vt, f.Mask);
            var profile = new List<string>();
            foreach (var kv in spec)
            {
                profile.Add(kv.Key);
                profile.Add(kv.Value);
            }
            // The factory lives as long as the process: the C++ side keeps it.
            nint user = GCHandle.ToIntPtr(GCHandle.Alloc(f));
            using var arena = new NativeArena();
            int st = Native.Rtmc.rtmc_manager_register_factory(handle, arena.Utf8Array(profile), &vt, user);
            if (st != Status.OK)
            {
                GCHandle.FromIntPtr(user).Free();
                Native.Rtmc.Check(st);
            }
        }

        /// <summary>Manager::createComponent("Type?instance_name=x&amp;..."): the
        /// .NET component, or null when it is not a .NET one.</summary>
        public RTObject? CreateComponent(string args)
        {
            nint c;
            Native.Rtmc.Check(Native.Rtmc.rtmc_manager_create_component(handle, args, &c));
            return RTObject.Of(c);
        }

        /// <summary>Finalizes and deletes a component by its instance
        /// name.</summary>
        public void DeleteComponent(string instanceName) =>
            Native.Rtmc.Check(Native.Rtmc.rtmc_manager_delete_component(handle, instanceName));

        /// <summary>A .NET component by its instance name, or null.</summary>
        public RTObject? GetComponent(string instanceName)
        {
            nint c;
            int st = Native.Rtmc.rtmc_manager_get_component(handle, instanceName, &c);
            if (st == Status.NOT_FOUND)
            {
                return null;
            }
            Native.Rtmc.Check(st);
            return RTObject.Of(c);
        }

        internal void RunModuleInit()
        {
            moduleInit?.Invoke(this);
        }

        private void OnCancelKeyPress(object? sender, ConsoleCancelEventArgs e)
        {
            if (IsRunning)
            {
                e.Cancel = true;
                Terminate();
            }
        }

        // A manager left running (Run(block: false)) stops before the process
        // goes, so that OpenRTM's threads no longer call into .NET.
        private void OnProcessExit(object? sender, EventArgs e)
        {
            try
            {
                Shutdown();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"openrtm: manager shutdown at exit: {ex.Message}");
            }
        }

        internal sealed class Factory
        {
            internal Factory(Manager manager, Func<RTObject> make, uint mask)
            {
                Manager = manager;
                Make = make;
                Mask = mask;
            }

            internal Manager Manager { get; }
            internal Func<RTObject> Make { get; }

            // Which lifecycle methods the components override (bit i:
            // RTObject.Lifecycle[i]); the others are not called.
            internal uint Mask { get; }
        }
    }
}
