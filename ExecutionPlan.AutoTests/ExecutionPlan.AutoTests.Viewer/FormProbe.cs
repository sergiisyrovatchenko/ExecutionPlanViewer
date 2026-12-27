using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ExecutionPlan.Viewer;

namespace ExecutionPlan.Tests
{
    // The application's window for a test, its settings and plans; the rest is in WindowProbe.cs
    internal static partial class FormProbe
    {
        // Test of the main window on an STA thread: an empty window, its first messages run (the remembered layout laid
        // out), closed after the test; an exception raised by its messages fails the test. Settings under keepSettings
        // are put back afterwards: the window saves its layout when it closes
        internal static void WithWindow(Action<MainForm> test, params string[] keepSettings) =>
            Samples.OnStaThread(() =>
            {
                var failures = new List<Exception>();
                System.Threading.ThreadExceptionEventHandler failed = (s, e) => failures.Add(e.Exception);
                Application.ThreadException += failed;
                try
                {
                    using (KeepSettings(keepSettings))
                    using (var form = new MainForm(new string[0]))
                    {
                        form.Show();
                        Pump(90);
                        test(form);
                    }
                }
                finally { Application.ThreadException -= failed; }
                Assert.AreEqual(0, failures.Count, "nothing failed in the window: " + string.Join("\n", failures));
            });

        // Settings under these keys, put back as they were when the returned object is disposed
        internal static IDisposable KeepSettings(params string[] keys)
        {
            var settings = UserSettings.Shared;
            var values = keys.Select(k => (Key: k, Value: settings.Get(k))).ToList();
            return new Disposer(() =>
            {
                if (values.Count == 0) return;
                foreach (var (key, value) in values) settings.Set(key, value);
                settings.Save();
            });
        }

        private sealed class Disposer : IDisposable
        {
            private readonly Action _dispose;
            public Disposer(Action dispose) => _dispose = dispose;
            public void Dispose() => _dispose();
        }

        // Opens the samples, each in a tab of its own, and waits for their plans (20 s at most); returns the window's plan views
        internal static List<PlanView> OpenPlans(MainForm form, params string[] samples)
        {
            int Loaded() => AllControls(form).OfType<PlanView>().Count(v => v.Plan != null && !v.IsLoading);
            var before = Loaded();
            foreach (var sample in samples) Call(form, "OpenFiles", new object[] { new[] { Samples.PathOf(sample) } });
            Assert.IsTrue(WaitFor(() => Loaded() >= before + samples.Length), "the plans opened: " + string.Join(", ", samples));
            return AllControls(form).OfType<PlanView>().ToList();
        }

        // One of the window's icons (Icons is internal), by name
        internal static DevExpress.Utils.Svg.SvgImage Icon(string name) =>
            (DevExpress.Utils.Svg.SvgImage)typeof(MainForm).Assembly.GetType("ExecutionPlan.Viewer.Icons").GetMethod("Get").Invoke(null, new object[] { name });

    }

    // Windows the tests open have the application's skin and font (Program.ApplyLook), set before the thread's first
    // control. DevExpress keeps the default skin per thread: set once on the runner's thread, the STA thread of every
    // test had the Basic skin again, so it is set there too
    [TestClass]
    public class ApplicationLook
    {
        private static readonly Action ApplyLook = (Action)Delegate.CreateDelegate(typeof(Action),
            typeof(ExecutionPlan.Viewer.MainForm).Assembly.GetType("ExecutionPlan.Viewer.Program").GetMethod("ApplyLook", BindingFlags.Static | BindingFlags.NonPublic));

        [AssemblyInitialize]
        public static void Apply(TestContext context)
        {
            ApplyLook();
            Samples.PrepareThread = ApplyLook;
        }
    }
}
