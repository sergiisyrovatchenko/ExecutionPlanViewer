using Microsoft.VisualStudio.Shell;
using System;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace ExecutionPlan.SSMS
{
    // Takes the plans of a query window before SSMS draws them: its tab is made as SSMS makes it, with PlanPane inside,
    // and its own diagrams, nearly all of the time a plan takes, only once they are asked for
    // Private members of SSMS 22: without one of them nothing is taken, PlanHook covers the plan SSMS draws
    internal sealed class QueryPlans
    {
        public const string WindowType = "Microsoft.SqlServer.Management.UI.VSIntegration.Editors.SqlScriptEditorControl";

        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const int Actual = 1, Estimated = 2; // In the action a plan comes with, and as SSMS's ShowPlanType

        // The results of the windows taken, or tried to
        private static readonly ConditionalWeakTable<object, object> Taken = new ConditionalWeakTable<object, object>();

        private readonly object _results;
        private readonly TabControl _tabs;
        private readonly Delegate _draw, _menu;
        private readonly FieldInfo _page, _folder, _site;
        private readonly MethodInfo _initialize, _addGraphs;
        private readonly int _icon, _estimatedIcon;

        // Called for every window that appears in a query window: its results are made after it
        public static void TakeOver(Control window)
        {
            try
            {
                var results = window.GetType().GetField("m_sqlResultsControl", Any)?.GetValue(window);
                if (results == null || Taken.TryGetValue(results, out _)) return;
                Taken.Add(results, null);
                new QueryPlans(results);
            }
            catch (Exception ex) { ActivityLog.TryLogError("ExecutionPlan.SSMS", ex.ToString()); }
        }

        private QueryPlans(object results)
        {
            _results = results;
            var type = results.GetType();
            _page = Field(type, "m_showPlanPage");
            _folder = Field(type, "m_defResultsDirectory");
            _site = Field(type, "m_rawSP");
            _tabs = (TabControl)Field(type, "m_resultsTabCtrl").GetValue(results);
            _icon = (int)_tabs.GetType().GetProperty("ShowPlanImageIndex", Any).GetValue(null);
            _estimatedIcon = (int)_tabs.GetType().GetProperty("EstimatedShowPlanImageIndex", Any).GetValue(null);
            _initialize = _page.FieldType.GetMethod("Initialize", Any) ?? throw new MissingMethodException("Initialize");
            _addGraphs = _page.FieldType.GetMethod("AddGraphs", Any) ?? throw new MissingMethodException("AddGraphs");
            _menu = Delegate.CreateDelegate(_initialize.GetParameters()[0].ParameterType, results, "DisplayPopupMenu");

            // SSMS calls its method through this delegate, from the thread that runs the query
            var draw = Field(type, "m_ProcessSpecialActionOnBatchInvoker");
            _draw = (Delegate)draw.GetValue(results) ?? throw new MissingFieldException(draw.Name);
            var args = draw.FieldType.GetMethod("Invoke").GetParameters().Select(p => Expression.Parameter(p.ParameterType)).ToArray();
            Action<object[]> onPlan = OnPlan;
            draw.SetValue(results, Expression.Lambda(draw.FieldType, Expression.Invoke(Expression.Constant(onPlan),
                Expression.NewArrayInit(typeof(object), args.Select(a => Expression.Convert(a, typeof(object))))), args).Compile());
        }

        private static FieldInfo Field(Type type, string name) => type.GetField(name, Any) ?? throw new MissingFieldException(type.Name, name);

        // args: the action, the plan as SSMS's graphs and its XML
        private void OnPlan(object[] args)
        {
            try
            {
                var action = Convert.ToInt32(args[0]);
                var parse = args[1].GetType().GetElementType().GetMethod("ParseShowPlanXML", Any) ?? throw new MissingMethodException("ParseShowPlanXML");
                var pane = args[2] is string ? Pane((action & Estimated) != 0) : null;
                if (pane != null)
                {
                    var page = pane.Parent;
                    if (pane.ChoseSsms)
                    {
                        _addGraphs.Invoke(page, new[] { args[1], args[2], false });
                        pane.AddPlan((string)args[2], null);
                        return;
                    }
                    // SSMS's graphs are let go (0.4 GB for a plan of 25 MB), it makes them again if its plan is asked for
                    object xml = args[2], kind = Enum.ToObject(parse.GetParameters()[1].ParameterType, (action & Actual) != 0 ? Actual : Estimated);
                    pane.AddPlan((string)xml, () => _addGraphs.Invoke(page, new[] { parse.Invoke(null, new[] { xml, kind }), xml, false }));
                    return;
                }
            }
            catch (Exception ex) { ActivityLog.TryLogError("ExecutionPlan.SSMS", ex.ToString()); }
            _draw.DynamicInvoke(args);
        }

        // The pane of the plan tab, made with it for the first plan of a run; null when SSMS made the tab itself
        private PlanPane Pane(bool estimated)
        {
            if (_page.GetValue(_results) is TabPage made) return made.Controls.OfType<PlanPane>().FirstOrDefault();
            var page = (TabPage)Activator.CreateInstance(_page.FieldType, Any, null, new[] { _folder.GetValue(_results) }, null);
            _initialize.Invoke(page, new[] { _menu, _site.GetValue(_results) });
            page.ImageIndex = estimated ? _estimatedIcon : _icon;
            page.Text = "Execution plan";
            var pane = new PlanPane();
            page.Controls.Add(pane);
            _page.SetValue(_results, page);
            _tabs.Controls.Add(page);
            return pane;
        }
    }
}
