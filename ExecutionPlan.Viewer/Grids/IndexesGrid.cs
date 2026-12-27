using ExecutionPlan.Core;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ExecutionPlan.Viewer
{
    // "Indexes" grid: a row per index of the tables and views the statement works on (IndexSource.NameOf: no functions,
    // temporary tables or schema sys; a heap's index is empty), each once however many operators touch it
    // Once Refresh has read the server (Read), an object found shows all of its indexes with columns, sizes and usage
    // and what they tell together (Analyzed), the largest objects first; one not found keeps the plan's rows. Columns
    // and default sort are the designer's, a row's values are Fields
    public partial class IndexesGrid : RowGridControl, IStatementGrid
    {
        #region Columns and setup

        // The values of a row, in the order of the cells of MakeRow; a column shows the one its FieldName names
        public static readonly IReadOnlyList<GridField> Fields = new[]
        {
            new GridField("Database", typeof(string)),
            new GridField("Schema", typeof(string)),
            new GridField("Object", typeof(string)),
            new GridField("Index", typeof(string)),
            new GridField("Type", typeof(string)),
            new GridField("Columns", typeof(string)),
            new GridField("Includes", typeof(string)),
            new GridField("SizeKb", typeof(long)),
            new GridField("UncompressedKb", typeof(long)),
            new GridField("UnusedKb", typeof(long)),
            new GridField("Rows", typeof(long)),
            new GridField("Partitions", typeof(long)),
            new GridField("Seeks", typeof(long)),
            new GridField("Scans", typeof(long)),
            new GridField("Lookups", typeof(long)),
            new GridField("Updates", typeof(long)),
            new GridField("LastRead", typeof(DateTime)),
            new GridField("LastWrite", typeof(DateTime)),
            new GridField("PrimaryKey", typeof(bool)),
            new GridField("Unique", typeof(bool)),
            new GridField("Disabled", typeof(bool)),
            new GridField("Filter", typeof(string)),
            new GridField("TotalSizeKb", typeof(long)),
            new GridField("Unused", typeof(bool)),
            new GridField("Duplicated", typeof(bool)),
            new GridField("Overlapping", typeof(bool)),
            new GridField("PlanUsed", typeof(bool)),
            new GridField("SharePercent", typeof(double)),
        };

        // A row: an object's index by the plan's names, with what the server told of it (null: not read)
        public sealed class Entry
        {
            public PlanObject Object;
            public string Index;
            public ServerIndex Server;
            // The object's indexes together (Analyzed); null without the server's
            public long? TotalSizeKb;
            public double? SharePercent;
            public bool? Unused, Duplicated, Overlapping;
            // The statement's operators work on it (a row of the plan's always)
            public bool PlanUsed;
        }

        private readonly RowGridEngine<Entry> _rows;

        public IndexesGrid()
        {
            InitializeComponent();
            // A text the column cuts in full, as a long one (the plan's names, the key columns, the filter)
            _rows = new RowGridEngine<Entry>(_grid, _view, MakeRow, (e, i, value) => Cut(i, value) ?? RowGridEngine<Entry>.LongText(value));
            _rows.BindColumns(Fields);
            _rows.Start();
            Attach(_rows);
            ShowSizes(colTotalSize, colSize, colUncompressed, colUnusedKb);
            // A flag not read (a row of the plan's alone) is an empty cell, not a greyed check box
            var flags = new HashSet<DevExpress.XtraGrid.Columns.GridColumn> { colPrimaryKey, colUnique, colDisabled, colUnused, colDuplicated, colOverlapping };
            _view.CustomDrawCell += (s, e) =>
            {
                if (e.CellValue != null || !flags.Contains(e.Column)) return;
                e.Appearance.DrawBackground(e.Cache, e.Bounds);
                e.Handled = true;
            };
            // The other rows of the current row's object in a pale blue: the object's indexes as a group
            _view.RowStyle += (s, e) =>
            {
                if (!_severalObjects || e.RowHandle == _view.FocusedRowHandle || !(CurrentItem is Entry current) || !(_view.GetRow(e.RowHandle) is GridRow<Entry> row)
                    || !SameObject(row.Item.Object, current.Object)) return;
                e.Appearance.BackColor = GroupBack;
                e.HighPriority = true;
            };
            // The rows' styles are worked out anew (a repaint alone keeps the ones the view has cached)
            _view.FocusedRowChanged += (s, e) => _view.LayoutChanged();
        }

        private static readonly System.Drawing.Color GroupBack = System.Drawing.Color.FromArgb(0xEC, 0xF4, 0xFC);

        #endregion

        #region Groups and selection

        // Rows are of more than one object: the current one's are told apart (one object's are all its)
        private bool _severalObjects;

        private static bool SameObject(PlanObject a, PlanObject b) =>
            string.Equals(a.Database, b.Database, StringComparison.OrdinalIgnoreCase) && string.Equals(a.Schema, b.Schema, StringComparison.OrdinalIgnoreCase)
            && string.Equals(a.Table, b.Table, StringComparison.OrdinalIgnoreCase);

        // The text of a cell its column is too narrow for; null for one it shows whole
        private string Cut(int cell, object value)
        {
            if (!(value is string text)) return null;
            var column = _view.Columns.FirstOrDefault(c => Equals(c.Tag, cell));
            return column != null && System.Windows.Forms.TextRenderer.MeasureText(text, _view.PaintAppearance.Row.Font).Width + 6 > column.VisibleWidth ? text : null;
        }

        // Makes the row of the operator's index (a heap: of the object) current, silently; an operator without one leaves the selection
        public void SelectOperator(PlanStatement st, int nodeId)
        {
            var objects = st?.Operator(nodeId)?.Objects;
            if (objects == null || objects.Count == 0 || CurrentItem is Entry current && objects.Any(o => Matches(current, o))) return;
            _rows.SelectItem(e => objects.Any(o => Matches(e, o)));
        }

        // The row current, null for none
        [System.ComponentModel.Browsable(false)]
        public Entry CurrentItem => _rows.CurrentItem;

        private static bool Matches(Entry e, PlanObject o) => SameObject(e.Object, o) && string.Equals(e.Index, o.Index, StringComparison.OrdinalIgnoreCase);

        // What the panel's Refresh read for the plan shown (null: not read); the next LoadStatement shows it
        [System.ComponentModel.Browsable(false), System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public IndexesRead Read { get; set; }

        #endregion

        #region Rows

        // Objects of a statement's operators (an update's every index), each database.schema.object.index once, case aside, or the indexes the server has of them; null clears
        public void LoadStatement(PlanStatement st)
        {
            var read = Read;
            var entries = st?.Operators
                .SelectMany(op => op.Objects)
                .Where(o => IndexSource.NameOf(o) != null)
                .GroupBy(o => o.Database + "." + o.Schema + "." + o.Table + "." + o.Index, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .GroupBy(IndexSource.NameOf, StringComparer.OrdinalIgnoreCase)
                .SelectMany(g => read != null && read.Indexes.TryGetValue(g.Key, out var indexes) && indexes.Count > 0
                    ? Analyzed(g.ToList(), indexes)
                    : g.Select(o => new Entry { Object = o, Index = o.Index, PlanUsed = true }))
                .ToList();
            _severalObjects = entries != null && entries.Skip(1).Any(e => !SameObject(e.Object, entries[0].Object));
            _rows.SetItems(entries);
        }

        // Indexes of an object as the server has them (used: the statement's rows of it) with what they tell together:
        // the object's size and each one's share, and whether the statement works on it
        // Unused: no seek, scan, lookup or update since the server started, as far as the usage stats know. Duplicated:
        // another has the same key columns in the same order. Overlapping: its key leads another's or the reverse ([a]
        // and [a], [b] both, not [b]). Both of indexes with the same filter alone: with another one they hold other rows. A
        // heap and a columnstore index have no key columns to compare
        private static IEnumerable<Entry> Analyzed(List<PlanObject> used, List<ServerIndex> indexes)
        {
            var totalMb = indexes.Sum(i => i.SizeMb ?? 0);
            var total = indexes.Any(i => i.SizeMb.HasValue) ? Kb(totalMb) : null;
            var keys = indexes.Select(i => i.Type != null && i.Type.Contains("COLUMNSTORE") ? new List<string>() : KeyColumns(i.Columns)).ToList();
            for (var k = 0; k < indexes.Count; k++)
            {
                var i = indexes[k];
                bool duplicated = false, overlapped = false;
                for (var j = 0; j < indexes.Count && keys[k].Count > 0; j++)
                {
                    if (j == k || keys[j].Count == 0 || indexes[j].Filter != i.Filter) continue;
                    var common = Math.Min(keys[k].Count, keys[j].Count);
                    if (!keys[k].Take(common).SequenceEqual(keys[j].Take(common), StringComparer.OrdinalIgnoreCase)) continue;
                    if (keys[k].Count == keys[j].Count) duplicated = true; else overlapped = true;
                }
                var index = i.Name == null ? null : "[" + i.Name.Replace("]", "]]") + "]";
                yield return new Entry
                {
                    Object = used[0],
                    Index = index,
                    Server = i,
                    PlanUsed = used.Any(o => string.Equals(o.Index, index, StringComparison.OrdinalIgnoreCase)),
                    TotalSizeKb = total,
                    SharePercent = i.SizeMb.HasValue && totalMb > 0 ? Figures.RoundPercent((double)(i.SizeMb.Value / totalMb * 100)) : (double?)null,
                    Unused = (i.Seeks ?? 0) + (i.Scans ?? 0) + (i.Lookups ?? 0) + (i.Updates ?? 0) == 0,
                    Duplicated = duplicated,
                    Overlapping = overlapped,
                };
            }
        }

        // The columns of a list as the server writes it ("[a], [b]]c]"), each bracketed
        private static List<string> KeyColumns(string columns)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(columns)) return list;
            for (var i = 0; i < columns.Length; i++)
            {
                if (columns[i] != '[') continue;
                var start = i;
                for (i++; i < columns.Length; i++)
                    if (columns[i] == ']') { if (i + 1 < columns.Length && columns[i + 1] == ']') i++; else break; }
                list.Add(columns.Substring(start, Math.Min(i, columns.Length - 1) - start + 1));
            }
            return list;
        }

        private static long? Kb(decimal? mb) => mb.HasValue ? (long)Math.Round(mb.Value * 1024) : (long?)null;

        private static readonly int ColumnsCell = GridField.IndexOf(Fields, "Columns");

        // Row; index columns of a duplicated index in the critical warnings' red, of an overlapping one in the other
        // warnings' yellow (the Warnings grid's)
        private static GridRow<Entry> MakeRow(Entry e)
        {
            var o = e.Object;
            var s = e.Server;
            var row = new GridRow<Entry>
            {
                Item = e,
                Cells = s == null
                    ? new object[] { o.Database, o.Schema, o.Table, e.Index, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, true, null }
                    : new object[]
                    {
                        o.Database, o.Schema, o.Table, e.Index, s.Type, s.Columns, s.Includes,
                        GridCell.Of(Kb(s.SizeMb)), GridCell.Of(Kb(s.UncompressedMb)), GridCell.Of(Kb(s.UnusedMb)),
                        GridCell.Of(s.Rows), GridCell.Of(s.Partitions), GridCell.Of(s.Seeks), GridCell.Of(s.Scans),
                        GridCell.Of(s.Lookups), GridCell.Of(s.Updates), GridCell.Of(s.LastRead), GridCell.Of(s.LastWrite),
                        s.IsPrimaryKey, s.IsUnique, s.IsDisabled, s.Filter,
                        GridCell.Of(e.TotalSizeKb), GridCell.Of(e.Unused), GridCell.Of(e.Duplicated), GridCell.Of(e.Overlapping),
                        e.PlanUsed, GridCell.Of(e.SharePercent)
                    }
            };
            if (e.Duplicated == true) row.Fill(ShareKind.Duration, ColumnsCell);
            else if (e.Overlapping == true) row.Fill(ShareKind.Statistics, ColumnsCell);
            return row;
        }

        #endregion
    }
}
