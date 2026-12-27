using System;
using System.Diagnostics;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ExecutionPlan.Tests
{
    // ExecutionPlan.Viewer.exe itself, started on a sample (TheApp); its window shows for a few seconds. The diagram
    // (clicks, folding, tooltips) is tested without a window in NativeDiagramTests. Category Live:
    // /TestCaseFilter:"TestCategory!=Live" leaves them out
    [TestClass]
    public class LiveTests
    {
        // One process per user: a second start hands its plan to the running application and ends at once; one without a
        // plan asks it for a new window. A group of its own (--instance=...) leaves out an application the user has open
        [TestMethod, TestCategory("Live")]
        public void SecondStart_HandsItsPlanToTheRunningApplication()
        {
            var group = "--instance=test-" + Guid.NewGuid().ToString("N");
            using (var first = new TheApp(Samples.Actual, group))
            {
                first.WaitFor("diagram shown");
                var exe = AppUnderTest.ViewerExe();
                int Start(string plan)
                {
                    var clock = Stopwatch.StartNew();
                    using (var second = Process.Start(new ProcessStartInfo(exe, group + (plan == null ? "" : " \"" + Samples.PathOf(plan) + "\"")) { UseShellExecute = false }))
                    {
                        Assert.IsTrue(second.WaitForExit(10000), "the second start ends");
                        Assert.AreEqual(0, second.ExitCode, "and exits with 0");
                    }
                    return (int)clock.ElapsedMilliseconds;
                }
                bool Logged(string prefix, string what, int seconds)
                {
                    var until = DateTime.UtcNow.AddSeconds(seconds);
                    while (DateTime.UtcNow < until)
                    {
                        if (first.LogLines(prefix).Any(l => l.Contains(what))) return true;
                        System.Threading.Thread.Sleep(50);
                    }
                    return false;
                }

                var ms = Start(Samples.Estimated);
                Console.WriteLine("the second start handed its plan over and ended after " + ms + " ms");
                Assert.IsTrue(ms < 5000, "the second start ends at once (" + ms + " ms): it loads no window");
                Assert.IsTrue(Logged("plan opened", "SQL_2022_Estimated.sqlplan", 15), "the running application opened the plan: " + string.Join(" | ", first.LogLines("instance")));
                Assert.IsFalse(first.Process.HasExited, "and runs on");

                Assert.AreEqual(1, first.WindowCount, "the plan opened as a tab: no window more");
                Start(null);
                Assert.IsTrue(Logged("instance", "new window", 10), "a start without a plan asks for a new window");
                var windowUntil = DateTime.UtcNow.AddSeconds(10);
                while (first.WindowCount < 2 && DateTime.UtcNow < windowUntil) System.Threading.Thread.Sleep(50);
                Assert.AreEqual(2, first.WindowCount, "and gets it, in the same process");
            }
        }
    }
}
