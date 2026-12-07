// Service ports: a CorbaPort provides and requires interfaces through
// librtmc, whose C++ side serves and calls them with DSI and DII. The .NET
// side works from the operation tables rustorb-idl -bcsharp -Wboperations
// writes (<Name>Helper.operations()): values cross as the CDR of anys (the
// TypeCode, then the value).
//
// Licensed under MIT OR Apache-2.0.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Rustorb;
using OpenRTM.Native;

namespace OpenRTM
{
    /// <summary>An IDL interface as librtmc knows it: its repository id, the
    /// ids of its bases, and its operations (the inherited ones
    /// included).</summary>
    public sealed unsafe class ServiceInterface
    {
        private static readonly Dictionary<Type, ServiceInterface> cache = new();
        private readonly Dictionary<string, int> index = new();
        private nint handle;

        public ServiceInterface(string repositoryId, IEnumerable<string> baseIds, IEnumerable<Operation> operations)
        {
            RepositoryId = repositoryId ?? throw new ArgumentNullException(nameof(repositoryId));
            BaseIds = baseIds.ToArray();
            Operations = operations.ToArray();
            for (int i = 0; i < Operations.Count; i++)
            {
                index.TryAdd(Operations[i].Name, i);
            }
        }

        public string RepositoryId { get; }
        public IReadOnlyList<string> BaseIds { get; }
        public IReadOnlyList<Operation> Operations { get; }

        /// <summary>The position of an operation (-1 when there is none).</summary>
        public int IndexOf(string operation) => index.TryGetValue(operation, out int i) ? i : -1;

        /// <summary>The interface of an operations interface that rustorb-idl
        /// -bcsharp -Wboperations generated (SimpleService.IMyServiceOperations,
        /// or SimpleService.IMyService), from its helper class
        /// (SimpleService.MyServiceHelper: id() and operations()).</summary>
        public static ServiceInterface Of<T>() => Of(typeof(T));

        public static ServiceInterface Of(Type type)
        {
            lock (cache)
            {
                if (cache.TryGetValue(type, out var found))
                {
                    return found;
                }
                Type helper = HelperOf(type)
                    ?? throw new ArgumentException($"{type.FullName} is not an interface of rustorb-idl -bcsharp (I<Name>Operations with a <Name>Helper)");
                MethodInfo ops = helper.GetMethod("operations", BindingFlags.Public | BindingFlags.Static, Type.EmptyTypes)
                    ?? throw new ArgumentException($"{helper.FullName} has no operations(): generate it with rustorb-idl -bcsharp -Wboperations");
                string own = IdOf(helper);
                var bases = new List<string>();
                foreach (Type i in type.GetInterfaces())
                {
                    Type? h = i.Name.EndsWith("Operations", StringComparison.Ordinal) ? HelperOf(i) : null;
                    if (h != null)
                    {
                        string id = IdOf(h);
                        if (id != own && !bases.Contains(id))
                        {
                            bases.Add(id);
                        }
                    }
                }
                var iface = new ServiceInterface(own, bases, (Operation[])ops.Invoke(null, null)!);
                cache[type] = iface;
                return iface;
            }
        }

        private static string IdOf(Type helper) =>
            (string)helper.GetMethod("id", BindingFlags.Public | BindingFlags.Static, Type.EmptyTypes)!.Invoke(null, null)!;

        // I<Name>Operations or I<Name> -> <Name>Helper, in its namespace.
        private static Type? HelperOf(Type t)
        {
            string name = t.Name;
            if (name.EndsWith("Operations", StringComparison.Ordinal))
            {
                name = name.Substring(0, name.Length - "Operations".Length);
            }
            if (t.IsInterface && name.Length > 1 && name[0] == 'I')
            {
                name = name.Substring(1);
            }
            string full = (t.Namespace == null ? "" : t.Namespace + ".") + name + "Helper";
            Type? helper = t.Assembly.GetType(full);
            return helper?.GetMethod("id", BindingFlags.Public | BindingFlags.Static, Type.EmptyTypes) != null ? helper : null;
        }

        /// <summary>The librtmc description (made once).</summary>
        internal nint Handle
        {
            get
            {
                lock (index)
                {
                    if (handle == 0)
                    {
                        handle = Create();
                    }
                    return handle;
                }
            }
        }

        private nint Create()
        {
            bool le = BitConverter.IsLittleEndian;
            using var arena = new NativeArena();
            var ops = arena.Array<OperationDesc>(Operations.Count);
            for (int i = 0; i < Operations.Count; i++)
            {
                Operation op = Operations[i];
                var ps = arena.Array<ParamDesc>(op.Parameters.Count);
                for (int k = 0; k < op.Parameters.Count; k++)
                {
                    Parameter p = op.Parameters[k];
                    ps[k].name = arena.Utf8(p.Name);
                    ps[k].mode = Mode(p.Mode);
                    ps[k].type = arena.Bytes(CdrAny.TypeCodeBytes(p.Type, le));
                }
                var xs = arena.Array<RtmcBytes>(op.Exceptions.Count);
                for (int k = 0; k < op.Exceptions.Count; k++)
                {
                    xs[k] = arena.Bytes(CdrAny.TypeCodeBytes(op.Exceptions[k].Type, le));
                }
                ops[i].name = arena.Utf8(op.Name);
                ops[i].oneway = op.Oneway ? 1 : 0;
                ops[i].result_type = op.Result == null ? default : arena.Bytes(CdrAny.TypeCodeBytes(op.Result, le));
                ops[i].@params = ps;
                ops[i].param_count = (uint)op.Parameters.Count;
                ops[i].exceptions = xs;
                ops[i].exception_count = (uint)op.Exceptions.Count;
            }
            nint h;
            Native.Rtmc.Check(Native.Rtmc.rtmc_interface_create(RepositoryId, arena.Utf8Array(BaseIds), ops,
                                                                (uint)Operations.Count, le ? 1 : 0, &h));
            return h;
        }

        internal static int Mode(Corba.ParameterMode m) => m switch
        {
            Corba.ParameterMode.PARAM_IN => 1,
            Corba.ParameterMode.PARAM_OUT => 2,
            _ => 3,
        };
    }

    /// <summary>The values of service port calls as librtmc carries them: the
    /// CDR of an any (its TypeCode, then the value) from offset 0, and
    /// TypeCodes as CDR. A user exception's value in an any starts with its
    /// repository id.</summary>
    internal static class CdrAny
    {
        internal static byte[] TypeCodeBytes(Corba.TypeCode tc, bool le) => Cdr.Write(o => o.write_TypeCode(tc), le);

        internal static byte[] Encode(Corba.TypeCode tc, Action<CdrOutput, object?> write, object? value, bool le) =>
            Cdr.Write(o =>
            {
                o.write_TypeCode(tc);
                write(o, value);
            }, le);

        /// <summary>The value of an any of the declared type (the TypeCode in
        /// the bytes is skipped).</summary>
        internal static object? Decode(Func<CdrInput, object?> read, ReadOnlySpan<byte> bytes, bool le)
        {
            object? v = null;
            Cdr.Read(bytes, i =>
            {
                i.read_TypeCode();
                v = read(i);
            }, le);
            return v;
        }

        internal static byte[] EncodeException(OperationException x, Corba.UserException e, bool le) =>
            Cdr.Write(o =>
            {
                o.write_TypeCode(x.Type);
                o.write_string(x.Id);
                x.Write(o, e);
            }, le);

        /// <summary>The user exception of op that the any holds, or
        /// Corba.UNKNOWN for one op does not declare.</summary>
        internal static Exception DecodeException(Operation op, ReadOnlySpan<byte> bytes, bool le)
        {
            Exception result = null!;
            Cdr.Read(bytes, i =>
            {
                i.read_TypeCode();
                string id = i.read_string();
                OperationException? x = op.FindException(id);
                result = x == null
                    ? new Corba.UNKNOWN($"undeclared user exception {id}", 0, Corba.CompletionStatus.COMPLETED_YES)
                    : x.Read(i);
            }, le);
            return result;
        }

        /// <summary>The standard system exception of a repository id
        /// (Corba.UNKNOWN for another one).</summary>
        internal static Corba.SystemException SystemException(string id, uint minor, Corba.CompletionStatus completed)
        {
            const string prefix = "IDL:omg.org/CORBA/";
            string name = id;
            if (name.StartsWith(prefix, StringComparison.Ordinal) && name.EndsWith(":1.0", StringComparison.Ordinal))
            {
                name = name.Substring(prefix.Length, name.Length - prefix.Length - 4);
            }
            Type? t = typeof(Corba.UNKNOWN).Assembly.GetType("Corba." + name);
            if (t != null && typeof(Corba.SystemException).IsAssignableFrom(t) && !t.IsAbstract)
            {
                ConstructorInfo? c = t.GetConstructor(new[] { typeof(string), typeof(uint), typeof(Corba.CompletionStatus) });
                if (c != null)
                {
                    return (Corba.SystemException)c.Invoke(new object[] { "", minor, completed });
                }
            }
            return new Corba.UNKNOWN(id, minor, completed);
        }
    }

    /// <summary>A service port (CorbaPort): provided and required
    /// interfaces.</summary>
    public sealed unsafe class CorbaPort : IPortBase
    {
        private readonly RTObject owner;
        private readonly nint handle;
        private readonly List<ConsumerCore> consumers = new();

        internal CorbaPort(RTObject owner, nint handle, string name)
        {
            this.owner = owner;
            this.handle = handle;
            Name = name;
        }

        public string Name { get; }

        private nint Handle
        {
            get
            {
                if (!owner.IsAlive)
                {
                    throw new RtmcException(Status.BAD_STATE, $"the component of port {Name} is gone");
                }
                return handle;
            }
        }

        /// <summary>Provides servant (an implementation of an operations
        /// interface of rustorb-idl -bcsharp -Wboperations, such as
        /// SimpleService.IMyServiceOperations, or a MyServicePOA subclass) as
        /// the port interface instanceName of type typeName. As in C++, it
        /// answers while its component is active.</summary>
        public void RegisterProvider<T>(string instanceName, string typeName, T servant) where T : class =>
            RegisterProvider(instanceName, typeName, servant, ServiceInterface.Of<T>());

        public void RegisterProvider(string instanceName, string typeName, object servant, ServiceInterface iface)
        {
            ArgumentNullException.ThrowIfNull(servant);
            ArgumentNullException.ThrowIfNull(iface);
            var provider = new Provider(servant, iface, owner);
            nint user = GCHandle.ToIntPtr(GCHandle.Alloc(provider));
            int st = Native.Rtmc.rtmc_corbaport_register_provider(Handle, instanceName, typeName, iface.Handle,
                                                                  &ServiceCallbacks.Dispatch, &ServiceCallbacks.Release, user);
            if (st != Status.OK)
            {
                GCHandle.FromIntPtr(user).Free();
                Native.Rtmc.Check(st);
            }
        }

        /// <summary>Requires the interface T (an operations interface of
        /// rustorb-idl -bcsharp -Wboperations, such as
        /// SimpleService.IMyServiceOperations) as the port interface
        /// instanceName of type typeName: the consumer, whose Ptr calls the
        /// provider it gets connected to.</summary>
        public CorbaConsumer<T> RegisterConsumer<T>(string instanceName, string typeName) where T : class =>
            RegisterConsumer<T>(instanceName, typeName, ServiceInterface.Of<T>());

        public CorbaConsumer<T> RegisterConsumer<T>(string instanceName, string typeName, ServiceInterface iface) where T : class
        {
            nint c;
            Native.Rtmc.Check(Native.Rtmc.rtmc_corbaport_register_consumer(Handle, instanceName, typeName, iface.Handle, &c));
            var core = new ConsumerCore(owner, c, iface);
            lock (consumers)
            {
                consumers.Add(core);
            }
            return new CorbaConsumer<T>(core);
        }

        void IPortBase.Detach()
        {
        }
    }

    /// <summary>A provided interface: the requests librtmc hands over, served
    /// by the servant through the operation table.</summary>
    internal sealed class Provider
    {
        private readonly object servant;
        private readonly ServiceInterface iface;
        private readonly RTObject component;

        internal Provider(object servant, ServiceInterface iface, RTObject component)
        {
            this.servant = servant;
            this.iface = iface;
            this.component = component;
        }

        /// <summary>Serves one request: the in and inout values are put in a
        /// request body for the operation's Invoke, and its reply body is read
        /// back into the result and the out / inout values.</summary>
        internal unsafe void Dispatch(uint index, RtmcBytes* args, uint argCount, bool le, nint reply)
        {
            Operation op = iface.Operations[(int)index];
            int n = op.Parameters.Count;
            var values = new object?[n];
            for (int i = 0; i < n && i < argCount; i++)
            {
                Parameter p = op.Parameters[i];
                if (p.Mode != Corba.ParameterMode.PARAM_OUT)
                {
                    values[i] = CdrAny.Decode(p.Read, new ReadOnlySpan<byte>(args[i].data, checked((int)args[i].len)), le);
                }
            }
            byte[] request = Cdr.Write(o =>
            {
                for (int i = 0; i < n; i++)
                {
                    Parameter p = op.Parameters[i];
                    if (p.Mode != Corba.ParameterMode.PARAM_OUT)
                    {
                        p.Write(o, values[i]);
                    }
                }
            }, le);

            byte[] body;
            try
            {
                byte[] b = null!;
                Cdr.Read(request, i => { b = Cdr.Write(o => op.Invoke(servant, i, o), le); }, le);
                body = b;
            }
            catch (Corba.UserException e)
            {
                OperationException? x = op.FindException(e);
                if (x == null)
                {
                    SystemException(reply, new Corba.UNKNOWN($"undeclared {e.GetType().Name}", 0, Corba.CompletionStatus.COMPLETED_MAYBE));
                    return;
                }
                byte[] any = CdrAny.EncodeException(x, e, le);
                fixed (byte* p = any)
                {
                    Native.Rtmc.Check(Native.Rtmc.rtmc_reply_set_user_exception(reply, p, (nuint)any.Length, le ? 1 : 0));
                }
                return;
            }
            catch (Corba.SystemException e)
            {
                SystemException(reply, e);
                return;
            }
            catch (Exception e)
            {
                component.Report($"{servant.GetType().Name}.{op.Name}", e);
                SystemException(reply, new Corba.UNKNOWN(e.Message, 0, Corba.CompletionStatus.COMPLETED_MAYBE));
                return;
            }
            if (op.Oneway)
            {
                return;
            }

            object? result = null;
            var outs = new object?[n];
            Cdr.Read(body, i =>
            {
                if (op.Result != null)
                {
                    result = op.ReadResult!(i);
                }
                for (int k = 0; k < n; k++)
                {
                    if (op.Parameters[k].Mode != Corba.ParameterMode.PARAM_IN)
                    {
                        outs[k] = op.Parameters[k].Read(i);
                    }
                }
            }, le);
            if (op.Result != null)
            {
                byte[] any = CdrAny.Encode(op.Result, op.WriteResult!, result, le);
                fixed (byte* p = any)
                {
                    Native.Rtmc.Check(Native.Rtmc.rtmc_reply_set_result(reply, p, (nuint)any.Length, le ? 1 : 0));
                }
            }
            for (int k = 0; k < n; k++)
            {
                Parameter prm = op.Parameters[k];
                if (prm.Mode == Corba.ParameterMode.PARAM_IN)
                {
                    continue;
                }
                byte[] any = CdrAny.Encode(prm.Type, prm.Write, outs[k], le);
                fixed (byte* p = any)
                {
                    Native.Rtmc.Check(Native.Rtmc.rtmc_reply_set_out(reply, (uint)k, p, (nuint)any.Length, le ? 1 : 0));
                }
            }
        }

        internal static void SystemException(nint reply, Corba.SystemException e) =>
            Native.Rtmc.rtmc_reply_set_system_exception(reply, e._id(), e.minor, (int)e.completed);

        internal void Report(string where, Exception e) => component.Report(where, e);
    }

    internal static unsafe class ServiceCallbacks
    {
        [UnmanagedCallersOnly]
        internal static int Dispatch(nint user, uint index, RtmcBytes* args, uint argCount, int littleEndian, nint reply)
        {
            var p = (Provider)GCHandle.FromIntPtr(user).Target!;
            try
            {
                p.Dispatch(index, args, argCount, littleEndian != 0, reply);
            }
            catch (Corba.SystemException e)
            {
                // A value that does not fit its type, on the way in or out.
                Provider.SystemException(reply, e);
            }
            catch (Exception e)
            {
                p.Report("request", e);
                Provider.SystemException(reply, new Corba.UNKNOWN(e.Message, 0, Corba.CompletionStatus.COMPLETED_MAYBE));
            }
            return 0;
        }

        [UnmanagedCallersOnly]
        internal static void Release(nint user)
        {
            GCHandle.FromIntPtr(user).Free();
        }
    }

    /// <summary>What calls a required interface through librtmc (DII on the
    /// C++ side).</summary>
    internal sealed unsafe class ConsumerCore
    {
        private readonly RTObject owner;
        private readonly nint handle;

        internal ConsumerCore(RTObject owner, nint handle, ServiceInterface iface)
        {
            this.owner = owner;
            this.handle = handle;
            Interface = iface;
        }

        internal ServiceInterface Interface { get; }

        private nint Handle
        {
            get
            {
                if (!owner.IsAlive)
                {
                    throw new RtmcException(Status.BAD_STATE, $"the component of the {Interface.RepositoryId} consumer is gone");
                }
                return handle;
            }
        }

        internal bool IsConnected => Native.Rtmc.rtmc_consumer_is_connected(Handle) != 0;

        /// <summary>Calls an operation: args has a value for each parameter (in
        /// and inout ones; out ones are ignored). Returns the result, and puts
        /// the out and inout values into args.</summary>
        internal object? Invoke(Operation op, object?[] args)
        {
            int index = Interface.IndexOf(op.Name);
            if (index < 0)
            {
                throw new Corba.BAD_OPERATION(op.Name, 0, Corba.CompletionStatus.COMPLETED_NO);
            }
            int n = op.Parameters.Count;
            if (args.Length != n)
            {
                throw new ArgumentException($"{op.Name}: {args.Length} arguments for {n}");
            }
            bool le = BitConverter.IsLittleEndian;
            nint call;
            int st;
            using (var arena = new NativeArena())
            {
                var list = arena.Array<RtmcBytes>(n);
                for (int i = 0; i < n; i++)
                {
                    Parameter p = op.Parameters[i];
                    if (p.Mode != Corba.ParameterMode.PARAM_OUT)
                    {
                        list[i] = arena.Bytes(CdrAny.Encode(p.Type, p.Write, args[i], le));
                    }
                }
                st = Native.Rtmc.rtmc_consumer_invoke(Handle, (uint)index, list, (uint)n, le ? 1 : 0, &call);
            }
            if (st == Status.BAD_STATE)
            {
                throw new NotConnectedException($"{Interface.RepositoryId} is not connected");
            }
            Native.Rtmc.Check(st);
            try
            {
                switch (Native.Rtmc.rtmc_call_outcome(call))
                {
                    case Native.Rtmc.CALL_OK:
                    {
                        if (op.Oneway)
                        {
                            return null;
                        }
                        object? result = null;
                        RtmcBytes b;
                        if (op.Result != null)
                        {
                            Native.Rtmc.Check(Native.Rtmc.rtmc_call_result(call, &b));
                            result = CdrAny.Decode(op.ReadResult!, new ReadOnlySpan<byte>(b.data, checked((int)b.len)), le);
                        }
                        for (int i = 0; i < n; i++)
                        {
                            Parameter p = op.Parameters[i];
                            if (p.Mode == Corba.ParameterMode.PARAM_IN)
                            {
                                continue;
                            }
                            Native.Rtmc.Check(Native.Rtmc.rtmc_call_out(call, (uint)i, &b));
                            args[i] = CdrAny.Decode(p.Read, new ReadOnlySpan<byte>(b.data, checked((int)b.len)), le);
                        }
                        return result;
                    }
                    case Native.Rtmc.CALL_USER_EXCEPTION:
                    {
                        RtmcBytes b;
                        Native.Rtmc.Check(Native.Rtmc.rtmc_call_user_exception(call, &b));
                        throw CdrAny.DecodeException(op, new ReadOnlySpan<byte>(b.data, checked((int)b.len)), le);
                    }
                    default:
                    {
                        byte* id;
                        uint minor;
                        int completed;
                        Native.Rtmc.Check(Native.Rtmc.rtmc_call_system_exception(call, &id, &minor, &completed));
                        throw CdrAny.SystemException(Marshal.PtrToStringUTF8((nint)id) ?? "", minor, (Corba.CompletionStatus)completed);
                    }
                }
            }
            finally
            {
                Native.Rtmc.rtmc_call_free(call);
            }
        }
    }

    /// <summary>A required interface of a service port
    /// (CorbaConsumer&lt;T&gt;): Ptr has the methods of T and calls the
    /// provider the port is connected to.</summary>
    public sealed class CorbaConsumer<T> where T : class
    {
        private readonly ConsumerCore core;

        internal CorbaConsumer(ConsumerCore core)
        {
            this.core = core;
            Ptr = ConsumerProxy.Create<T>(core);
        }

        /// <summary>The methods of the interface; a call with no provider
        /// connected is NotConnectedException.</summary>
        public T Ptr { get; }

        /// <summary>true when a provider is connected.</summary>
        public bool IsConnected => core.IsConnected;

        public ServiceInterface Interface => core.Interface;

        /// <summary>Calls an operation by its IDL name with the values of its
        /// parameters (out ones ignored), and gives the result; the out and
        /// inout values are put into args.</summary>
        public object? Invoke(string operation, params object?[] args)
        {
            int i = core.Interface.IndexOf(operation);
            if (i < 0)
            {
                throw new Corba.BAD_OPERATION(operation, 0, Corba.CompletionStatus.COMPLETED_NO);
            }
            return core.Invoke(core.Interface.Operations[i], args);
        }
    }

    /// <summary>The implementation of a consumer's interface: each method
    /// calls the operation of its name.</summary>
    public class ConsumerProxy : DispatchProxy
    {
        private ConsumerCore core = null!;
        private readonly Dictionary<MethodInfo, Operation> map = new();

        internal static T Create<T>(ConsumerCore core) where T : class
        {
            if (!typeof(T).IsInterface)
            {
                throw new ArgumentException($"{typeof(T).FullName} is not an interface (I<Name>Operations expected)");
            }
            T proxy = Create<T, ConsumerProxy>();
            ((ConsumerProxy)(object)proxy).core = core;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            ArgumentNullException.ThrowIfNull(method);
            Operation op;
            lock (map)
            {
                if (!map.TryGetValue(method, out op!))
                {
                    op = Find(method);
                    map[method] = op;
                }
            }
            return core.Invoke(op, args ?? Array.Empty<object?>());
        }

        private Operation Find(MethodInfo m)
        {
            ServiceInterface iface = core.Interface;
            string name = m.Name;
            int i = iface.IndexOf(name);
            // An attribute's property: get_x / set_x are _get_x / _set_x.
            if (i < 0 && m.IsSpecialName)
            {
                i = iface.IndexOf("_" + name);
            }
            if (i < 0)
            {
                for (int k = 0; k < iface.Operations.Count; k++)
                {
                    if (string.Equals(iface.Operations[k].Name.Replace("_", ""), name.Replace("_", ""), StringComparison.OrdinalIgnoreCase))
                    {
                        i = k;
                        break;
                    }
                }
            }
            if (i < 0)
            {
                throw new Corba.BAD_OPERATION($"{iface.RepositoryId} has no operation for {m.Name}", 0, Corba.CompletionStatus.COMPLETED_NO);
            }
            return iface.Operations[i];
        }
    }
}
