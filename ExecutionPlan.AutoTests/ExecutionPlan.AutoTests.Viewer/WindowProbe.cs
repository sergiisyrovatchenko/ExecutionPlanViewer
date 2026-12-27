using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace ExecutionPlan.Tests
{
    // What the window tests reach into a window with: its fields and methods, private or not, and its messages run while a
    // test waits. Linked into the SSMS tests
    internal static partial class FormProbe
    {
        // Member as the designer named it: a field or else a property, private or not, of the class or a base class
        internal static T Field<T>(object owner, string name)
        {
            for (var t = owner.GetType(); t != null; t = t.BaseType)
            {
                var f = t.GetField(name, Members);
                if (f != null) return (T)f.GetValue(owner);
                var p = t.GetProperty(name, Members);
                if (p != null) return (T)p.GetValue(owner);
            }
            throw new System.MissingMemberException(owner.GetType().Name, name);
        }

        // Calls a method of a window or control (an event handler, a private step), as the user's action would
        internal static object Call(object owner, string name, params object[] args)
        {
            args = args ?? new object[0];
            for (var t = owner.GetType(); t != null; t = t.BaseType)
            {
                var m = t.GetMethods(Members).FirstOrDefault(x => x.Name == name && x.DeclaringType == t && x.GetParameters().Length == args.Length);
                if (m != null) return m.Invoke(owner, args);
            }
            throw new System.MissingMethodException(owner.GetType().Name, name);
        }

        // Runs the window's messages until the condition holds, seconds at most; returns whether it does
        internal static bool WaitFor(Func<bool> condition, int seconds = 20, int step = 20)
        {
            var until = DateTime.UtcNow.AddSeconds(seconds);
            while (!condition())
            {
                if (DateTime.UtcNow >= until) return false;
                Pump(step);
            }
            return true;
        }

        internal const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        internal static void Pump(int ms)
        {
            var until = System.DateTime.UtcNow.AddMilliseconds(ms);
            do { DoEvents(); System.Threading.Thread.Sleep(2); } while (System.DateTime.UtcNow < until);
        }

        // Window's messages, as its message loop runs them. Application.DoEvents leaves a plain SynchronizationContext
        // on the thread: the application's awaits would then come back on pool threads and change its controls from
        // there. The window's one is put back
        internal static void DoEvents()
        {
            Application.DoEvents();
            if (!(System.Threading.SynchronizationContext.Current is WindowsFormsSynchronizationContext))
                System.Threading.SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        }

        internal static IEnumerable<Control> AllControls(Control root)
        {
            foreach (Control c in root.Controls)
            {
                yield return c;
                foreach (var d in AllControls(c)) yield return d;
            }
        }
    }
}
