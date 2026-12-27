using ExecutionPlan.Core;
using System.Collections.Generic;

namespace ExecutionPlan.Viewer
{
    // "Parameters" grid: a row per parameter of ParameterList with its data type (upper case), the compiled (sniffed)
    // value and the runtime one; Differs is ticked when both are known and differ. Plan order. Columns are the designer's, a row's values are Fields
    public partial class ParametersGrid : RowGridControl, IStatementGrid
    {
        // The values of a row, in the order of the cells of MakeRow; a column shows the one its FieldName names
        public static readonly IReadOnlyList<GridField> Fields = new[]
        {
            new GridField("Parameter", typeof(string)),
            new GridField("DataType", typeof(string)),
            new GridField("CompiledValue", typeof(string)),
            new GridField("RuntimeValue", typeof(string)),
            new GridField("Differs", typeof(bool)),
        };

        private readonly RowGridEngine<PlanParameter> _rows;

        public ParametersGrid()
        {
            InitializeComponent();
            _rows = new RowGridEngine<PlanParameter>(_grid, _view, MakeRow);
            _rows.BindColumns(Fields);
            _rows.Start();
            Attach(_rows);
        }

        // Shows the parameters of one statement (or nothing for null / a statement without a ParameterList)
        public void LoadStatement(PlanStatement st) => _rows.SetItems(st?.Parameters);

        private static GridRow<PlanParameter> MakeRow(PlanParameter p) => new GridRow<PlanParameter>
        {
            Item = p,
            Cells = new object[] { p.Name, p.DataType?.ToUpperInvariant(), p.CompiledValue, p.RuntimeValue, p.Differs }
        };
    }
}
