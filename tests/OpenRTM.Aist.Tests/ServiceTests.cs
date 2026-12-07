using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Omg.Types;
using OpenRTM;
using RtmcDotnetTest;
using Xunit;
using static OpenRTM.Tests.TestManager;

namespace OpenRTM.Tests
{
    public sealed class CalcImpl : CalcPOA
    {
        private int notifiedCount;

        public override string name() => "calc";
        public override int add(int a, int b) => a + b;
        public override string echo(string s) => s;

        public override void swap(ref string s, out int len)
        {
            len = s.Length;
            s = new string(s.Reverse().ToArray());
        }

        public override Point mirror(Point p, out Point q)
        {
            q = new Point(-p.x, -p.y);
            return new Point(p.y, p.x);
        }

        public override ISequence<int> reverse(ISequence<int> s) => new Sequence<int>(Enumerable.Reverse(s));

        public override double divide(double a, double b)
        {
            if (b == 0)
            {
                throw new Failure("divide by zero", 7);
            }
            return a / b;
        }

        public override void notify(string msg) => Interlocked.Increment(ref notifiedCount);
        public override int notified() => Volatile.Read(ref notifiedCount);
        public override void fail_system() => throw new Corba.BAD_PARAM("bad", 42, Corba.CompletionStatus.COMPLETED_NO);
        public override void fail_dotnet() => throw new InvalidOperationException("a .NET error");
        public override int counter { get; set; }
    }

    public sealed class CalcProvider : DataFlowComponentBase
    {
        public readonly CalcImpl Servant = new();

        public override ReturnCode OnInitialize()
        {
            AddCorbaPort("calc").RegisterProvider<ICalcOperations>("calc", "RtmcDotnetTest::Calc", Servant);
            return ReturnCode.RtcOk;
        }
    }

    public sealed class CalcConsumer : DataFlowComponentBase
    {
        public CorbaConsumer<ICalcOperations> Calc;
        public CorbaConsumer<ICalcOperations> Lonely;
        public readonly BlockingCollection<int> Results = new();
        private int calls;

        public override ReturnCode OnInitialize()
        {
            Calc = AddCorbaPort("calc").RegisterConsumer<ICalcOperations>("calc", "RtmcDotnetTest::Calc");
            Lonely = AddCorbaPort("lonely").RegisterConsumer<ICalcOperations>("calc", "RtmcDotnetTest::Calc");
            return ReturnCode.RtcOk;
        }

        /// <summary>Calls the provider from the execution context's
        /// thread.</summary>
        public override ReturnCode OnExecute(int ecId)
        {
            if (calls < 5)
            {
                Results.Add(Calc.Ptr.add(calls, 1));
                calls++;
            }
            return ReturnCode.RtcOk;
        }
    }

    [Collection("manager")]
    public sealed class ServiceTests
    {
        private static CalcProvider Provider => Get<CalcProvider>("provider0");
        private static CalcConsumer Consumer => Get<CalcConsumer>("consumer0");
        private static ICalcOperations Calc => Consumer.Calc.Ptr;

        public ServiceTests()
        {
            // As in C++, a provided interface serves while its component is
            // active.
            if (Provider.GetState() != LifeCycleState.Active)
            {
                Provider.Activate();
                Assert.True(WaitUntil(() => Provider.GetState() == LifeCycleState.Active));
            }
        }

        [Fact]
        public void Connected()
        {
            Assert.True(Consumer.Calc.IsConnected);
            Assert.False(Consumer.Lonely.IsConnected);
            Assert.Equal("IDL:RtmcDotnetTest/Calc:1.0", Consumer.Calc.Interface.RepositoryId);
            Assert.Equal(new[] { "IDL:RtmcDotnetTest/Base:1.0" }, Consumer.Calc.Interface.BaseIds);
        }

        [Fact]
        public void Calls()
        {
            Assert.Equal("calc", Calc.name());
            Assert.Equal(5, Calc.add(2, 3));
            Assert.Equal(-7, Calc.add(-10, 3));
            Assert.Equal("héllo wörld", Calc.echo("héllo wörld"));
            string s = "abc";
            Calc.swap(ref s, out int len);
            Assert.Equal("cba", s);
            Assert.Equal(3, len);
            Point q = Calc.mirror(new Point(1.5, -2.0), out Point r);
            Assert.Equal(new Point(-2.0, 1.5), q);
            Assert.Equal(new Point(-1.5, 2.0), r);
            Assert.Equal(new[] { 3, 2, 1 }, Calc.reverse(new Sequence<int> { 1, 2, 3 }));
            Assert.Empty(Calc.reverse(new Sequence<int>()));
            Assert.Equal(2.5, Calc.divide(5.0, 2.0));
        }

        [Fact]
        public void InvokeByName()
        {
            Assert.Equal(9, Consumer.Calc.Invoke("add", 4, 5));
            object[] args = { "xyz", null };
            Consumer.Calc.Invoke("swap", args);
            Assert.Equal("zyx", args[0]);
            Assert.Equal(3, args[1]);
        }

        [Fact]
        public void AfterGarbageCollection()
        {
            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            Assert.Equal(3, Calc.add(1, 2));
            Assert.Equal("calc", Calc.name());
        }

        [Fact]
        public void Attribute()
        {
            Calc.counter = 41;
            Assert.Equal(41, Calc.counter);
            Assert.Equal(41, Provider.Servant.counter);
        }

        [Fact]
        public void UserException()
        {
            var e = Assert.Throws<Failure>(() => Calc.divide(1.0, 0.0));
            Assert.Equal("divide by zero", e.reason);
            Assert.Equal(7, e.code);
        }

        [Fact]
        public void SystemException()
        {
            var e = Assert.Throws<Corba.BAD_PARAM>(() => Calc.fail_system());
            Assert.Equal(42u, e.minor);
            Assert.Equal(Corba.CompletionStatus.COMPLETED_NO, e.completed);
        }

        [Fact]
        public void DotnetError()
        {
            TextWriter err = Console.Error;
            var captured = new StringWriter();
            Console.SetError(captured);
            try
            {
                Assert.Throws<Corba.UNKNOWN>(() => Calc.fail_dotnet());
            }
            finally
            {
                Console.SetError(err);
            }
            Assert.Contains("a .NET error", captured.ToString());
        }

        [Fact]
        public void Oneway()
        {
            int before = Calc.notified();
            for (int i = 0; i < 3; i++)
            {
                Calc.notify($"n{i}");
            }
            Assert.True(WaitUntil(() => Calc.notified() == before + 3));
        }

        [Fact]
        public void InactiveProvider()
        {
            Provider.Deactivate();
            try
            {
                Assert.True(WaitUntil(() => Provider.GetState() == LifeCycleState.Inactive));
                Assert.Throws<Corba.OBJECT_NOT_EXIST>(() => Calc.add(1, 2));
            }
            finally
            {
                Provider.Activate();
                Assert.True(WaitUntil(() => Provider.GetState() == LifeCycleState.Active));
            }
        }

        [Fact]
        public void NotConnected()
        {
            Assert.Throws<NotConnectedException>(() => Consumer.Lonely.Ptr.add(1, 2));
        }

        [Fact]
        public void BadArgument()
        {
            Assert.Throws<ArgumentException>(() => Consumer.Calc.Invoke("add", 1));
            Assert.Throws<Corba.BAD_OPERATION>(() => Consumer.Calc.Invoke("nothing"));
            Assert.Throws<Corba.BAD_PARAM>(() => Calc.mirror(null, out _));
        }

        [Fact]
        public async Task ConcurrentCalls()
        {
            var tasks = Enumerable.Range(0, 8).Select(t => Task.Run(() => Enumerable.Range(0, 50).Select(i => Calc.add(t, i)).ToArray())).ToArray();
            for (int t = 0; t < tasks.Length; t++)
            {
                Assert.Equal(Enumerable.Range(0, 50).Select(i => t + i), await tasks[t]);
            }
        }

        [Fact]
        public void CallFromExecutionContext()
        {
            Consumer.Activate();
            try
            {
                var got = Enumerable.Range(0, 5).Select(_ => Pop(Consumer.Results)).ToArray();
                Assert.Equal(new[] { 1, 2, 3, 4, 5 }, got);
            }
            finally
            {
                Consumer.Deactivate();
            }
        }
    }
}
