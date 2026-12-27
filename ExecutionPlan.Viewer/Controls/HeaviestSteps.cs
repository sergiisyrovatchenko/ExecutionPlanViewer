using DevExpress.XtraBars;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;
using ExecutionPlan.Render;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ExecutionPlan.Viewer
{
    // "Heaviest by ...": steps through the operators a diagram shows by their own figure of a kind, the heaviest first
    // (DiagramLayout.Heaviest, 15 at most), each scrolled to, unfolded and flashed in the kind's colour. A step past the last forgets them (the header empties), the one after starts over
    // Forgotten when another operator is selected or other statements are shown (the owner's Forget). An estimated plan has the cost alone
    // Used by plan, deadlock and compare tabs: menu items (ShowItems), Alt+1 .. Alt+4 (KindOfKey), the panel's header (HeaviestHeader)
    public sealed class HeaviestSteps
    {
        // The most steps of a kind: the heaviest 15 operators
        public const int Max = 15;

        // The kinds in the menu's order, the order of Alt+1 .. Alt+4
        public static readonly ShareKind[] Kinds = { ShareKind.Duration, ShareKind.Cpu, ShareKind.Reads, ShareKind.Cost };

        private readonly Func<IEnumerable<PlanStatement>> _shown;
        private readonly Func<DiagramView> _diagram;
        private readonly Action<PlanOperator> _select;
        private ShareKind _kind;
        private int _at = -1;
        private PlanOperator _op;

        // shown: statements the diagram shows (null: none yet); select: what a step selects besides the diagram's highlight (a plan tab's panels)
        public HeaviestSteps(Func<IEnumerable<PlanStatement>> shown, Func<DiagramView> diagram, Action<PlanOperator> select = null)
        {
            _shown = shown;
            _diagram = diagram;
            _select = select;
        }

        // The steps went somewhere else, or were forgotten
        public event Action Changed;

        // The operators the steps of kind go through
        public List<PlanOperator> Of(ShareKind kind)
        {
            var shown = _shown()?.ToList();
            if (shown == null || kind != ShareKind.Cost && !shown.Any(s => s.Plan.IsActual)) return new List<PlanOperator>();
            return DiagramLayout.Heaviest(shown, kind).Take(Max).ToList();
        }

        // The kind the last step went by; null before a step, or once forgotten
        public ShareKind? Kind => _op != null ? _kind : (ShareKind?)null;

        // The operators the last step's kind goes through; empty before a step, or once forgotten
        public IReadOnlyList<PlanOperator> Current => Kind is ShareKind kind ? Of(kind) : new List<PlanOperator>();

        // The index of the operator the steps of kind went to, -1 before the first
        public int Position(ShareKind kind) => _op != null && _kind == kind ? _at : -1;

        // The heaviest operator of kind, or the next one when the last step was of that kind; past the last one the steps are forgotten
        public void Next(ShareKind kind)
        {
            var next = Position(kind) + 1;
            if (next > 0 && next == Of(kind).Count) Forget();
            else GoTo(kind, next);
        }

        // Operator at step of the steps of kind (0: the heaviest); the one already there is scrolled to and flashed again
        public void GoTo(ShareKind kind, int step)
        {
            var list = Of(kind);
            if (step < 0 || step >= list.Count) return;
            _kind = kind;
            _at = step;
            _op = list[step];
            Changed?.Invoke(); // Every step tells (one to the same operator in another kind, too)
            _select?.Invoke(_op);
            _diagram()?.Highlight(_op.Statement.Index, _op.NodeId, scroll: true, flash: kind);
        }

        // The steps start again from the heaviest
        public void Forget()
        {
            if (_op == null) return;
            _op = null;
            Changed?.Invoke();
        }

        // Forgets the steps when another operator than the last step's is selected (DiagramView.StatementNode: a statement's node), or with nodeId null another statement
        public void ForgetUnless(int statementIndex, int? nodeId = null)
        {
            if (_op != null && (_op.Statement.Index != statementIndex || nodeId != null && _op.NodeId != nodeId)) Forget();
        }

        // Operator's tooltip as the diagram shows it, beside keepClear (screen pixels: the panel's header); stays while the pointer is there or in it
        public void ShowTip(PlanOperator op, Rectangle keepClear) => _diagram()?.ShowTipFor(op.Statement.Index, op.NodeId, keepClear);

        // Alt+1 .. Alt+4: the kind of a key, null for another one. Handled by the window, not as the items' shortcuts: those would follow the state the menu last set
        public static ShareKind? KindOfKey(Keys keyData)
        {
            var key = keyData & Keys.KeyCode;
            return (keyData & Keys.Modifiers) == Keys.Alt && key >= Keys.D1 && key <= Keys.D4 ? Kinds[key - Keys.D1] : (ShareKind?)null;
        }

        // "Heaviest by ..." items of a diagram menu (in Kinds' order): an estimated plan has the cost alone, the
        // separator goes to the first item shown. Greyed when there is nothing to go to
        public static void ShowItems(PopupMenu menu, BarItem[] items, HeaviestSteps steps, bool actual)
        {
            var first = true;
            foreach (BarItemLink link in menu.ItemLinks)
            {
                var k = Array.IndexOf(items, link.Item);
                if (k < 0) continue;
                var shown = actual || Kinds[k] == ShareKind.Cost;
                link.Visible = shown;
                link.BeginGroup = shown && first;
                if (shown) first = false;
                link.Item.Enabled = shown && steps != null && steps.Of(Kinds[k]).Count > 0;
            }
        }
    }
}
