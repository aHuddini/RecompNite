using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using RecompNite.Launch;

namespace RecompNite.Tests.Launch
{
    [TestFixture]
    public class PrepareRunnerTests
    {
        private sealed class Collect : IProgress<(double? Fraction, string Text)>
        {
            public readonly List<(double? Fraction, string Text)> Items = new List<(double? Fraction, string Text)>();
            public void Report((double? Fraction, string Text) value) { lock (Items) Items.Add(value); }
        }

        private static PreparePlan Cmd(string args, TimeSpan? timeout = null) => new PreparePlan
        {
            Program = Environment.GetEnvironmentVariable("ComSpec"),
            Arguments = args,
            Env = new Dictionary<string, string>(),
            WorkingDir = Environment.CurrentDirectory,
            Timeout = timeout
        };

        [Test]
        public async Task Prepare_ParsesProgressLines()
        {
            var progress = new Collect();

            var result = await PrepareRunner.RunAsync(Cmd("/c echo progress 0.5 Unpacking"), progress, CancellationToken.None);

            Assert.AreEqual(0, result.ExitCode);
            Assert.IsFalse(result.TimedOut);
            CollectionAssert.Contains(progress.Items, ((double?)0.5, "Unpacking"));
        }

        [Test]
        public async Task Prepare_NonZeroExit_KeepsTheLastLines()
        {
            var result = await PrepareRunner.RunAsync(Cmd("/c echo it broke& exit 3"), new Collect(), CancellationToken.None);

            Assert.AreEqual(3, result.ExitCode);
            StringAssert.Contains("it broke", result.LastLines);
        }

        [Test]
        public async Task Prepare_KeepsOnlyTheLastTwentyLines()
        {
            var result = await PrepareRunner.RunAsync(Cmd("/c for /l %i in (1,1,50) do @echo line%i"), new Collect(), CancellationToken.None);

            var lines = result.LastLines.Split('\n');
            Assert.AreEqual(20, lines.Length);
            Assert.AreEqual("line50", lines[19].Trim());
            Assert.AreEqual("line31", lines[0].Trim());
        }

        [Test]
        public async Task Prepare_PastItsTimeout_IsKilledWithItsChildren()
        {
            var clock = Stopwatch.StartNew();

            // ping is a child of cmd and holds the output open; only a tree kill ends this quickly
            var result = await PrepareRunner.RunAsync(Cmd("/c ping -n 60 127.0.0.1", TimeSpan.FromSeconds(1)), new Collect(), CancellationToken.None);

            Assert.IsTrue(result.TimedOut);
            Assert.Less(clock.Elapsed, TimeSpan.FromSeconds(4));
        }

        [Test]
        public void Prepare_Cancelled_KillsTheTreeAndThrows()
        {
            var clock = Stopwatch.StartNew();
            using (var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(700)))
            {
                Assert.ThrowsAsync<OperationCanceledException>(async () =>
                    await PrepareRunner.RunAsync(Cmd("/c ping -n 60 127.0.0.1"), new Collect(), cts.Token));
            }
            Assert.Less(clock.Elapsed, TimeSpan.FromSeconds(4));
        }
    }
}
