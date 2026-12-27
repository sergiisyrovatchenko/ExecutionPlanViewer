using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

[assembly: AssemblyTitle("Execution Plan Viewer Core")]
[assembly: AssemblyDescription("Execution Plan Viewer for SQL Server")]
[assembly: AssemblyCompany("Sergii Syrovatchenko")]
[assembly: AssemblyProduct("Execution Plan Viewer Core")]
[assembly: AssemblyCopyright("Sergii Syrovatchenko")]
[assembly: ComVisible(false)]
[assembly: Guid("2f6b8e41-7c3a-4d5e-9b0f-6a1c2d3e4f50")]
// version: ..\Version.cs (linked)

// the unit tests reach the internal helpers (DiagramIcons.PictureOf, ...)
[assembly: InternalsVisibleTo("ExecutionPlan.AutoTests.Core")]
[assembly: InternalsVisibleTo("ExecutionPlan.AutoTests.Render")]
[assembly: InternalsVisibleTo("ExecutionPlan.AutoTests.Viewer")]
[assembly: InternalsVisibleTo("ExecutionPlan.AutoTests.SSMS")]
