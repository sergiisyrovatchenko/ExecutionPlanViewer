using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ExecutionPlan.Viewer
{
    // Curtain of a tab switch: a picture of the main window in a layered, never activated window over it, so the switch
    // is laid out and painted unseen. The mouse goes through it
    internal sealed class SwitchCurtain : Form
    {
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("user32.dll")] private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dst, ref NativePoint pos, ref NativeSize size, IntPtr src, ref NativePoint srcPos, int key, ref Blend blend, int flags);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, int flags);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);

        [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct NativeSize { public int Cx, Cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct Blend { public byte Op, Flags, Alpha, Format; }

        private const int WS_EX_LAYERED = 0x80000, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TRANSPARENT = 0x20;
        private const int ULW_OPAQUE = 4, SW_HIDE = 0, SRCCOPY = 0x00CC0020;
        private const int SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        private bool _shown;

        public SwitchCurtain()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
        }

        // Shown through Win32: Form.Visible does not know
        public new bool Visible => _shown && IsHandleCreated;

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT;
                return cp;
            }
        }

        // Covers area of the owner's client area with its current picture. BitBlt from the window's DC takes a few ms
        // (PrintWindow took 40, a GDI+ bitmap 20)
        public void Cover(Form owner, Rectangle area)
        {
            if (!ReferenceEquals(Owner, owner)) Owner = owner;
            var handle = Handle; // Created now: layered from the start
            var screen = owner.RectangleToScreen(area);
            var windowDc = GetDC(owner.Handle);
            if (windowDc == IntPtr.Zero) return;
            var memDc = CreateCompatibleDC(windowDc);
            var bitmap = CreateCompatibleBitmap(windowDc, area.Width, area.Height);
            var old = SelectObject(memDc, bitmap);
            try
            {
                if (!BitBlt(memDc, 0, 0, area.Width, area.Height, windowDc, area.X, area.Y, SRCCOPY)) return;
                var pos = new NativePoint { X = screen.X, Y = screen.Y };
                var size = new NativeSize { Cx = screen.Width, Cy = screen.Height };
                var src = new NativePoint();
                var blend = new Blend { Alpha = 255 };
                if (!UpdateLayeredWindow(handle, windowDc, ref pos, ref size, memDc, ref src, 0, ref blend, ULW_OPAQUE)) return;
            }
            finally
            {
                SelectObject(memDc, old);
                DeleteObject(bitmap);
                DeleteDC(memDc);
                ReleaseDC(owner.Handle, windowDc);
            }
            // Topmost while up: as a plain owned window it may land under its owner and the switch would show through
            SetWindowPos(handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
            _shown = true;
        }

        public void Lift()
        {
            if (!_shown) return;
            _shown = false;
            ShowWindow(Handle, SW_HIDE);
        }
    }
}
