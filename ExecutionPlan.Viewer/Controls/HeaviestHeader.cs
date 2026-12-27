using DevExpress.Utils;
using DevExpress.XtraBars.Docking;
using DevExpress.XtraBars.Docking2010;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;
using ExecutionPlan.Render;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace ExecutionPlan.Viewer
{
    // A diagram panel's header during the "Heaviest by ..." steps (HeaviestSteps). The designer's three
    // CustomHeaderButtons (Tag -1, 0, 1), each an operator's icon, name and own figure: on the heaviest "first → second
    // → third", past it "previous ← current → next"
    // A click goes there (the current one is scrolled to and flashed again), the pointer shows the operator's tooltip.
    // Without steps the right button stays, empty, so the header keeps its height
    internal sealed class HeaviestHeader
    {
        private readonly DockPanel _panel;
        private readonly int[] _slots = new int[3]; // The step each button shows, by its Tag + 1
        private IReadOnlyList<PlanOperator> _shown = new PlanOperator[0];
        private HeaviestSteps _steps;

        // Dock: the panel's dock manager (the panel has none yet while its form is being created)
        public HeaviestHeader(DockManager dock, DockPanel panel, HeaviestSteps steps = null)
        {
            _panel = panel;
            panel.CustomButtonClick += OnClick;
            dock.ToolTipController.BeforeShow += OnTipBeforeShow;
            Steps = steps;
        }

        // The steps the header shows (the active tab's); null: none
        public HeaviestSteps Steps
        {
            get => _steps;
            set
            {
                if (_steps != null) _steps.Changed -= Update;
                _steps = value;
                if (_steps != null) _steps.Changed += Update;
                Update();
            }
        }

        private void Update()
        {
            var kind = _steps?.Kind;
            var at = kind.HasValue ? _steps.Position(kind.Value) : -1;
            _shown = kind.HasValue ? _steps.Current : new PlanOperator[0];
            var first = at == 0 ? 0 : at - 1; // The heaviest: the top three; past it, the previous one first
            var px = (int)Math.Round(16 * _panel.DeviceDpi / 96.0);
            var blank = PanelHeaders.Blank(px); // An icon's room, empty: the spacer's
            PlanOperator OperatorAt(CustomHeaderButton b) => at >= 0 && first + (int)b.Tag + 1 < _shown.Count ? _shown[first + (int)b.Tag + 1] : null;
            // Operators' buttons first, the empty ones after: hidden first, the header would be lower for a moment and the diagram under it jump
            var all = _panel.CustomHeaderButtons;
            foreach (var b in all.OfType<CustomHeaderButton>().Where(b => b.Tag is int).OrderBy(b => OperatorAt(b) == null).ToList())
            {
                var slot = (int)b.Tag + 1;
                var step = first + slot;
                var op = OperatorAt(b);
                if (op == null)
                {
                    b.Visible = at < 0 && slot == 2;
                    b.Enabled = false;
                    b.Caption = "";
                    b.ToolTip = "";
                    b.ImageOptions.Image = blank;
                    continue;
                }
                b.Visible = b.Enabled = true;
                _slots[slot] = step;
                b.Caption = OperatorCatalog.Label(op) + " (" + DiagramText.Own(op, kind.Value) + ")";
                b.ImageOptions.Image = DiagramPictures.IconOf(op, px);
                b.ToolTip = OperatorCatalog.Label(op); // Asks for a tooltip; the diagram's own shows instead (OnTipBeforeShow)
            }
            // Arrows between them (never enabled), away from the current one; shown between two operators only
            for (var i = 1; i < all.Count - 1; i++)
                if (all[i] is CustomHeaderButton arrow && arrow.Tag == null)
                {
                    var right = (CustomHeaderButton)all[i - 1];
                    var left = (CustomHeaderButton)all[i + 1];
                    arrow.Visible = left.Enabled && right.Enabled;
                    arrow.Caption = arrow.Visible && _slots[(int)left.Tag + 1] < at ? "←" : "→";
                }
        }

        // The operator a button of the header shows; null for another one
        private PlanOperator OperatorOf(object button) =>
            button is CustomHeaderButton b && b.Enabled && b.Tag is int slot && _panel.CustomHeaderButtons.Contains(b) && _slots[slot + 1] < _shown.Count
                ? _shown[_slots[slot + 1]] : null;

        private void OnClick(object sender, ButtonEventArgs e)
        {
            if (_steps?.Kind is ShareKind kind && OperatorOf(e.Button) != null)
                _steps.GoTo(kind, _slots[(int)((CustomHeaderButton)e.Button).Tag + 1]);
        }

        // A button's tooltip is the operator's whole tooltip, as the diagram shows it, under the header
        private void OnTipBeforeShow(object sender, ToolTipControllerShowEventArgs e)
        {
            if (!(e.SelectedObject is CustomHeaderButton b) || !_panel.CustomHeaderButtons.Contains(b)) return;
            e.Show = false;
            var op = OperatorOf(b);
            if (op != null) _steps.ShowTip(op, _panel.RectangleToScreen(new Rectangle(0, 0, _panel.Width, _panel.ControlContainer.Top)));
        }
    }
}
