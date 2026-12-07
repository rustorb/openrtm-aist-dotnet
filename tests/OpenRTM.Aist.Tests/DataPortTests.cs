using System.Linq;
using Omg.Types;
using OpenRTM;
using Xunit;
using static OpenRTM.Tests.TestManager;

namespace OpenRTM.Tests
{
    public sealed class Writer : DataFlowComponentBase
    {
        public OutPort<RTC.TimedLong> Out;
        public OutPort<RTC.TimedDoubleSeq> Seq;
        public OutPort<RTC.TimedString> Str;
        public OutPort<RTC.TimedLong> Lonely;

        public override ReturnCode OnInitialize()
        {
            Out = AddOutPort<RTC.TimedLong>("out");
            Seq = AddOutPort<RTC.TimedDoubleSeq>("seq");
            Str = AddOutPort<RTC.TimedString>("str");
            Lonely = AddOutPort<RTC.TimedLong>("lonely");
            return ReturnCode.RtcOk;
        }
    }

    /// <summary>Passes what comes in to its OutPort, on the execution
    /// context's thread.</summary>
    public sealed class Echo : DataFlowComponentBase
    {
        private InPort<RTC.TimedLong> input;
        private OutPort<RTC.TimedLong> output;

        public override ReturnCode OnInitialize()
        {
            input = AddInPort<RTC.TimedLong>("in");
            output = AddOutPort<RTC.TimedLong>("out");
            return ReturnCode.RtcOk;
        }

        public override ReturnCode OnExecute(int ecId)
        {
            while (input.IsNew && input.TryRead(out RTC.TimedLong v))
            {
                v.data *= 10;
                output.Write(v);
            }
            return ReturnCode.RtcOk;
        }
    }

    public sealed class Reader : DataFlowComponentBase
    {
        public InPort<RTC.TimedLong> In;
        public InPort<RTC.TimedDoubleSeq> Seq;
        public InPort<RTC.TimedString> Str;
        public InPort<RTC.TimedLong> Lonely;

        public override ReturnCode OnInitialize()
        {
            In = AddInPort<RTC.TimedLong>("in");
            Seq = AddInPort<RTC.TimedDoubleSeq>("seq");
            Str = AddInPort<RTC.TimedString>("str");
            Lonely = AddInPort<RTC.TimedLong>("lonely");
            return ReturnCode.RtcOk;
        }
    }

    [Collection("manager")]
    public sealed class DataPortTests
    {
        private static Writer Writer => Get<Writer>("writer0");
        private static Reader Reader => Get<Reader>("reader0");

        [Fact]
        public void Connected()
        {
            Assert.Equal(1, Writer.Out.ConnectorCount);
            Assert.Equal(1, Reader.In.ConnectorCount);
            Assert.Equal(0, Writer.Lonely.ConnectorCount);
            Assert.Equal(0, Reader.Lonely.ConnectorCount);
            Assert.Equal("out", Writer.Out.Name);
            Assert.Equal("IDL:RTC/TimedLong:1.0", Writer.Out.DataType.RepositoryId);
        }

        [Fact]
        public void PushThroughExecutionContext()
        {
            var echo = Get<Echo>("echo0");
            echo.Activate();
            try
            {
                var sent = Enumerable.Range(1, 20).Select(i => new RTC.TimedLong(new RTC.Time((uint)i, 500), i)).ToList();
                var got = new System.Collections.Generic.List<RTC.TimedLong>();
                foreach (var v in sent)
                {
                    Assert.True(Writer.Out.Write(v));
                    Assert.True(WaitUntil(() => Reader.In.IsNew), $"sample {v.data} arrives");
                    while (Reader.In.IsNew && Reader.In.TryRead(out var r))
                    {
                        got.Add(r);
                    }
                }
                Assert.Equal(sent.Select(v => v.data * 10), got.Select(v => v.data));
                Assert.Equal(sent.Select(v => v.tm), got.Select(v => v.tm));
            }
            finally
            {
                echo.Deactivate();
            }
        }

        [Fact]
        public void BigEndianConnector()
        {
            var v = new RTC.TimedDoubleSeq(RtcTime.Now(), new Sequence<double> { 1.5, -2.25, 1e300 });
            Assert.True(Writer.Seq.Write(v));
            Assert.True(WaitUntil(() => Reader.Seq.IsNew));
            RTC.TimedDoubleSeq got = Reader.Seq.Read();
            Assert.NotNull(got);
            Assert.Equal(v.data, got.data);
            Assert.Equal(v.tm, got.tm);
        }

        [Fact]
        public void Pull()
        {
            Assert.True(Writer.Str.Write(new RTC.TimedString(new RTC.Time(0, 0), "héllo")));
            RTC.TimedString got = Reader.Str.Read();
            Assert.NotNull(got);
            Assert.Equal("héllo", got.data);
        }

        [Fact]
        public void Unconnected()
        {
            Assert.False(Writer.Lonely.Write(new RTC.TimedLong(new RTC.Time(0, 0), 1)));
            Assert.True(Reader.Lonely.IsEmpty);
            Assert.False(Reader.Lonely.IsNew);
            Assert.Null(Reader.Lonely.Read());
            Assert.False(Reader.Lonely.TryRead(out _));
        }

        [Fact]
        public void BadValue()
        {
            // A struct member that is null cannot be written (rustorb: BAD_PARAM).
            Assert.Throws<Corba.BAD_PARAM>(() => Writer.Out.Write(new RTC.TimedLong(null, 2)));
            Assert.Throws<Corba.BAD_PARAM>(() => Writer.Out.Write(null));
        }
    }
}
