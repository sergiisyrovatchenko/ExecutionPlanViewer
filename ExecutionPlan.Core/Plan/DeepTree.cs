using System;
using System.Runtime.ExceptionServices;
using System.Threading;

namespace ExecutionPlan.Core
{
    // Deeply nested plans. Walking a tree recurses (parser about 4 KB a level, layout some 400 bytes): on a 1 MB stack hundreds
    // or thousands of levels overflowed it, and a StackOverflowException cannot be caught, it ends the process with every tab
    // SQL Server itself gives plans 1,603 operators deep (37 MB, 800 scalar subqueries in a select list; 900 no longer
    // compile: "The query processor ran out of stack space")
    internal static class DeepTree
    {
        // Operators nested deeper than this are not read: a FormatException (PlanParser)
        public const int MaxDepth = 5000;

        // Deeper trees are walked on a stack of their own: a thousand levels fit well within the caller's 1 MB, whatever it already holds
        private const int CallerStackDepth = 1000;

        // The CLR commits a thread's stack whole (64 MB took 64 MB at once, five parses 321 MB), so only deep trees get one
        private const int StackBytes = 16 * 1024 * 1024;

        // A walk over the statement's operators: here, or on a stack of its own when they nest too deep
        public static T Walk<T>(PlanStatement statement, Func<T> walk) =>
            statement.OperatorDepth > CallerStackDepth ? OnStackOfItsOwn(walk) : walk();

        // Runs walk on a new thread with a StackBytes stack and waits; its exception is thrown here. Still one thread at a time: the caller waits
        public static T OnStackOfItsOwn<T>(Func<T> walk)
        {
            var result = default(T);
            ExceptionDispatchInfo failure = null;
            var thread = new Thread(() =>
            {
                try { result = walk(); }
                catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
            }, StackBytes) { IsBackground = true, Name = "Deep operator tree" };
            thread.Start();
            thread.Join();
            failure?.Throw();
            return result;
        }
    }
}
