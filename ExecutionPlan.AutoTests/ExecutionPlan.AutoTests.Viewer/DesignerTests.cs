using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ExecutionPlan.Core;
using ExecutionPlan.Viewer;
using static ExecutionPlan.Tests.FormProbe;

namespace ExecutionPlan.Tests
{
    // What keeps the windows and panels (Name.cs + Name.Designer.cs + Name.resx) open in the Visual Studio designer:
    // InitializeComponent holds only what it reads back, the designed class is the first of its file, the three files belong
    // together in the project, and each is created with its parameterless constructor (the one the designer and the toolbox use)
    [TestClass]
    public class DesignerTests
    {
        #region Designer files

        // Project folder and name of each
        private static readonly string[] Designed = { @"Forms\MainForm", @"Forms\ConnectForm", @"Forms\ErrorForm", @"Controls\PlanView", @"Controls\OverviewPage", @"Controls\XmlTreePanel",
            @"Grids\StatementGrid", @"Grids\OperatorGrid", @"Grids\TableIoGrid", @"Grids\MemoryGrantsGrid", @"Grids\WarningsGrid", @"Grids\IndexesGrid", @"Grids\StatsGrid", @"Grids\WaitsGrid", @"Grids\ParametersGrid", @"Grids\OverviewGrid",
            @"Compare\CompareView", @"Deadlocks\DeadlockView", @"Deadlocks\DeadlockGrid" };

        private static string ViewerDir => Path.Combine(Path.GetDirectoryName(Samples.Dir), "ExecutionPlan.Viewer");

        [TestMethod]
        public void InitializeComponent_IsWhatTheDesignerReadsBack()
        {
            foreach (var path in Designed)
            {
                var name = Path.GetFileName(path);
                var designer = File.ReadAllText(Path.Combine(ViewerDir, path + ".Designer.cs"));
                var start = designer.IndexOf("private void InitializeComponent()", StringComparison.Ordinal);
                Assert.IsTrue(start > 0, name + ": InitializeComponent is in " + name + ".Designer.cs");
                var end = designer.IndexOf("#endregion", start, StringComparison.Ordinal);
                var body = designer.Substring(start, end - start);
                // One statement per entry: Visual Studio wraps a long one (ShortcutKeys, AddRange) over several lines
                var lines = new List<string>();
                var pending = "";
                foreach (var raw in body.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("//")))
                {
                    pending = pending.Length == 0 ? raw : pending + " " + raw;
                    if (pending.EndsWith(";") || pending == "{" || pending == "}") { lines.Add(pending); pending = ""; } // An array initializer ({ ... }) stays in its statement
                }
                if (pending.Length > 0) lines.Add(pending);
                foreach (var line in lines)
                {
                    Assert.IsFalse(line.Contains("=>"), name + ": no lambda: " + line);
                    Assert.IsFalse(Regex.IsMatch(line, @"^(var|foreach|for|if|while|switch|using)\b"), name + ": no locals or control flow: " + line);
                    Assert.IsFalse(Regex.IsMatch(line, @"new [\w.]+(\([^)]*\))?\s*\{\s*\w+\s*="), name + ": no object initializer: " + line);
                    Assert.IsTrue(line.StartsWith("this.") || line.StartsWith("((System.ComponentModel.ISupportInitialize)") || line.StartsWith("{") || line.StartsWith("}")
                        || line == "System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(" + name + "));" // The form's .resx (images)
                        // Designer's own locals of a dock panel's header buttons (their images and appearance)
                        || Regex.IsMatch(line, @"^(DevExpress\.XtraBars\.Docking\.CustomHeaderButtonImageOptions customHeaderButtonImageOptions|DevExpress\.Utils\.SerializableAppearanceObject serializableAppearanceObject)\d+ = new [\w.]+\(\);$")
                        || Regex.IsMatch(line, @"^customHeaderButtonImageOptions\d+\.\w+ = .+;$") // And their images (the .resx)
                        // And of a list box's HTML templates
                        || Regex.IsMatch(line, @"^DevExpress\.Utils\.Html\.HtmlTemplate htmlTemplate\d+ = new DevExpress\.Utils\.Html\.HtmlTemplate\(\);$")
                        || Regex.IsMatch(line, @"^htmlTemplate\d+\.\w+ = .+;$")
                        // And of a bar item's tooltip
                        || Regex.IsMatch(line, @"^DevExpress\.Utils\.(SuperToolTip superToolTip|ToolTipItem toolTipItem)\d+ = new DevExpress\.Utils\.\w+\(\);$")
                        || Regex.IsMatch(line, @"^toolTipItem\d+\.\w+ = .+;$|^superToolTip\d+\.Items\.Add\(toolTipItem\d+\);$")
                        || line.StartsWith("private void InitializeComponent") || Regex.IsMatch(line, @"^this\.\w+[,}]|^this\.\w+\}\);$"),
                        name + ": every statement is on this or on one of its fields: " + line);
                }
                Assert.IsTrue(designer.Contains("partial class " + name), name + ": the designer half of a partial class");
            }
        }

        [TestMethod]
        public void TheDesignedClass_IsFirstInItsFile_AndTheFilesBelongTogether()
        {
            var project = File.ReadAllText(Path.Combine(ViewerDir, "ExecutionPlan.Viewer.csproj"));
            foreach (var path in Designed)
            {
                var name = Path.GetFileName(path);
                var include = Regex.Escape(path);
                var code = File.ReadAllText(Path.Combine(ViewerDir, path + ".cs"));
                var first = Regex.Match(code, @"\b(class|struct|interface|enum)\s+(\w+)");
                Assert.AreEqual(name, first.Groups[2].Value, name + ".cs: the designer opens the first class of the file");
                Assert.IsTrue(Regex.IsMatch(code, @"partial class " + name + @"\b"), name + ": partial");
                Assert.IsTrue(code.Contains("InitializeComponent();"), name + ": the constructor builds the designed controls");
                Assert.IsTrue(File.Exists(Path.Combine(ViewerDir, path + ".resx")), name + ".resx");
                Assert.IsTrue(Regex.IsMatch(project, @"<Compile Include=""" + include + @"\.Designer\.cs"">\s*<DependentUpon>" + name + @"\.cs</DependentUpon>"), name + ".Designer.cs under " + name + ".cs in the project");
                Assert.IsTrue(Regex.IsMatch(project, @"<EmbeddedResource Include=""" + include + @"\.resx"">\s*<DependentUpon>" + name + @"\.cs</DependentUpon>"), name + ".resx under " + name + ".cs in the project");
            }
        }

        [TestMethod]
        public void EveryDesignedWindow_IsCreatedLikeTheDesignerCreatesIt()
        {
            Samples.OnStaThread(() =>
            {
                foreach (var name in Designed.Select(Path.GetFileName))
                {
                    var type = typeof(MainForm).Assembly.GetType("ExecutionPlan.Viewer." + name, true);
                    var ctor = type.GetConstructor(Type.EmptyTypes);
                    Assert.IsNotNull(ctor, name + ": a parameterless constructor");
                    using (var control = (Control)ctor.Invoke(null))
                    {
                        control.CreateControl();
                        // PlanView holds the diagram alone, added when its tab is first shown; its designer has the timers
                        if (control is PlanView) continue;
                        Assert.IsTrue(control.Controls.Count > 0, name + ": InitializeComponent put its controls on it");
                    }
                }
            });
        }

        #endregion

        #region Grids

        // Every column of the designer names a field of its grid (FieldName): one that names none, added or renamed
        // there, would stay empty; a button column has no value and names none
        [TestMethod]
        public void TheDesignersColumns_NameTheGridsFields()
        {
            Samples.OnStaThread(() =>
            {
                var grids = typeof(RowGridControl).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(RowGridControl))).ToList();
                Assert.AreEqual(14, grids.Count, "the flat grids: " + string.Join(", ", grids.Select(t => t.Name)));
                foreach (var type in grids)
                {
                    var fields = ((IReadOnlyList<GridField>)type.GetField("Fields").GetValue(null));
                    var names = fields.Select(f => f.Name).ToList();
                    Assert.AreEqual(names.Count, names.Distinct().Count(), type.Name + ": one field per name");
                    using (var grid = (RowGridControl)Activator.CreateInstance(type))
                    {
                        Assert.IsTrue(grid.View.Columns.Count > 0, type.Name + ": columns");
                        foreach (DevExpress.XtraGrid.Columns.GridColumn col in grid.View.Columns)
                        {
                            // Button column (the Overview's close cross) shows its editor's button, no value
                            if (col.FieldName.Length == 0 && col.ColumnEdit is DevExpress.XtraEditors.Repository.RepositoryItemButtonEdit) continue;
                            Assert.IsTrue(names.Contains(col.FieldName), type.Name + "." + col.Name + ": FieldName \"" + col.FieldName + "\" is one of " + type.Name + ".Fields");
                            Assert.AreEqual(fields.First(f => f.Name == col.FieldName).Type, col.UnboundDataType, type.Name + "." + col.Name + ": the field's type");
                            Assert.AreEqual(DevExpress.XtraGrid.ColumnSortMode.Custom, col.SortMode, type.Name + "." + col.Name + ": the grid's sort (nulls last)");
                        }
                    }
                }

                // Statements grid shows the columns of the statements table, in its order
                using (var grid = new StatementGrid())
                {
                    var columns = grid.View.Columns.Cast<DevExpress.XtraGrid.Columns.GridColumn>().ToList();
                    CollectionAssert.AreEqual(StatementColumns.All.Select(c => c.Header).ToList(),
                        columns.Where(c => c.Visible).OrderBy(c => c.VisibleIndex).Concat(columns.Where(c => !c.Visible)).Select(c => c.Caption).ToList(),
                        "the Statements grid's captions are the statements table's headers, the hidden ones last");
                    Assert.AreEqual("Non-parallel Reason", columns.First(c => !c.Visible).Caption, "the Properties panel's figures hidden at first");
                    CollectionAssert.AreEqual(new[] { "Batch", "STMT", "Cost", "Statement", "Duration", "CPU", "Wait", "Reads", "UDF" },
                        columns.Where(c => !c.OptionsColumn.AllowShowHide).Select(c => c.Caption).ToArray(), "the columns that cannot be hidden");
                    Assert.IsTrue(grid.View.OptionsCustomization.AllowFilter && grid.View.OptionsMenu.EnableColumnMenu && !grid.View.OptionsCustomization.AllowGroup,
                        "filters and the column menu, no grouping");
                    CollectionAssert.AreEqual(new[] { "Max used", "Requested", "Required", "Desired", "Serial Required", "Serial Desired", "Last Requested", "UDF CPU", "Operators",
                        "Cost", "Compile", "Duration", "CPU", "Wait", "Reads", "UDF", "Missing", "Warnings", "Plan", "Compile", "Granted" },
                        grid.View.Columns.Cast<DevExpress.XtraGrid.Columns.GridColumn>().OrderBy(c => c.VisibleIndex).Where(c => c.ImageOptions.SvgImage != null).Select(c => c.Caption).ToArray(),
                        "the status bar's icons over the columns of its figures");
                }

                // Saved width and place apply over the designer's they were saved over; where the designer changed
                // since, or they were saved without its figures, the designer's apply
                DevExpress.XtraGrid.Columns.GridColumn Cost(string saved)
                {
                    var grid = new OperatorGrid();
                    var settings = new UserSettings();
                    settings.Set("grid.test", saved);
                    GridLayout.Attach(grid, "grid.test", settings);
                    return grid.View.Columns.ColumnByFieldName("OperatorCost");
                }
                int designerWidth, designerIndex;
                using (var plain = new OperatorGrid()) { var c = plain.View.Columns.ColumnByFieldName("OperatorCost"); designerWidth = c.Width; designerIndex = c.VisibleIndex; }
                var same = Cost("colOperatorCost=123,0," + designerWidth + "," + designerIndex);
                Assert.IsTrue(same.Width == 123 && same.VisibleIndex == 0, "the user's width and place over the same designer's");
                var changed = Cost("colOperatorCost=123,0," + (designerWidth + 5) + "," + (designerIndex + 1));
                Assert.IsTrue(changed.Width == designerWidth && changed.VisibleIndex == designerIndex, "the designer changed since: its width and place");
                var legacy = Cost("colOperatorCost=123,0");
                Assert.IsTrue(legacy.Width == designerWidth && legacy.VisibleIndex == designerIndex, "a layout without the designer's figures: the designer's");

                // Statements grid: a column hidden and one shown are saved and come back; Restore Default Layout brings
                // back the designer's columns and sort, no filter
                using (var first = new StatementGrid())
                {
                    var settings = new UserSettings();
                    GridLayout.Attach(first, "grid.test", settings);
                    var view = first.View;
                    var type = view.Columns.ColumnByFieldName("Type");
                    var operators = view.Columns.ColumnByFieldName("Operators");
                    var typeIndex = type.VisibleIndex;
                    type.Visible = false;
                    operators.VisibleIndex = 2;
                    view.Columns.ColumnByFieldName("DurationMs").SortOrder = DevExpress.Data.ColumnSortOrder.Descending;
                    view.ActiveFilterString = "[Batch] = 1";
                    using (var second = new StatementGrid())
                    {
                        // What the first one saves: its columns now
                        var saved = string.Join(";", view.Columns.Cast<DevExpress.XtraGrid.Columns.GridColumn>().Select(c =>
                        {
                            var designer = second.View.Columns.ColumnByName(c.Name);
                            return c.Name + "=" + c.Width + "," + c.VisibleIndex + "," + designer.Width + "," + designer.VisibleIndex;
                        }));
                        settings.Set("grid.second", saved);
                        GridLayout.Attach(second, "grid.second", settings);
                        Assert.IsFalse(second.View.Columns.ColumnByFieldName("Type").Visible, "a hidden column stays hidden");
                        Assert.AreEqual(2, second.View.Columns.ColumnByFieldName("Operators").VisibleIndex, "a column shown stays where it was put");
                    }

                    var menu = new DevExpress.XtraGrid.Menu.GridViewColumnMenu(view);
                    menu.Init(type);
                    var args = new DevExpress.XtraGrid.Views.Grid.PopupMenuShowingEventArgs(DevExpress.XtraGrid.Views.Grid.GridMenuType.Column, menu, (DevExpress.XtraGrid.Views.Grid.ViewInfo.GridHitInfo)null, true);
                    typeof(DevExpress.XtraGrid.Views.Grid.GridView).GetMethod("RaisePopupMenuShowing", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                        .Invoke(view, new object[] { args });
                    Assert.IsFalse(menu.Items.Cast<DevExpress.Utils.Menu.DXMenuItem>().Any(i => i.Tag is DevExpress.XtraGrid.Localization.GridStringId id
                        && (id == DevExpress.XtraGrid.Localization.GridStringId.MenuColumnGroup || id == DevExpress.XtraGrid.Localization.GridStringId.MenuColumnGroupBox)), "no grouping in the menu");
                    var items = menu.Items.Cast<DevExpress.Utils.Menu.DXMenuItem>().ToList();
                    Assert.IsFalse(items.Any(i => i.Tag is DevExpress.XtraGrid.Localization.GridStringId id
                        && (id == DevExpress.XtraGrid.Localization.GridStringId.MenuColumnBestFit || id == DevExpress.XtraGrid.Localization.GridStringId.MenuColumnBestFitAllColumns)), "no Best Fit");
                    Assert.AreSame(Icon("SortAscending"), items.Single(i => Equals(i.Tag, DevExpress.XtraGrid.Localization.GridStringId.MenuColumnSortAscending)).ImageOptions.SvgImage, "the window's icons");
                    Assert.AreSame(Icon("ColumnChooser"), items.Single(i => Equals(i.Tag, DevExpress.XtraGrid.Localization.GridStringId.MenuColumnColumnCustomization)).ImageOptions.SvgImage);
                    Assert.AreEqual(DevExpress.Utils.DefaultBoolean.True, view.OptionsCustomization.UseAdvancedCustomizationForm, "the Column Chooser: every column with a check box");
                    Assert.AreEqual(DevExpress.XtraGrid.Views.Grid.CustomizationFormSortMode.Default, view.OptionsCustomization.AdvancedCustomizationFormSortMode, "in the grid's order, the hidden ones as the Properties panel lists them");
                    var restore = menu.Items.Cast<DevExpress.Utils.Menu.DXMenuItem>().Single(i => i.Caption == GridLayout.RestoreDefaultLayout);
                    restore.GenerateClickEvent();
                    Assert.IsTrue(type.Visible && type.VisibleIndex == typeIndex && !operators.Visible, "the designer's columns again");
                    Assert.AreEqual(0, view.SortInfo.Count, "the designer's sort (none)");
                    Assert.IsTrue(view.ActiveFilter.IsEmpty, "no filter");
                }
            });
        }

        // Current row of a grid shows by its colour alone: no grid nor the Properties panel draws the dotted focus frame
        [TestMethod]
        public void NoGrid_DrawsAFocusFrame()
        {
            Samples.OnStaThread(() =>
            {
                using (var form = new MainForm())
                using (var connect = new ConnectForm())
                {
                    var controls = AllControls(form).Concat(AllControls(connect)).ToList();
                    var views = controls.OfType<DevExpress.XtraGrid.GridControl>().Select(g => (DevExpress.XtraGrid.Views.Grid.GridView)g.MainView).ToList();
                    var properties = controls.OfType<DevExpress.XtraVerticalGrid.PropertyGridControl>().ToList();
                    Assert.AreEqual(10, views.Count, "the flat grids and the Overview's");
                    Assert.AreEqual(1, properties.Count);
                    foreach (var v in views) Assert.AreEqual(DevExpress.XtraGrid.Views.Grid.DrawFocusRectStyle.None, v.FocusRectStyle, v.GridControl.Parent?.Name);
                    Assert.IsFalse(properties[0].OptionsView.ShowFocusedFrame);
                }
            });
        }

        #endregion

        #region Menus and icons

        // Right-click menus of the code boxes are the designer's (the BarManager's PopupContextMenu on each box): a
        // re-save in Visual Studio dropped the bindings, and the boxes had no menu at all. A server plan tab's query has its menu from QueryPanel.Bind
        [TestMethod]
        public void TheCodeBoxes_HaveTheirMenus()
        {
            Samples.OnStaThread(() =>
            {
                using (var form = new MainForm())
                {
                    var bars = Field<DevExpress.XtraBars.BarManager>(form, "_statusBars");
                    Assert.AreSame(Field<object>(form, "_statementsMenu"), bars.GetPopupContextMenu(Field<Control>(form, "_statements")), "the Statement text's menu");
                    Assert.AreSame(Field<object>(form, "_missingMenu"), bars.GetPopupContextMenu(Field<Control>(form, "_missing")), "the Missing indexes' menu");
                }
            });
        }

        // Title bar and taskbar show the application's icon (Resources\AppIcon.ico, the exe's too), not DevExpress's default
        [TestMethod]
        public void EveryWindow_HasTheApplicationsIcon()
        {
            Samples.OnStaThread(() =>
            {
                byte[] Bytes(System.Drawing.Icon icon)
                {
                    using (var stream = new MemoryStream()) { icon.Save(stream); return stream.ToArray(); }
                }
                var app = (System.Drawing.Icon)typeof(MainForm).Assembly.GetType("ExecutionPlan.Viewer.Properties.Resources")
                    .GetProperty("AppIcon", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).GetValue(null);
                using (var main = new MainForm())
                using (var connect = new ConnectForm())
                using (var error = new ErrorForm())
                    foreach (DevExpress.XtraEditors.XtraForm form in new System.Windows.Forms.Form[] { main, connect, error })
                    {
                        Assert.IsNotNull(form.IconOptions.Icon, form.Name + ": an icon of its own");
                        CollectionAssert.AreEqual(Bytes(app), Bytes(form.IconOptions.Icon), form.Name + ": the application's icon");
                        CollectionAssert.AreEqual(Bytes(app), Bytes(form.Icon), form.Name + ": the one Windows shows");
                    }
            });
        }

        // Icons of the menu commands are read back from MainForm.resx
        [TestMethod]
        public void TheContextMenus_HaveTheirIcons()
        {
            Samples.OnStaThread(() =>
            {
                using (var form = new MainForm())
                {
                    foreach (var name in new[] { "_diagramMenu", "_statementsMenu", "_missingMenu", "_queryMenu" })
                    {
                        var menu = Field<DevExpress.XtraBars.PopupMenu>(form, name);
                        foreach (DevExpress.XtraBars.BarItemLink link in menu.ItemLinks)
                            Assert.IsNotNull(link.Item.ImageOptions.SvgImage, name + ": an icon for " + link.Item.Caption);
                    }
                }
            });
        }

        #endregion
    }
}
