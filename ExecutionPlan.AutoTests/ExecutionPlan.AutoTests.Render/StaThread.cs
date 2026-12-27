using System;
using System.Runtime.ExceptionServices;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ExecutionPlan.Tests
{
    // WinForms part of Samples, for the window-less controls and the application's windows (linked into the Viewer tests)
    internal static partial class Samples
    {
        // Runs WinForms work on a fresh STA thread and rethrows its exception. The thread gets the WinForms
        // synchronization context, as from Application.Run: an await in the tested code comes back here, not to the
        // thread pool. The first local message loop that ends (DevExpress runs some) would take the context away: with
        // AutoInstall off (a per-thread switch) nothing installs or removes it
        public static void OnStaThread(Action work)
        {
            Exception failure = null;
            var t = new Thread(() =>
            {
                try
                {
                    System.Windows.Forms.WindowsFormsSynchronizationContext.AutoInstall = false;
                    SynchronizationContext.SetSynchronizationContext(new System.Windows.Forms.WindowsFormsSynchronizationContext());
                    PrepareThread?.Invoke();
                    work();
                }
                catch (Exception ex) { failure = ex; }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join();
            // Assertion as it is (an Inconclusive is no failure), anything else with the thread's stack inside
            if (failure is UnitTestAssertException) ExceptionDispatchInfo.Capture(failure).Throw();
            if (failure != null) throw new InvalidOperationException(failure.Message, failure);
        }

        // What each such thread does first (the Viewer tests: the application's look, which DevExpress keeps per thread)
        public static Action PrepareThread { get; set; }
    }
}
