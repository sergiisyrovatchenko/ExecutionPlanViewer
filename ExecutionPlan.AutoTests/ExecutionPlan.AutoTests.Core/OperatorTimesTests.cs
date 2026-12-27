using Microsoft.VisualStudio.TestTools.UnitTesting;
using ExecutionPlan.Core;

namespace ExecutionPlan.Tests
{
    // OperatorTimes on operators made by hand; the parser's side is in ParserTests.CumulativeTimes_AddUpRightToLeft and
    // ParallelBranches_AddThreadZerosOffset_AndTheGatherDoesNotCountItTwice
    [TestClass]
    public class OperatorTimesTests
    {
        private static PlanOperator Op(string mode, long? elapsed, long? cpu, double cost = 0, string physical = "Hash Match") =>
            new PlanOperator { PhysicalOp = physical, ActualExecutionMode = mode, ActualElapsedMs = elapsed, ActualCpuMs = cpu, SubtreeCost = cost };

        private static readonly PlanOperator[] None = new PlanOperator[0];

        [TestMethod]
        public void RowMode_TakesEveryInputOff_BatchMode_AddsTheInputs()
        {
            var times = new OperatorTimes();
            var build = Op("Row", 149, 100, 1);
            var probe = Op("Row", 329, 200, 2);
            times.Add(build, None);
            times.Add(probe, None);
            var join = Op("Row", 478, 350, 5);
            times.Add(join, new[] { build, probe });
            Assert.AreEqual(0L, join.ElapsedStepMs, "478 ms over inputs of 149 and 329 adds nothing (Example_01's root): both are taken off, not the slower one");
            Assert.AreEqual(478L, join.ElapsedCumulativeMs);
            Assert.AreEqual(50L, join.CpuStepMs, "its own CPU: 350 less 100 and 200");
            Assert.AreEqual(350L, join.CpuCumulativeMs);
            Assert.AreEqual(2.0, join.OperatorCost, 1e-9, "its own cost: the subtree's less the inputs'");

            var batch = Op("Batch", 40, 30, 6);
            times.Add(batch, new[] { join });
            Assert.AreEqual(40L, batch.ElapsedStepMs, "batch mode reports the operator's own time");
            Assert.AreEqual(518L, batch.ElapsedCumulativeMs, "the input's cumulative time added");
            Assert.AreEqual(380L, batch.CpuCumulativeMs);
        }

        [TestMethod]
        public void ParallelBranch_ThreadZeroOffset_IsTakenOffTheGatherAbove()
        {
            // SQL Server 2022 plan (DOP 8): thread 0 holds 1,409 ms, the slowest worker 883, the Gather reports 3,702
            var times = new OperatorTimes();
            var branch = Op("Row", null, null);
            branch.ActualElapsedMs = times.BranchElapsed(branch, 1409, 883);
            Assert.AreEqual(2292L, branch.ActualElapsedMs, "a parallel branch: thread 0's offset plus the slowest worker");
            times.Add(branch, None);
            var gather = Op("Row", 3702, 0, physical: "Parallelism");
            times.Add(gather, new[] { branch });
            Assert.AreEqual(2293L, gather.ActualElapsedMs, "the offset its figure counted a second time taken off");
            Assert.AreEqual(3702L, gather.Threads[0][ThreadCounter.ElapsedMs], "its thread keeps the figure the plan has");
        }
    }
}
