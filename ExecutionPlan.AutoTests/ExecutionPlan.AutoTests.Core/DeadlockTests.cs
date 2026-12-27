using System;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Deadlocks;

namespace ExecutionPlan.Tests
{
    // DeadlockGraph: the six graphs of Samples\Deadlocks
    [TestClass]
    public class DeadlockTests
    {
        private static DeadlockGraph Deadlock(string name) => Parse(Samples.Text(@"Deadlocks\" + name + ".xdl")).Single();

        private static System.Collections.Generic.IReadOnlyList<DeadlockGraph> Parse(string xml) => DeadlockGraph.Parse(ShowplanXml.CreateReader(xml));

        private static string Steps(DeadlockGraph graph) => string.Join("\n", Enumerable.Range(1, graph.StepCount).Select(graph.StepText));

        [TestMethod]
        public void TwoSessions_GrantsThenWaits_FromTheLongestWait()
        {
            var graph = Deadlock("SQL_2022_KeyLookup");
            var victim = graph.Sessions[0];
            string v = victim.Name, other = graph.Sessions[1].Name;
            Assert.AreEqual(other + " gets X on Products.PK_Products\n"
                + v + " gets S on Products.IX_Products_CategoryId\n"
                + other + " asks for X on Products.IX_Products_CategoryId: waits for " + v + " (S)\n"
                + v + " asks for S on Products.PK_Products: waits for " + other + " (X)\n"
                + "The circle is closed: " + v + " is the victim, rolled back with error 1205", Steps(graph));
            Assert.IsTrue(victim.IsVictim && !graph.Sessions[1].IsVictim, "the victim first");
            Assert.AreEqual("dbo.ReadCategory", victim.Procedure);
            Assert.IsTrue(victim.WaitMs > 1000, "waited " + victim.WaitMs);
            Assert.AreEqual("KEY LOCK", graph.Locks[0].Kind);
        }

        [TestMethod]
        public void TheRing_GoesFromTheVictimThroughWhatItWaitsFor()
        {
            // Victim is "V", the other session "S"
            string Ring(string name) => string.Join(" > ", Deadlock(name).Ring.Select(n => n is DeadlockSession s ? (s.IsVictim ? "V" : "S") : ((DeadlockLock)n).Kind));
            Assert.AreEqual("V > KEY LOCK > S > KEY LOCK", Ring("SQL_2022_KeyLookup"));
            Assert.AreEqual("V > KEY LOCK > S", Ring("SQL_2022_SerializableInsert"));
            var three = Deadlock("SQL_2022_ThreeSessions");
            Assert.AreEqual(6, three.Ring.Count);
            for (var i = 0; i < 6; i++)
                Assert.AreEqual(i % 2 == 0 ? typeof(DeadlockSession) : typeof(DeadlockLock), three.Ring[i].GetType(), "sessions and locks by turns");
        }

        // File lists the one lock once for each session, and the conversion among the owners too
        [TestMethod]
        public void OneLockConvertedByBoth_IsOneLock_WithFourLinks()
        {
            var graph = Deadlock("SQL_2022_SerializableInsert");
            Assert.AreEqual(1, graph.Locks.Count);
            Assert.AreEqual(4, graph.Links.Count);
            var (first, second) = (graph.Links[2].Session.Name, graph.Links[3].Session.Name);
            Assert.AreEqual(first + " converts its RangeS-S to RangeI-N on Customers.UQ_Customers_Email: waits for " + second + " (RangeS-S)", graph.StepText(3));
        }

        [TestMethod]
        public void ThreeSessions_HaveSixLinksAndTheVictim()
        {
            var graph = Deadlock("SQL_2022_ThreeSessions");
            Assert.AreEqual(3, graph.Locks.Count);
            // Three rows of one heap: told apart by their places
            CollectionAssert.AreEquivalent(new[] { "Queue 1:536:0", "Queue 1:536:1", "Queue 1:536:2" }, graph.Locks.Select(l => l.Name).ToList());
            Assert.AreEqual(7, graph.StepCount);
            CollectionAssert.AreEqual(Enumerable.Range(1, 6).ToList(), graph.Links.Select(l => l.Step).ToList());
        }

        // sp_getapplock: the procedure that calls it, not the system's; the lock by the name given to it
        [TestMethod]
        public void AnApplicationLock_HasItsName_AndTheCallersProcedure()
        {
            var graph = Deadlock("SQL_2022_AppLockAndTable");
            Assert.AreEqual("Report; NightlyImport", string.Join("; ", graph.Locks.Select(l => l.Name)));
            Assert.AreEqual("dbo.ImportData; dbo.RebuildReport", string.Join("; ", graph.Sessions.Select(s => s.Procedure)));
            StringAssert.StartsWith(graph.Sessions[1].Statement, "EXEC sp_getapplock");
        }

        // Ad hoc batches: no procedure, the statement from the input buffer; the plan of each by its innermost frame
        // (the parameterized UPDATE's, in a batch of its own) and the statement's place in it
        [TestMethod]
        public void AdHocBatches_ConvertTheirReadLocks_EachWithItsStatementsHandle()
        {
            var graph = Deadlock("SQL_2022_AdHocConversion");
            Assert.IsTrue(graph.Sessions.All(s => s.Procedure == "" && s.Statement.StartsWith("SET XACT_ABORT ON")), "the batch");
            Assert.AreEqual(1, graph.Locks.Count);
            StringAssert.Contains(graph.StepText(3), " converts its S to X on Accounts.PK_Accounts");
            Assert.IsTrue(graph.Sessions.All(s => s.SqlHandle[0] == 2 && s.StatementStart == 38 && s.StatementEnd == 170), "an ad hoc batch's handle");
            Assert.AreEqual(2, graph.Sessions.Select(s => BitConverter.ToString(s.SqlHandle)).Distinct().Count(), "a batch each");
            Assert.AreEqual(3, Deadlock("SQL_2022_ReverseOrder").Sessions[0].SqlHandle[0], "a procedure's");
            var victim = graph.Sessions[0];
            Assert.IsTrue(victim.TransactionStarted.Value.Year > 2000 && victim.BatchStarted.Value.Year > 2000, "lasttranstarted, lastbatchstarted");
            Assert.IsNotNull(victim.BatchCompleted, "lastbatchcompleted");
        }

        [TestMethod]
        public void ADeadlockList_HoldsSeveral_OlderFilesNameTheVictimOnTheRoot()
        {
            var one = Samples.Text(@"Deadlocks\SQL_2022_ReverseOrder.xdl");
            var victim = Regex.Match(one, "<victimProcess id=\"(\\w+)\"").Groups[1].Value;
            var old = Regex.Replace(one, "<victim-list>.*?</victim-list>", "", RegexOptions.Singleline).Replace("<deadlock>", "<deadlock victim=\"" + victim + "\">");
            var all = Parse("<deadlock-list>" + one.TrimStart('﻿') + old.TrimStart('﻿') + "</deadlock-list>");
            Assert.AreEqual(2, all.Count);
            Assert.AreEqual(Steps(all[0]), Steps(all[1]));
        }

        // Parallel plan's exchange: no mode to tell
        [TestMethod]
        public void AnExchange_HasNoMode_AndItsStepsSayNone()
        {
            var graph = Parse(@"<deadlock><victim-list><victimProcess id=""p1""/></victim-list>
<process-list><process id=""p1"" spid=""51"" ecid=""0"" waittime=""20""/><process id=""p2"" spid=""51"" ecid=""3"" waittime=""10""/></process-list>
<resource-list><exchangeEvent id=""Pipe1"" WaitType=""e_waitPipeGetRow"" nodeId=""4"">
<owner-list><owner id=""p2""/></owner-list><waiter-list><waiter id=""p1""/></waiter-list></exchangeEvent></resource-list></deadlock>").Single();
            Assert.AreEqual("EXCHANGE", graph.Locks.Single().Kind);
            Assert.AreEqual("SPID 51:3", graph.Sessions[1].Name, "a thread of the session");
            Assert.AreEqual("SPID 51 asks for Pipe1: waits for SPID 51:3", graph.StepText(2));
            Assert.AreEqual("SPID 51:3 gets Pipe1", graph.StepText(1));
        }

        [TestMethod]
        public void TheRoot_TellsADeadlockFromAPlan()
        {
            var deadlock = Samples.Text(@"Deadlocks\SQL_2022_ReverseOrder.xdl");
            var plan = Samples.Text(Samples.Actual);
            Assert.IsTrue(DeadlockGraph.LooksLikeDeadlock("\r\n  " + deadlock) && !PlanParser.LooksLikePlan(deadlock));
            Assert.IsTrue(PlanParser.LooksLikePlan(plan) && !DeadlockGraph.LooksLikeDeadlock(plan));
            Assert.IsFalse(DeadlockGraph.LooksLikeDeadlock("SELECT 1") || DeadlockGraph.LooksLikeDeadlock(null));
            Assert.ThrowsException<FormatException>(() => Parse(plan));
            foreach (var empty in new[] { "<deadlock/>", "<deadlock-list/>", "<deadlock-list><deadlock/></deadlock-list>" })
                StringAssert.Contains(Assert.ThrowsException<FormatException>(() => Parse(empty)).Message, "neither processes nor locks", empty);
        }

        // Not readable as XML (an empty file too): no deadlock; opened as a plan, the reading tells why
        [TestMethod]
        public void TheFile_IsADeadlock_ByItsRoot()
        {
            Assert.IsTrue(DeadlockGraph.IsDeadlockFile(Samples.PathOf(@"Deadlocks\SQL_2022_ReverseOrder.xdl")));
            Assert.IsFalse(DeadlockGraph.IsDeadlockFile(Samples.PathOf(Samples.Actual)));
            Assert.IsFalse(DeadlockGraph.IsDeadlockFile(Samples.PathOf("missing.xml")));
            var path = System.IO.Path.GetTempFileName();
            try
            {
                foreach (var text in new[] { "", " \r\n", "SELECT 1", "<deadlock" })
                {
                    System.IO.File.WriteAllText(path, text);
                    Assert.IsFalse(DeadlockGraph.IsDeadlockFile(path), "[" + text + "]");
                }
            }
            finally { System.IO.File.Delete(path); }
        }
    }
}
