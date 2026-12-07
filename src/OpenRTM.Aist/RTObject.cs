// The base of RT components written in .NET.
//
// Licensed under MIT OR Apache-2.0.

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using OpenRTM.Native;

namespace OpenRTM
{
    /// <summary>The base of RT components written in .NET, as RTObject_impl in
    /// C++, with .NET names. A subclass overrides the lifecycle methods it
    /// needs; the others are never called (the C++ side answers RTC_OK for
    /// them).</summary>
    /// <remarks>The lifecycle methods run on OpenRTM-aist's threads (the
    /// execution context's, the ORB's, the one that creates the component),
    /// at the same time as the application's own threads. An exception thrown
    /// by one goes to the component's logger and to stderr, and the call
    /// returns RTC_ERROR.</remarks>
    public abstract unsafe class RTObject
    {
        /// <summary>The lifecycle methods, in the order of librtmc's callback
        /// table.</summary>
        internal static readonly string[] Lifecycle =
        {
            nameof(OnInitialize), nameof(OnFinalize), nameof(OnStartup), nameof(OnShutdown),
            nameof(OnActivated), nameof(OnDeactivated), nameof(OnExecute), nameof(OnAborting),
            nameof(OnError), nameof(OnReset), nameof(OnStateUpdate), nameof(OnRateChanged),
        };

        /// <summary>Which lifecycle methods a component class overrides (bit
        /// i: Lifecycle[i]).</summary>
        internal static uint LifecycleMask(Type type)
        {
            uint mask = 0;
            for (int i = 0; i < Lifecycle.Length; i++)
            {
                MethodInfo? m = type.GetMethod(Lifecycle[i], BindingFlags.Public | BindingFlags.Instance,
                                               null, i < 2 ? Type.EmptyTypes : new[] { typeof(int) }, null);
                if (m != null && m.GetBaseDefinition().DeclaringType == typeof(RTObject) && m.DeclaringType != typeof(RTObject))
                {
                    mask |= 1u << i;
                }
            }
            return mask;
        }

        private nint handle;
        private volatile bool alive;
        private readonly object portsLock = new();
        private readonly List<IPortBase> ports = new();
        private readonly Dictionary<string, ParameterBase> parameters = new();

        /// <summary>The manager (set before OnInitialize).</summary>
        public Manager Manager { get; internal set; } = null!;

        public virtual ReturnCode OnInitialize() => ReturnCode.RtcOk;
        public virtual ReturnCode OnFinalize() => ReturnCode.RtcOk;
        public virtual ReturnCode OnStartup(int ecId) => ReturnCode.RtcOk;
        public virtual ReturnCode OnShutdown(int ecId) => ReturnCode.RtcOk;
        public virtual ReturnCode OnActivated(int ecId) => ReturnCode.RtcOk;
        public virtual ReturnCode OnDeactivated(int ecId) => ReturnCode.RtcOk;
        public virtual ReturnCode OnExecute(int ecId) => ReturnCode.RtcOk;
        public virtual ReturnCode OnAborting(int ecId) => ReturnCode.RtcOk;
        public virtual ReturnCode OnError(int ecId) => ReturnCode.RtcOk;
        public virtual ReturnCode OnReset(int ecId) => ReturnCode.RtcOk;
        public virtual ReturnCode OnStateUpdate(int ecId) => ReturnCode.RtcOk;
        public virtual ReturnCode OnRateChanged(int ecId) => ReturnCode.RtcOk;

        /// <summary>A bound configuration parameter changed (after its
        /// Parameter has the new value).</summary>
        public virtual void OnConfigUpdate(string name, string value)
        {
        }

        // --- the component ---

        public string InstanceName
        {
            get
            {
                byte* s;
                Native.Rtmc.Check(Native.Rtmc.rtmc_component_instance_name(Handle, &s));
                return Native.Rtmc.TakeString(s)!;
            }
        }

        /// <summary>The stringified object reference of the RTObject.</summary>
        public string Ior
        {
            get
            {
                byte* s;
                Native.Rtmc.Check(Native.Rtmc.rtmc_component_ior(Handle, &s));
                return Native.Rtmc.TakeString(s)!;
            }
        }

        /// <summary>RTObject::exit(): OnFinalize follows, and the component goes
        /// away.</summary>
        public void Exit() => Native.Rtmc.Check(Native.Rtmc.rtmc_component_exit(Handle));

        /// <summary>false once the component is gone.</summary>
        public bool IsAlive => alive;

        public void Activate(int ecId = 0) => Native.Rtmc.Check(Native.Rtmc.rtmc_component_activate(Handle, ecId));

        public void Deactivate(int ecId = 0) => Native.Rtmc.Check(Native.Rtmc.rtmc_component_deactivate(Handle, ecId));

        public LifeCycleState GetState(int ecId = 0)
        {
            int s;
            Native.Rtmc.Check(Native.Rtmc.rtmc_component_state(Handle, ecId, &s));
            return (LifeCycleState)s;
        }

        public double GetRate(int ecId = 0)
        {
            double hz;
            Native.Rtmc.Check(Native.Rtmc.rtmc_component_get_rate(Handle, ecId, &hz));
            return hz;
        }

        public void SetRate(double hz, int ecId = 0) =>
            Native.Rtmc.Check(Native.Rtmc.rtmc_component_set_rate(Handle, ecId, hz));

        // --- logging (the component's RTC::Logger) ---

        public void Log(LogLevel level, string message) =>
            Native.Rtmc.Check(Native.Rtmc.rtmc_component_log(Handle, (int)level, message));

        public bool IsLogEnabled(LogLevel level) => Native.Rtmc.rtmc_component_log_enabled(Handle, (int)level) != 0;

        public void RtcFatal(string message) => Log(LogLevel.Fatal, message);
        public void RtcError(string message) => Log(LogLevel.Error, message);
        public void RtcWarn(string message) => Log(LogLevel.Warn, message);
        public void RtcInfo(string message) => Log(LogLevel.Info, message);
        public void RtcDebug(string message) => Log(LogLevel.Debug, message);
        public void RtcTrace(string message) => Log(LogLevel.Trace, message);
        public void RtcVerbose(string message) => Log(LogLevel.Verbose, message);
        public void RtcParanoid(string message) => Log(LogLevel.Paranoid, message);

        // --- configuration ---

        /// <summary>Binds a configuration parameter (call it in OnInitialize).
        /// Its value (the Value of the result) has the type of the default:
        /// string, bool, an integer, float or double, an enum, or an array of
        /// one of those (comma separated).</summary>
        public Parameter<T> BindParameter<T>(string name, T defaultValue)
        {
            var p = new Parameter<T>(name, defaultValue);
            lock (parameters)
            {
                if (parameters.ContainsKey(name))
                {
                    throw new RtmcException(Status.BAD_PARAMETER, $"parameter {name} is already bound");
                }
                parameters[name] = p;
            }
            try
            {
                Native.Rtmc.Check(Native.Rtmc.rtmc_component_bind_parameter(Handle, name, Config.ToParam(defaultValue)));
            }
            catch
            {
                lock (parameters)
                {
                    parameters.Remove(name);
                }
                throw;
            }
            // OpenRTM reports the value of a parameter that a configuration
            // set holds; one only bound with its default keeps it.
            if (!p.HasValue)
            {
                ConfigUpdate(name, GetParameter(name));
            }
            return p;
        }

        /// <summary>The current string value of a bound parameter, as OpenRTM
        /// keeps it.</summary>
        public string GetParameter(string name)
        {
            byte* s;
            Native.Rtmc.Check(Native.Rtmc.rtmc_component_get_parameter(Handle, name, &s));
            return Native.Rtmc.TakeString(s) ?? "";
        }

        public void ActivateConfigSet(string setId) =>
            Native.Rtmc.Check(Native.Rtmc.rtmc_component_activate_config_set(Handle, setId));

        // --- ports ---

        /// <summary>An InPort of the IDL type T (a type rustorb-idl -bcsharp
        /// generated, such as RTC.TimedLong).</summary>
        public InPort<T> AddInPort<T>(string name) => AddInPort(name, DataType<T>.Of());

        public InPort<T> AddInPort<T>(string name, DataType<T> type)
        {
            nint p;
            Native.Rtmc.Check(Native.Rtmc.rtmc_component_add_inport(Handle, name, type.RepositoryId, &p));
            return AddPort(new InPort<T>(this, p, name, type));
        }

        /// <summary>An OutPort of the IDL type T.</summary>
        public OutPort<T> AddOutPort<T>(string name) => AddOutPort(name, DataType<T>.Of());

        public OutPort<T> AddOutPort<T>(string name, DataType<T> type)
        {
            nint p;
            Native.Rtmc.Check(Native.Rtmc.rtmc_component_add_outport(Handle, name, type.RepositoryId, &p));
            return AddPort(new OutPort<T>(this, p, name, type));
        }

        /// <summary>A service port; then RegisterProvider / RegisterConsumer on
        /// it.</summary>
        public CorbaPort AddCorbaPort(string name)
        {
            nint p;
            Native.Rtmc.Check(Native.Rtmc.rtmc_component_add_corbaport(Handle, name, &p));
            return AddPort(new CorbaPort(this, p, name));
        }

        private TPort AddPort<TPort>(TPort port) where TPort : IPortBase
        {
            lock (portsLock)
            {
                ports.Add(port);
            }
            return port;
        }

        // --- what the callbacks use ---

        /// <summary>The handle of a live component; RtmcException once it is
        /// gone.</summary>
        internal nint Handle
        {
            get
            {
                if (!alive)
                {
                    throw new RtmcException(Status.BAD_STATE, "the component is gone");
                }
                return handle;
            }
        }

        internal void Attach(Manager manager, nint h)
        {
            Manager = manager;
            handle = h;
            alive = true;
        }

        internal void Detach()
        {
            alive = false;
            lock (portsLock)
            {
                foreach (IPortBase p in ports)
                {
                    p.Detach();
                }
            }
        }

        /// <summary>The .NET component of a librtmc component handle, or
        /// null.</summary>
        internal static RTObject? Of(nint c)
        {
            if (c == 0)
            {
                return null;
            }
            nint user = Native.Rtmc.rtmc_component_user(c);
            return user == 0 ? null : System.Runtime.InteropServices.GCHandle.FromIntPtr(user).Target as RTObject;
        }

        internal void ConfigUpdate(string name, string value)
        {
            ParameterBase? p;
            lock (parameters)
            {
                parameters.TryGetValue(name, out p);
            }
            if (p != null)
            {
                try
                {
                    p.Update(value);
                }
                catch (Exception e) when (e is FormatException || e is OverflowException || e is ArgumentException)
                {
                    Report($"configuration {name}={value}", e);
                    return;
                }
            }
            OnConfigUpdate(name, value);
        }

        /// <summary>An exception from the component's own code: to the
        /// component's logger and to stderr.</summary>
        internal void Report(string where, Exception error)
        {
            string message = $"{GetType().Name}.{where}: {error.GetType().Name}: {error.Message}";
            if (alive)
            {
                try
                {
                    Native.Rtmc.rtmc_component_log(handle, (int)LogLevel.Error, message);
                }
                catch (Exception)
                {
                    // the logger is not worth another error
                }
            }
            Console.Error.WriteLine("openrtm: " + message);
        }
    }

    /// <summary>The base of data flow components (DataFlowComponentBase).</summary>
    public abstract class DataFlowComponentBase : RTObject
    {
    }

    internal interface IPortBase
    {
        void Detach();
    }
}
