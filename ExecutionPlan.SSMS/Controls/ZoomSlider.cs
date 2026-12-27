using ExecutionPlan.Render;
using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace ExecutionPlan.SSMS
{
    // The zoom on the status bar, 10 % ... 500 % in steps of 10 %, 100 % in the middle, as the application's
    public sealed class ZoomSlider : ToolStripControlHost
    {
        private const int Half = 40; // Positions on either side of 100 %: 10 % each above it, 90 / 40 below

        private readonly TrackBar _bar;
        private double _zoom = 1;

        // Chosen with the mouse, not by setting Zoom
        public event Action<double> ZoomChosen;

        public ZoomSlider() : base(new TrackBar { AutoSize = false, Minimum = -Half, Maximum = Half, LargeChange = 5, TickStyle = TickStyle.None })
        {
            AutoSize = false;
            _bar = (TrackBar)Control;
            _bar.Scroll += (s, e) => Choose((_bar.Value < 0 ? Math.Round(10 + _bar.Value * 9.0 / Half) : 10 + _bar.Value) / 10);
            _bar.MouseWheel += (s, e) =>
            {
                ((HandledMouseEventArgs)e).Handled = true; // Else the bar moves by its own steps
                Choose(DiagramView.ZoomStep(_zoom, e.Delta > 0));
            };
        }

        protected override Size DefaultSize => new Size(140, 20);

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public double Zoom
        {
            get => _zoom;
            set
            {
                _zoom = value;
                if (_bar.Capture) return; // Dragged: the thumb stays under the mouse
                _bar.Value = Math.Max(-Half, Math.Min(Half, (int)Math.Round((value - 1) * (value < 1 ? Half / 0.9 : 10))));
            }
        }

        private void Choose(double zoom)
        {
            if (Math.Abs(zoom - _zoom) > 1e-9) ZoomChosen?.Invoke(zoom);
        }
    }
}
