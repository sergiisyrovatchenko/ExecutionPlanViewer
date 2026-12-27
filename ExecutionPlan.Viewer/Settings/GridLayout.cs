using DevExpress.Utils.Menu;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Localization;
using DevExpress.XtraGrid.Views.Grid;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace ExecutionPlan.Viewer
{
    // Remembers column widths, order and hidden columns of a grid in UserSettings (a key per grid,
    // "Name=width,position,designer width,designer position;...", position -1: hidden), restores them when attached and
    // saves them, debounced, on a change
    // The column menu gets "Restore Default Layout" (the designer's columns and sort, no filter); no grouping or Best
    // Fit, and no Hide This Column or Column Chooser where the designer forbids hiding (AllowQuickHideColumns off)
    // Matched by Name, so adding a column keeps the rest. A column whose width or place the designer changed since the
    // save takes the designer's, so a layout edited there is what the grid shows; an entry without them does too
    public static class GridLayout
    {
        public static void Attach(RowGridControl grid, string key, UserSettings settings, Action restored = null) => Attach(grid.View, key, settings, restored);

        // restored: what the grid sets over its designer's layout (a grouping), again after Restore Default Layout
        public static void Attach(GridView view, string key, UserSettings settings, Action restored = null)
        {
            var grid = view.GridControl;
            view.OptionsCustomization.AllowColumnMoving = true;
            // The designer's width and place of each column (as the grid was built, before any layout)
            var designer = view.Columns.Cast<GridColumn>().ToDictionary(c => c, c => new KeyValuePair<int, int>(c.Width, c.VisibleIndex));
            Restore(view, designer, key, settings);
            var save = Debounced(() => { if (!grid.IsDisposed) Save(designer, key, settings); }, grid);
            view.ColumnWidthChanged += (s, e) => save();
            view.ColumnPositionChanged += (s, e) => save();

            var sort = view.SortInfo.Cast<GridColumnSortInfo>().Select(i => new GridColumnSortInfo(i.Column, i.SortOrder)).ToArray();
            view.PopupMenuShowing += (s, e) =>
            {
                if (e.MenuType != GridMenuType.Column) return;
                ColumnMenu(e.Menu, view.OptionsCustomization.AllowQuickHideColumns);
                e.Menu.Items.Add(new DXMenuItem(RestoreDefaultLayout, (o, a) => { RestoreDesigner(view, designer, sort); restored?.Invoke(); save(); })
                    { BeginGroup = true, ImageOptions = { SvgImage = Icons.Get(Icons.ResetLayout) } });
            };
        }

        // The caption of the column menu's item that gives a grid its designer's layout back
        public const string RestoreDefaultLayout = "Restore Default Layout";

        // Column menu's items by GridStringId: the window's icons in place of DevExpress's, none where there is none
        // here; the Best Fit items go (widths are the designer's or the user's, kept by the layout)
        private static readonly Dictionary<GridStringId, string> MenuIcons = new Dictionary<GridStringId, string>
        {
            [GridStringId.MenuColumnSortAscending] = Icons.SortAscending,
            [GridStringId.MenuColumnSortDescending] = Icons.SortDescending,
            [GridStringId.MenuColumnClearSorting] = Icons.ClearSort,
            [GridStringId.MenuColumnClearAllSorting] = Icons.ClearSort,
            [GridStringId.MenuColumnRemoveColumn] = Icons.HideColumn,
            [GridStringId.MenuColumnColumnCustomization] = Icons.ColumnChooser,
            [GridStringId.MenuColumnClearFilter] = Icons.ClearFilter,
            [GridStringId.MenuColumnFilterEditor] = Icons.Filter,
        };

        private static void ColumnMenu(DXPopupMenu menu, bool hiding)
        {
            foreach (var item in menu.Items.ToList())
            {
                if (!(item.Tag is GridStringId id)) continue;
                if (id == GridStringId.MenuColumnBestFit || id == GridStringId.MenuColumnBestFitAllColumns || id == GridStringId.MenuColumnGroup
                    || id == GridStringId.MenuColumnGroupBox || !hiding && (id == GridStringId.MenuColumnRemoveColumn || id == GridStringId.MenuColumnColumnCustomization))
                {
                    menu.Items.Remove(item);
                    continue;
                }
                item.ImageOptions.Image = null;
                item.ImageOptions.SvgImage = MenuIcons.TryGetValue(id, out var icon) ? Icons.Get(icon) : null;
            }
        }

        // The designer's widths, order and hidden columns, its sort, no filter
        private static void RestoreDesigner(GridView view, Dictionary<GridColumn, KeyValuePair<int, int>> designer, GridColumnSortInfo[] sort)
        {
            view.BeginUpdate();
            try
            {
                view.ActiveFilter.Clear();
                view.SortInfo.ClearAndAddRange(sort);
                // Hidden first, then left to right: each place set once the ones before it are where they belong
                foreach (var kv in designer.OrderBy(kv => kv.Value.Value))
                {
                    kv.Key.Width = kv.Value.Key;
                    kv.Key.VisibleIndex = kv.Value.Value;
                }
            }
            finally { view.EndUpdate(); }
        }

        // An action that runs half a second after the last call (a drag fires a change per pixel)
        private static Action Debounced(Action action, Control owner)
        {
            var timer = new Timer { Interval = 500 };
            timer.Tick += (s, e) => { timer.Stop(); action(); };
            owner.Disposed += (s, e) => timer.Dispose();
            return () => { timer.Stop(); timer.Start(); };
        }

        private static void Restore(GridView view, Dictionary<GridColumn, KeyValuePair<int, int>> designer, string key, UserSettings settings)
        {
            var saved = settings.Get(key);
            if (string.IsNullOrEmpty(saved)) return;

            var order = new List<KeyValuePair<int, GridColumn>>();
            foreach (var entry in saved.Split(';'))
            {
                var eq = entry.LastIndexOf('=');
                if (eq <= 0) continue;
                var name = entry.Substring(0, eq);
                var parts = entry.Substring(eq + 1).Split(',');
                var col = view.Columns.ColumnByName(name);
                if (col == null || !designer.TryGetValue(col, out var d) || parts.Length < 4) continue; // No designer figures: the designer's layout
                int Part(int i) => int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : int.MinValue;
                // Only over the designer's figure it was saved over: one the designer changed since is the designer's
                var width = Part(0);
                if (Part(2) == d.Key && width >= 10 && width <= 4000) col.Width = width;
                var index = Part(1);
                if (Part(3) != d.Value || index == int.MinValue) continue;
                if (index < 0) col.VisibleIndex = -1; // Hidden
                else order.Add(new KeyValuePair<int, GridColumn>(index, col));
            }

            // The saved order left to right; fixed columns stay in front, unknown columns keep their place after
            bool Fixed(GridColumn c) => c.Fixed != FixedStyle.None;
            var next = designer.Keys.Count(Fixed);
            foreach (var kv in order.OrderBy(kv => kv.Key))
            {
                if (Fixed(kv.Value)) continue;
                kv.Value.VisibleIndex = Math.Min(next++, designer.Count - 1);
            }
        }

        private static void Save(Dictionary<GridColumn, KeyValuePair<int, int>> designer, string key, UserSettings settings)
        {
            string N(int v) => v.ToString(CultureInfo.InvariantCulture);
            var value = string.Join(";", designer.Select(kv => kv.Key.Name + "=" + N(kv.Key.Width) + "," + N(kv.Key.VisibleIndex) + "," + N(kv.Value.Key) + "," + N(kv.Value.Value)));
            if (settings.Get(key) == value) return;
            settings.Set(key, value);
            settings.Save();
        }
    }
}
