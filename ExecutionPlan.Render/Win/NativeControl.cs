using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ExecutionPlan.Render
{
    // Native window calls for controls
    public static class NativeControl
    {
        private const int WM_SETREDRAW = 0x000B;
        private const uint RDW_INVALIDATE = 0x0001, RDW_FRAME = 0x0400;

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool RedrawWindow(IntPtr hwnd, IntPtr rect, IntPtr region, uint flags);

        public static IntPtr Send(Control control, int msg, IntPtr wParam, IntPtr lParam) => SendMessage(control.Handle, msg, wParam, lParam);

        // Holds painting during the work, then redraws the window with its scroll bars (not for a hidden window: WM_SETREDRAW would show it)
        public static void WithoutRedraw(Control control, Action work)
        {
            if (!control.IsHandleCreated || !control.Visible) { work(); return; }
            SendMessage(control.Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
            try { work(); }
            finally
            {
                SendMessage(control.Handle, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
                RedrawWindow(control.Handle, IntPtr.Zero, IntPtr.Zero, RDW_INVALIDATE | RDW_FRAME);
            }
        }
    }
}
