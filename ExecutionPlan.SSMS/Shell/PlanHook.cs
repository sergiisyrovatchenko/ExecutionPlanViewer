using Microsoft.VisualStudio.Shell;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ExecutionPlan.SSMS
{
    // Watches SSMS's windows as they appear, it has no event for them: the plans of a query window are taken before SSMS
    // draws them (QueryPlans), PlanPane is put over a plan it drew itself (ShowPlanControl): Query Store, XEvent
    internal sealed class PlanHook : IDisposable
    {
        #region Windows as they appear

        public const string PlanControlType = "Microsoft.SqlServer.Management.UI.VSIntegration.Editors.ShowPlan.ShowPlanControl";
        private const string LiveTabType = "Microsoft.SqlServer.Management.UI.VSIntegration.Editors.TabPages.TabPageShowLivePlan";
        // A window inside a parent still hidden is created visible and never "shown": both are watched
        private const uint EventObjectCreate = 0x8000, EventObjectShow = 0x8002;

        private delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

        [DllImport("user32.dll")]
        private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint process, uint thread, uint flags);

        [DllImport("user32.dll")]
        private static extern bool UnhookWinEvent(IntPtr hook);

        private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr param);

        [DllImport("user32.dll")]
        private static extern bool EnumThreadWindows(uint thread, EnumWindowsProc proc, IntPtr param);

        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc proc, IntPtr param);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentProcessId();

        private readonly WinEventProc _proc; // Kept from the garbage collector while Windows calls it
        private readonly IntPtr _hook;
        // The statements of a batch come one by one: the plan is read once they stop. A plan SSMS takes away may be back at once
        private readonly Timer _settled = new Timer { Interval = 200 };
        private readonly HashSet<Control> _changed = new HashSet<Control>();

        public PlanHook()
        {
            _settled.Tick += (s, e) => ShowPlans();
            _proc = OnWindow;
            _hook = SetWinEventHook(EventObjectCreate, EventObjectShow, IntPtr.Zero, _proc, GetCurrentProcessId(), GetCurrentThreadId(), 0);
            if (_hook == IntPtr.Zero) throw new Win32Exception("Cannot watch for execution plans.");
            // A plan SSMS was started with is there already
            EnumWindowsProc check = (hwnd, param) => { Check(hwnd); return true; };
            EnumThreadWindows(GetCurrentThreadId(), (hwnd, param) => EnumChildWindows(hwnd, check, param) || true, IntPtr.Zero);
        }

        public void Dispose()
        {
            UnhookWinEvent(_hook);
            _settled.Dispose();
        }

        private void OnWindow(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            if (idObject == 0) Check(hwnd); // Else not a window: a caret, a scroll bar
        }

        // Notes the plan control the window is in or takes the query window's plans
        private void Check(IntPtr hwnd)
        {
            for (var c = Control.FromHandle(hwnd); c != null; c = c.Parent)
            {
                var type = c.GetType().FullName;
                if (type == QueryPlans.WindowType) { QueryPlans.TakeOver(c); return; }
                if (type != PlanControlType) continue;
                // Out of a query window the plan is there whole and not painted yet: taken before it is seen
                if (c.Parent == null || c.Parent is TabPage) ShowLater(c);
                else TryShowPlan(c);
                return;
            }
        }

        private void ShowLater(Control control)
        {
            _changed.Add(control);
            _settled.Stop();
            _settled.Start();
        }

        #endregion

        #region The plan

        private void ShowPlans()
        {
            _settled.Stop();
            var changed = _changed.ToList();
            _changed.Clear();
            foreach (var control in changed) TryShowPlan(control);
        }

        // SSMS's own plan stays when something in it is not as expected (another version); live statistics always
        private void TryShowPlan(Control control)
        {
            if (control.IsDisposed || control.Parent?.GetType().FullName == LiveTabType) return;
            try { ShowPlan(control); }
            catch (Exception ex) { ActivityLog.TryLogError("ExecutionPlan.SSMS", ex.ToString()); }
        }

        private readonly ConditionalWeakTable<Control, PlanPane> _panes = new ConditionalWeakTable<Control, PlanPane>();

        // The diagrams tell whether the plan is another one: its text is put together anew on every call
        private void ShowPlan(Control control)
        {
            var type = control.GetType();
            _panes.TryGetValue(control, out var pane);
            var count = control.Parent == null ? 0 : (int)type.GetProperty("GraphPanelCount").GetValue(control);
            if (count == 0)
            {
                // Cleared, or away: Query Store has its progress or an error there instead
                if (pane != null) pane.Visible = false;
                return;
            }
            var last = (Control)type.GetMethod("GetGraphPanel", new[] { typeof(int) }).Invoke(control, new object[] { count - 1 });
            if (pane == null)
            {
                if (control.Parent.Controls.OfType<PlanPane>().Any()) return; // SSMS's plan asked for in a pane that has it
                pane = new PlanPane();
                _panes.Add(control, pane);
                control.Parent.Controls.Add(pane);
                control.ParentChanged += (s, e) => ShowLater(control);
            }
            pane.Visible = true;
            if (ReferenceEquals(pane.Source, last)) return;
            pane.Source = last;
            last.Disposed += (s, e) => ShowLater(control);
            pane.ShowPlan((string)type.GetMethod("GetShowPlanXml", Type.EmptyTypes).Invoke(control, null));
        }

        #endregion
    }
}
