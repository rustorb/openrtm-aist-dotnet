using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenRTM;
using Xunit;
using static OpenRTM.Tests.TestManager;

namespace OpenRTM.Tests
{
    public enum Mode { Slow, Fast }

    public sealed class Counter : DataFlowComponentBase
    {
        public static readonly Dictionary<string, string> Spec = new()
        {
            ["implementation_id"] = "Counter", ["type_name"] = "Counter", ["description"] = "test",
            ["version"] = "1.0.0", ["vendor"] = "test", ["category"] = "test", ["activity_type"] = "PERIODIC",
            ["kind"] = "DataFlowComponent", ["max_instance"] = "10", ["language"] = "C#", ["lang_type"] = "compile",
            ["conf.default.gain"] = "3", ["conf.default.label"] = "a", ["conf.default.flags"] = "1,2",
            ["conf.default.mode"] = "fast", ["conf.other.gain"] = "7",
        };

        public readonly BlockingCollection<string> Events = new();
        public readonly ConcurrentQueue<(string, string)> Updates = new();
        public volatile int Executed;
        public Parameter<int> Gain;
        public Parameter<string> Label;
        public Parameter<int[]> Flags;
        public Parameter<double> Ratio;
        public Parameter<bool> Verbose;
        public Parameter<Mode> ModeParam;

        public override ReturnCode OnInitialize()
        {
            Events.Add("initialize");
            Gain = BindParameter("gain", 1);
            Label = BindParameter("label", "x");
            Flags = BindParameter("flags", new[] { 0 });
            Ratio = BindParameter("ratio", 0.5);
            Verbose = BindParameter("verbose", false);
            ModeParam = BindParameter("mode", Mode.Slow);
            return ReturnCode.RtcOk;
        }

        public override ReturnCode OnActivated(int ecId)
        {
            Events.Add($"activated {ecId}");
            return ReturnCode.RtcOk;
        }

        public override ReturnCode OnExecute(int ecId)
        {
            Executed++;
            return ReturnCode.RtcOk;
        }

        public override ReturnCode OnDeactivated(int ecId)
        {
            Events.Add("deactivated");
            return ReturnCode.RtcOk;
        }

        public override ReturnCode OnFinalize()
        {
            Events.Add("finalize");
            return ReturnCode.RtcOk;
        }

        public override void OnConfigUpdate(string name, string value) => Updates.Enqueue((name, value));
    }

    /// <summary>Fails in OnActivated: the component goes to the error
    /// state.</summary>
    public sealed class Faulty : DataFlowComponentBase
    {
        public override ReturnCode OnActivated(int ecId) => throw new InvalidOperationException("broken");
    }

    /// <summary>Throws in its constructor: the creation fails.</summary>
    public sealed class Unmakeable : DataFlowComponentBase
    {
        public Unmakeable() => throw new ArgumentException("no");
    }

    [Collection("manager")]
    public sealed class LifecycleTests
    {
        private static Manager M => TestManager.Manager;

        [Fact]
        public void Library()
        {
            Assert.Equal(0, Rtmc.AbiVersion.Major);
            Assert.True(Rtmc.AbiVersion.Minor >= 3);
            Assert.NotEmpty(Rtmc.OrbName);
            Assert.NotEmpty(Rtmc.OpenRtmVersion);
            Assert.Same(M, Manager.Instance);
            Assert.Same(M, Manager.Init(Array.Empty<string>()));
            Assert.Equal("NO", M.GetConfig("naming.enable"));
            Assert.True(M.IsRunning);
        }

        [Fact]
        public void Lifecycle()
        {
            var c = Assert.IsType<Counter>(M.CreateComponent("Counter?instance_name=counter1"));
            Assert.Same(M, c.Manager);
            Assert.Equal("counter1", c.InstanceName);
            Assert.Same(c, M.GetComponent("counter1"));
            Assert.StartsWith("IOR:", c.Ior);
            Assert.Equal("initialize", Pop(c.Events));
            Assert.Equal(LifeCycleState.Inactive, c.GetState());

            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
            c.Activate();
            Assert.Equal("activated 0", Pop(c.Events));
            Assert.True(WaitUntil(() => c.Executed >= 5), "OnExecute runs");
            Assert.Equal(LifeCycleState.Active, c.GetState());
            Assert.Equal(100.0, c.GetRate(), 3);
            c.SetRate(200.0);
            Assert.Equal(200.0, c.GetRate(), 3);

            c.Deactivate();
            Assert.Equal("deactivated", Pop(c.Events));
            Assert.True(WaitUntil(() => c.GetState() == LifeCycleState.Inactive));

            c.Exit();
            Assert.Equal("finalize", Pop(c.Events));
            Assert.True(WaitUntil(() => !c.IsAlive), "the component is destroyed");
            Assert.Null(M.GetComponent("counter1"));
            Assert.Throws<RtmcException>(() => c.InstanceName);
        }

        [Fact]
        public void Configuration()
        {
            var c = (Counter)M.CreateComponent("Counter?instance_name=counter2");
            Assert.Equal(3, c.Gain.Value);
            Assert.Equal("a", c.Label.Value);
            Assert.Equal(new[] { 1, 2 }, c.Flags.Value);
            Assert.Equal(0.5, c.Ratio.Value);
            Assert.False(c.Verbose.Value);
            Assert.Equal(Mode.Fast, c.ModeParam.Value);
            Assert.Equal(3, (int)c.Gain);
            Assert.Equal("3", c.GetParameter("gain"));
            Assert.Contains(("gain", "3"), c.Updates);
            Assert.Throws<RtmcException>(() => c.BindParameter("gain", 2));

            c.ActivateConfigSet("other");
            c.Activate();
            Assert.True(WaitUntil(() => c.Gain.Value == 7), "the other set's value");
            Assert.Contains(("gain", "7"), c.Updates);
            c.Deactivate();
            c.Exit();
            Assert.True(WaitUntil(() => !c.IsAlive));
        }

        [Fact]
        public void ErrorInLifecycle()
        {
            TextWriter err = Console.Error;
            var captured = new StringWriter();
            Console.SetError(captured);
            RTObject c = M.CreateComponent("Faulty?instance_name=faulty1");
            try
            {
                c.Activate();
                Assert.True(WaitUntil(() => c.GetState() == LifeCycleState.Error), "OnActivated threw: error state");
            }
            finally
            {
                Console.SetError(err);
            }
            Assert.Contains("broken", captured.ToString());
            c.Exit();
            Assert.True(WaitUntil(() => !c.IsAlive));
        }

        [Fact]
        public void FailedCreation()
        {
            TextWriter err = Console.Error;
            var captured = new StringWriter();
            Console.SetError(captured);
            try
            {
                Assert.Throws<RtmcException>(() => M.CreateComponent("Unmakeable"));
            }
            finally
            {
                Console.SetError(err);
            }
            Assert.Contains("no", captured.ToString());
        }

        [Fact]
        public void DeleteComponent()
        {
            var c = (Counter)M.CreateComponent("Counter?instance_name=counter3");
            Assert.Equal("initialize", Pop(c.Events));
            M.DeleteComponent("counter3");
            Assert.Equal("finalize", Pop(c.Events));
            Assert.True(WaitUntil(() => !c.IsAlive));
        }

        [Fact]
        public void LifecycleMask()
        {
            Assert.Equal(1u << 4, RTObject.LifecycleMask(typeof(Faulty)));
            uint mask = RTObject.LifecycleMask(typeof(Counter));
            foreach (string m in new[] { "OnInitialize", "OnActivated", "OnExecute", "OnDeactivated", "OnFinalize" })
            {
                Assert.NotEqual(0u, mask & (1u << Array.IndexOf(RTObject.Lifecycle, m)));
            }
            Assert.Equal(0u, mask & (1u << Array.IndexOf(RTObject.Lifecycle, "OnStateUpdate")));
        }
    }
}
