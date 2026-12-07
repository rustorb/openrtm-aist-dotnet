// Data ports: values of IDL types cross librtmc as CDR bytes, which
// rustorb's Rustorb.Cdr converts with the code rustorb-idl -bcsharp
// generates (the read and write of <Type>Helper).
//
// Licensed under MIT OR Apache-2.0.

using System;
using System.Reflection;
using System.Runtime.InteropServices;
using Rustorb;
using OpenRTM.Native;

namespace OpenRTM
{
    /// <summary>An IDL type of a data port: its TypeCode and how its values
    /// are read and written (the type(), read and write of its generated
    /// helper).</summary>
    public sealed class DataType<T>
    {
        private static DataType<T>? found;

        public DataType(Corba.TypeCode type, Func<CdrInput, T> read, Action<CdrOutput, T> write)
        {
            Type = type ?? throw new ArgumentNullException(nameof(type));
            Read = read ?? throw new ArgumentNullException(nameof(read));
            Write = write ?? throw new ArgumentNullException(nameof(write));
            RepositoryId = type.id();
        }

        public Corba.TypeCode Type { get; }
        public Func<CdrInput, T> Read { get; }
        public Action<CdrOutput, T> Write { get; }

        /// <summary>The repository id ("IDL:RTC/TimedLong:1.0"), which becomes
        /// the port's dataport.data_type.</summary>
        public string RepositoryId { get; }

        /// <summary>The data type of T from its helper class (T's name with
        /// Helper, in its namespace and assembly, as rustorb-idl -bcsharp
        /// writes it: RTC.TimedLongHelper for RTC.TimedLong).</summary>
        public static DataType<T> Of()
        {
            var f = found;
            if (f != null)
            {
                return f;
            }
            System.Type t = typeof(T);
            System.Type helper = t.Assembly.GetType(t.FullName + "Helper")
                ?? throw new ArgumentException($"{t.FullName} has no helper class {t.FullName}Helper (a type from rustorb-idl -bcsharp expected)");
            MethodInfo type = helper.GetMethod("type", BindingFlags.Public | BindingFlags.Static, System.Type.EmptyTypes)
                ?? throw new ArgumentException($"{helper.FullName} has no type()");
            MethodInfo read = helper.GetMethod("read", BindingFlags.Public | BindingFlags.Static, new[] { typeof(CdrInput) })
                ?? throw new ArgumentException($"{helper.FullName} has no read(CdrInput)");
            MethodInfo write = helper.GetMethod("write", BindingFlags.Public | BindingFlags.Static, new[] { typeof(CdrOutput), t })
                ?? throw new ArgumentException($"{helper.FullName} has no write(CdrOutput, {t.Name})");
            f = new DataType<T>((Corba.TypeCode)type.Invoke(null, null)!,
                                read.CreateDelegate<Func<CdrInput, T>>(),
                                write.CreateDelegate<Action<CdrOutput, T>>());
            found = f;
            return f;
        }
    }

    /// <summary>What InPort and OutPort share.</summary>
    public abstract class DataPortBase : IPortBase
    {
        private protected readonly RTObject owner;
        private readonly nint handle;

        private protected DataPortBase(RTObject owner, nint handle, string name)
        {
            this.owner = owner;
            this.handle = handle;
            Name = name;
        }

        public string Name { get; }

        private protected nint Handle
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

        void IPortBase.Detach()
        {
        }
    }

    /// <summary>An InPort (InPort&lt;T&gt;): Read gives the next value from the
    /// connector.</summary>
    public sealed unsafe class InPort<T> : DataPortBase
    {
        internal InPort(RTObject owner, nint handle, string name, DataType<T> type) : base(owner, handle, name)
        {
            DataType = type;
        }

        public DataType<T> DataType { get; }

        /// <summary>Reads one value from the named connector (the first one
        /// when null); false when there was none to read (no connector, the
        /// buffer empty or timed out, a failed pull). As in C++, the default
        /// ring buffer gives its last value again when it has no new one:
        /// check IsNew first to read only new values.</summary>
        public bool TryRead(out T value, string? connector = null)
        {
            byte* data;
            nuint len;
            int le, got;
            Native.Rtmc.Check(Native.Rtmc.rtmc_inport_read(Handle, connector, &data, &len, &le, &got));
            if (got == 0)
            {
                value = default!;
                return false;
            }
            value = Cdr.Decode(DataType.Read, new ReadOnlySpan<byte>(data, checked((int)len)), le != 0);
            return true;
        }

        /// <summary>The value read from the named connector (the first one when
        /// null), or default (null for a struct) when there was none.</summary>
        public T? Read(string? connector = null) => TryRead(out T v, connector) ? v : default;

        /// <summary>Whether the connector's buffer has unread data.</summary>
        public bool IsNew => Native.Rtmc.rtmc_inport_is_new(Handle) != 0;

        public bool IsEmpty => Native.Rtmc.rtmc_inport_is_empty(Handle) != 0;

        public int ConnectorCount => (int)Native.Rtmc.rtmc_inport_connector_count(Handle);
    }

    /// <summary>An OutPort (OutPort&lt;T&gt;): Write sends a value to every
    /// connector.</summary>
    public sealed unsafe class OutPort<T> : DataPortBase
    {
        internal OutPort(RTObject owner, nint handle, string name, DataType<T> type) : base(owner, handle, name)
        {
            DataType = type;
        }

        public DataType<T> DataType { get; }

        /// <summary>Writes the value to every connector: true when every one
        /// took it, false without connectors or when one failed. A value that
        /// does not fit its type is Corba.MARSHAL.</summary>
        public bool Write(T value)
        {
            bool native = BitConverter.IsLittleEndian;
            var w = new Writing(value, DataType, Cdr.Encode(DataType.Write, value, native), native);
            GCHandle h = GCHandle.Alloc(w);
            try
            {
                int ok;
                int st = Native.Rtmc.rtmc_outport_write(Handle, &DataPortCallbacks.Encode, GCHandle.ToIntPtr(h), &ok);
                if (w.Error != null)
                {
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(w.Error).Throw();
                }
                Native.Rtmc.Check(st);
                return ok != 0;
            }
            finally
            {
                h.Free();
            }
        }

        public int ConnectorCount => (int)Native.Rtmc.rtmc_outport_connector_count(Handle);

        private sealed class Writing : IEncoding
        {
            private readonly T value;
            private readonly DataType<T> type;
            private readonly byte[] nativeBytes;
            private readonly bool nativeLittleEndian;

            internal Writing(T value, DataType<T> type, byte[] nativeBytes, bool nativeLittleEndian)
            {
                this.value = value;
                this.type = type;
                this.nativeBytes = nativeBytes;
                this.nativeLittleEndian = nativeLittleEndian;
            }

            public Exception? Error { get; set; }

            public byte[] Bytes(bool littleEndian) =>
                littleEndian == nativeLittleEndian ? nativeBytes : Cdr.Encode(type.Write, value, littleEndian);
        }
    }

    internal interface IEncoding
    {
        Exception? Error { get; set; }
        byte[] Bytes(bool littleEndian);
    }

    internal static unsafe class DataPortCallbacks
    {
        // Called by rtmc_outport_write, on the writing thread, for each byte
        // order the connectors use.
        [UnmanagedCallersOnly]
        internal static int Encode(nint ctx, int littleEndian, nint sink)
        {
            var w = (IEncoding)GCHandle.FromIntPtr(ctx).Target!;
            try
            {
                byte[] b = w.Bytes(littleEndian != 0);
                fixed (byte* p = b)
                {
                    return Native.Rtmc.rtmc_sink_write(sink, p, (nuint)b.Length) == Status.OK ? 0 : 1;
                }
            }
            catch (Exception e)
            {
                w.Error = e;
                return 1;
            }
        }
    }
}
