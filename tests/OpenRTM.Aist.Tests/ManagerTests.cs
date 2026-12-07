using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Xunit;

namespace OpenRTM.Tests
{
    /// <summary>The manager's own life, in ManagerProgram processes.</summary>
    public sealed partial class ManagerTests
    {
        [LibraryImport("libc", EntryPoint = "kill", SetLastError = true)]
        private static partial int Kill(int pid, int signal);

        private const int SIGINT = 2;

        private static (string Output, int ExitCode) RunProgram(string mode, bool interrupt = false)
        {
            string dll = Path.Combine(AppContext.BaseDirectory, "ManagerProgram.dll");
            var psi = new ProcessStartInfo("dotnet")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            psi.ArgumentList.Add(dll);
            psi.ArgumentList.Add(mode);
            using var p = Process.Start(psi)!;
            var output = new StringBuilder();
            var stderr = p.StandardError.ReadToEndAsync();
            if (interrupt)
            {
                string line;
                while ((line = p.StandardOutput.ReadLine()) != null && line != "ready")
                {
                    output.Append(line).Append('\n');
                }
                System.Threading.Thread.Sleep(1000); // into Run
                Assert.Equal(0, Kill(p.Id, SIGINT));
            }
            output.Append(p.StandardOutput.ReadToEnd());
            if (!p.WaitForExit(20000))
            {
                p.Kill();
                Assert.Fail($"{mode}: did not stop: {output}");
            }
            output.Append(stderr.Result);
            return (output.ToString().Replace("\r\n", "\n"), p.ExitCode);
        }

        [Fact]
        public void TerminateFromAnotherThread()
        {
            var (output, code) = RunProgram("terminate");
            Assert.True(code == 0, output);
            Assert.Equal("activated\nfinalized\nstopped\n", output);
        }

        [Fact]
        public void InterruptStopsABlockingRun()
        {
            if (OperatingSystem.IsWindows())
            {
                return;
            }
            var (output, code) = RunProgram("block", interrupt: true);
            Assert.True(code == 0, output);
            Assert.Equal("activated\nfinalized\nstopped\n", output);
        }

        [Fact]
        public void RunningManagerStopsAtExit()
        {
            var (output, code) = RunProgram("leave");
            Assert.True(code == 0, output);
            Assert.EndsWith("stopped\nfinalized\n", output);
        }
    }
}
