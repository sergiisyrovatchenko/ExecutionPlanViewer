using ExecutionPlan.Core;
using ExecutionPlan.Core.Text;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace ExecutionPlan.Render
{
    // The theme's colours for the diagram and its tooltip; the page gets them as CSS
    public static class DiagramColors
    {
        public static readonly Color
            Back = Theme.Back.ToColor(),
            Text = Theme.Text.ToColor(),
            Frame = Theme.Frame.ToColor(),
            Header = Theme.HeaderText.ToColor(),
            StatementText = Theme.StatementText.ToColor(),
            MissingIndex = Theme.MissingIndex.ToColor(),
            CostText = Theme.CostText.ToColor(),
            Cpu = Theme.CpuText.ToColor(),
            Stub = Theme.Stub.ToColor(),
            Arrow = Theme.Arrow.ToColor(),

            RowLabel = Theme.RowLabel.ToColor(),
            RowLabelHalo = Theme.RowLabelHalo.ToColor(),
            RowLabelSub = Theme.RowLabelSub.ToColor(),
            RowLabelSkew = Theme.RowLabelSkew.ToColor(),

            ToggleBorder = Theme.ToggleBorder.ToColor(),
            ToggleBack = Theme.ToggleBack.ToColor(),
            ToggleText = Theme.ToggleText.ToColor(),
            ToggleHoverBack = Theme.ToggleHoverBack.ToColor(),
            ToggleHoverBorder = Theme.ToggleHoverBorder.ToColor(),

            TipBack = Theme.TipBack.ToColor(),
            TipBorder = Theme.TipBorder.ToColor(),
            TipDesc = Theme.TipDesc.ToColor(),
            TipRule = Theme.TipRule.ToColor(),
            TipKey = Theme.TipKey.ToColor(),
            TipWarn = Theme.TipWarn.ToColor();

        // Arrow colours by DiagramArrow.Divergence + 3; [3] is the plain arrow
        // Over: fewer rows than estimated; Under: more, or more read than returned
        public static readonly Color[] ArrowDivergence =
        {
            Theme.ArrowOver3.ToColor(),
            Theme.ArrowOver2.ToColor(),
            Theme.ArrowOver1.ToColor(),
            Theme.Arrow.ToColor(),
            Theme.ArrowUnder1.ToColor(),
            Theme.ArrowUnder2.ToColor(),
            Theme.ArrowUnder3.ToColor()
        };

        // Their borders, a shade darker
        public static readonly Color[] ArrowDivergenceEdge = ArrowDivergence.Select(c => Color.FromArgb(
            (int)Math.Round(c.R * Theme.ArrowEdgeShade.Value), (int)Math.Round(c.G * Theme.ArrowEdgeShade.Value), (int)Math.Round(c.B * Theme.ArrowEdgeShade.Value))).ToArray();

        // Only the kinds that have a bar
        public static readonly IReadOnlyDictionary<ShareKind, Color> ShareBars = new Dictionary<ShareKind, Color>
        {
            [ShareKind.Cost] = Theme.BarCost.ToColor(),
            [ShareKind.Duration] = Theme.BarDuration.ToColor(),
            [ShareKind.Cpu] = Theme.BarCpu.ToColor(),
            [ShareKind.Reads] = Theme.BarReads.ToColor(),
            [ShareKind.Thread] = Theme.BarThread.ToColor(),
            [ShareKind.Compile] = Theme.BarCompile.ToColor(),
            [ShareKind.Wait] = Theme.BarWait.ToColor(),
            [ShareKind.Memory] = Theme.BarMemory.ToColor(),
            [ShareKind.Statistics] = Theme.BarStatistics.ToColor(),
        };

        // A fifth darker than the bar
        public static Color ShareBarOutline(Color bar) => Color.FromArgb(bar.R * 4 / 5, bar.G * 4 / 5, bar.B * 4 / 5);

        // By token kind, as in the statement text panel
        public static readonly Color[] Sql = Enumerable.Range(0, SyntaxPalette.SsmsLight.Count)
            .Select(i => SyntaxPalette.SsmsLight[(TokenKind)i]).Select(c => Color.FromArgb(SyntaxPalette.Red(c), SyntaxPalette.Green(c), SyntaxPalette.Blue(c))).ToArray();

        public static readonly float NotRunOpacity = (float)Theme.NotRunOpacity.Value;
    }
}
