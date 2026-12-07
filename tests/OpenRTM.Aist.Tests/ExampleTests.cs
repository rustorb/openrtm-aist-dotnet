using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Examples;
using OpenRTM;
using Xunit;
using static OpenRTM.Tests.TestManager;

namespace OpenRTM.Tests
{
    /// <summary>The examples, connected in this process.</summary>
    [Collection("manager")]
    public sealed class ExampleTests
    {
        /// <summary>Runs OnExecute of the component once, on this thread, with
        /// the input as the console's; what it prints.</summary>
        private static string Execute(RTObject c, string input = "")
        {
            TextReader stdin = Console.In;
            TextWriter stdout = Console.Out;
            var output = new StringWriter();
            Console.SetIn(new StringReader(input));
            Console.SetOut(output);
            try
            {
                Assert.Equal(ReturnCode.RtcOk, c.OnExecute(0));
            }
            finally
            {
                Console.SetIn(stdin);
                Console.SetOut(stdout);
            }
            return output.ToString().Replace("\r\n", "\n");
        }

        [Fact]
        public void Console_()
        {
            var consoleIn = Get<ConsoleIn>("ConsoleIn0");
            var consoleOut = Get<ConsoleOut>("ConsoleOut0");
            Assert.Contains("Sending to subscriber: 42", Execute(consoleIn, "42\n"));
            Assert.True(WaitUntil(() => consoleOut.In.IsNew));
            Assert.Matches(@"^Received: 42 \(TimeStamp: \d+\[s\] \d+\[ns\]\)", Execute(consoleOut));
            Assert.Contains("Not a number: x", Execute(consoleIn, "x\n"));
        }

        [Fact]
        public void Seq()
        {
            string sent = Execute(Get<SeqOut>("SeqOut0"));
            Assert.Equal(SeqOut.Ports.Length, sent.Split('\n').Count(l => l.Trim().Length > 0));
            var seqIn = Get<SeqIn>("SeqIn0");
            Assert.True(WaitUntil(() => seqIn.AllNew));
            string got = Execute(seqIn);
            foreach (string name in SeqOut.Ports)
            {
                string s = Regex.Match(sent, $"^{name} +(.*)$", RegexOptions.Multiline).Groups[1].Value;
                string r = Regex.Match(got, $"^{name} +(.*)$", RegexOptions.Multiline).Groups[1].Value;
                Assert.False(string.IsNullOrEmpty(s), name);
                Assert.Equal(s, r);
            }
        }

        [Fact]
        public void MyService()
        {
            var provider = Get<MyServiceProvider>("MyServiceProvider0");
            var consumer = Get<MyServiceConsumer>("MyServiceConsumer0");
            provider.Activate();
            try
            {
                Assert.True(WaitUntil(() => provider.GetState() == LifeCycleState.Active));
                Assert.Contains("echo() finished: hello", Execute(consumer, "echo hello\n"));
                Execute(consumer, "set_value 1.5\n");
                Assert.Contains("Current remote value: 1.5", Execute(consumer, "get_value\n"));
                Assert.Matches("(?m)^hello$", Execute(consumer, "get_echo_history\n"));
                Assert.Matches(@"(?m)^1\.5$", Execute(consumer, "get_value_history\n"));
            }
            finally
            {
                provider.Deactivate();
            }
        }
    }
}
