using System;
using System.Collections.Generic;

namespace ExecutionPlan.Core
{
    // A row of the Properties panel: name, value as written and the rows under it (an object, a list, a counter's threads)
    public sealed class PlanProperty
    {
        public PlanProperty(string name, string value, IReadOnlyList<PlanProperty> children = null)
        {
            Name = name; Value = value ?? ""; Children = children ?? NoChildren;
        }

        public string Name { get; }
        public string Value { get; }
        public IReadOnlyList<PlanProperty> Children { get; }
        // Value a warning rests on (red in the tooltip too); a row with such a row under it is marked as well
        public bool Marked { get; internal set; }
        // The group the panel shows the row in (Common, Actual, Memory Grant, ...); null: not grouped
        public string Category { get; internal set; }
        // Percent after the value ("507 (27.3%)") and what it is a share of, drawn as a bar in that colour; null: no share
        public double? Share { get; internal set; }
        public ShareKind ShareKind { get; internal set; }
        // How the tooltip shows the row, and its lines for a section: decided where the row is made, so panel and tooltip share one list in one order
        internal TipShow Show { get; set; }
        internal IReadOnlyList<string> Lines { get; set; }

        public static readonly IReadOnlyList<PlanProperty> NoChildren = Array.Empty<PlanProperty>();

        // This row with children under it (a counter's threads), the rest as it is
        public PlanProperty WithChildren(IReadOnlyList<PlanProperty> children) =>
            new PlanProperty(Name, Value, children) { Marked = Marked, Category = Category, Share = Share, ShareKind = ShareKind, Show = Show, Lines = Lines };
        public override string ToString() => Name + " = " + Value;
    }

    // How the tooltip shows a row: in its property table, in a table of the group (memory grant, waits, SET options,
    // trace flags, dispatcher), as a section (expression, seek's key sets, list), or not at all (only the panel:
    // switches not set, SQL handles, warnings, which have their own block)
    internal enum TipShow { Row, Table, Expression, Seek, Lines, None }
}
