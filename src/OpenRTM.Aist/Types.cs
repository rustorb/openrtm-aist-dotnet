// Return codes, states, log levels, errors and timestamps.
//
// Licensed under MIT OR Apache-2.0.

using System;
using OpenRTM.Native;

namespace OpenRTM
{
    /// <summary>RTC::ReturnCode_t.</summary>
    public enum ReturnCode
    {
        RtcOk = 0,
        RtcError = 1,
        BadParameter = 2,
        Unsupported = 3,
        OutOfResources = 4,
        PreconditionNotMet = 5,
    }

    /// <summary>RTC::LifeCycleState: the state of a component in an execution
    /// context.</summary>
    public enum LifeCycleState
    {
        Created = 0,
        Inactive = 1,
        Active = 2,
        Error = 3,
    }

    /// <summary>The levels of the component logger (RTC::Logger).</summary>
    public enum LogLevel
    {
        Fatal = 1,
        Error = 2,
        Warn = 3,
        Info = 4,
        Debug = 5,
        Trace = 6,
        Verbose = 7,
        Paranoid = 8,
    }

    /// <summary>A failed call into OpenRTM-aist (librtmc).</summary>
    public class RtmcException : Exception
    {
        public RtmcException(int status, string message) : base(message)
        {
            Status = status;
        }

        /// <summary>librtmc's rtmc_status: 1 bad parameter, 2 bad state, 3 not
        /// found, 4 no resource, 5 RTC error, 6 CORBA exception, 7 internal
        /// error.</summary>
        public int Status { get; }
    }

    /// <summary>A call through a required interface that no provider is
    /// connected to.</summary>
    public class NotConnectedException : RtmcException
    {
        public NotConnectedException(string message) : base(Native.Status.BAD_STATE, message)
        {
        }
    }

    /// <summary>The library and the OpenRTM-aist under it.</summary>
    public static unsafe class Rtmc
    {
        /// <summary>The ABI version of the loaded librtmc (major, minor).</summary>
        public static (int Major, int Minor) AbiVersion
        {
            get
            {
                uint v = Native.Rtmc.rtmc_abi_version();
                return ((int)(v >> 16), (int)(v & 0xffff));
            }
        }

        /// <summary>The OpenRTM-aist version librtmc was built against.</summary>
        public static string OpenRtmVersion =>
            System.Runtime.InteropServices.Marshal.PtrToStringUTF8((nint)Native.Rtmc.rtmc_openrtm_version()) ?? "";

        /// <summary>The ORB of that OpenRTM-aist ("omniORB", "rustorb", ...).</summary>
        public static string OrbName =>
            System.Runtime.InteropServices.Marshal.PtrToStringUTF8((nint)Native.Rtmc.rtmc_orb_name()) ?? "";
    }

    /// <summary>Timestamps of the RTC data types (their tm member).</summary>
    public static class RtcTime
    {
        /// <summary>The current time, as RTC.Time.</summary>
        public static RTC.Time Now()
        {
            long ticks = DateTime.UtcNow.Ticks - DateTime.UnixEpoch.Ticks;
            return new RTC.Time((uint)(ticks / TimeSpan.TicksPerSecond),
                                (uint)(ticks % TimeSpan.TicksPerSecond * 100));
        }
    }
}
