using DevExpress.XtraBars.Docking;
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ExecutionPlan.Viewer
{
    // A dock panel paints only its frame when its content covers the rest. WinForms hands it the bounding box of what
    // is invalid: with the frame invalid all round, the skin was painted over the whole panel, unseen, 20-50 ms a panel (~125 ms for the window at every new plan and tab switch)
    // WM_PAINT is split into one per strip of the frame (top, left, right, bottom), each through the panel's own painting: ~1-5 ms a strip
    internal sealed class DockPanelFrame : NativeWindow
    {
        private const int WM_PAINT = 0x000F, NULLREGION = 1, ERROR = 0;
        private readonly DockPanel _panel;

        private DockPanelFrame(DockPanel panel)
        {
            _panel = panel;
            panel.HandleCreated += (s, e) => AssignHandle(_panel.Handle);
            panel.HandleDestroyed += (s, e) => ReleaseHandle();
            if (panel.IsHandleCreated) AssignHandle(panel.Handle);
        }

        // Every panel of the manager, those it makes later too (tab groups, a restored layout)
        public static void Attach(DockManager dock)
        {
            foreach (DockPanel panel in dock.Panels) _ = new DockPanelFrame(panel);
            dock.RegisterDockPanel += (s, e) => _ = new DockPanelFrame(e.Panel);
        }

        protected override void WndProc(ref Message m)
        {
            // A paint into a given DC (wParam) goes as it is
            if (m.Msg != WM_PAINT || m.WParam != IntPtr.Zero || !(Content() is Rectangle body)) { base.WndProc(ref m); return; }
            var invalid = CreateRectRgn(0, 0, 0, 0);
            try
            {
                var kind = GetUpdateRgn(Handle, invalid, false);
                if (kind == ERROR || kind == NULLREGION) { base.WndProc(ref m); return; }
                var size = _panel.ClientSize;
                var strips = new[]
                {
                    new Rectangle(0, 0, size.Width, body.Top),
                    new Rectangle(0, body.Top, body.Left, body.Height),
                    new Rectangle(body.Right, body.Top, size.Width - body.Right, body.Height),
                    new Rectangle(0, body.Bottom, size.Width, size.Height - body.Bottom),
                };
                ValidateRect(Handle, IntPtr.Zero); // The content's area is the content's to paint
                foreach (var strip in strips)
                {
                    if (strip.Width <= 0 || strip.Height <= 0) continue;
                    var r = new RECT { Left = strip.Left, Top = strip.Top, Right = strip.Right, Bottom = strip.Bottom };
                    if (!RectInRegion(invalid, ref r)) continue;
                    InvalidateRect(Handle, ref r, false);
                    base.WndProc(ref m); // BeginPaint ... EndPaint of this strip alone
                }
            }
            finally { DeleteObject(invalid); }
        }

        // Area the panel's content covers: its one visible child; null when there is none or several (the panel then paints as it always did)
        private Rectangle? Content()
        {
            Control shown = null;
            foreach (Control c in _panel.Controls)
            {
                if (!c.Visible) continue;
                if (shown != null) return null;
                shown = c;
            }
            return shown?.Bounds;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("gdi32.dll")] private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool RectInRegion(IntPtr region, ref RECT r);
        [DllImport("user32.dll")] private static extern int GetUpdateRgn(IntPtr hwnd, IntPtr region, bool erase);
        [DllImport("user32.dll")] private static extern bool ValidateRect(IntPtr hwnd, IntPtr r);
        [DllImport("user32.dll")] private static extern bool InvalidateRect(IntPtr hwnd, ref RECT r, bool erase);
    }
}
