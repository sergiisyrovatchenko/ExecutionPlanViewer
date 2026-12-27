using Microsoft.VisualStudio.Shell;
using System;
using System.Runtime.InteropServices;
using System.Threading;
using Task = System.Threading.Tasks.Task;

namespace ExecutionPlan.SSMS
{
    // The extension's entry point, registered in ExecutionPlan.SSMS.pkgdef: watches for plans while SSMS runs
    [Guid("3f0c7a52-8d1e-4b6f-a2c4-91e5d7b80c36")]
    public sealed class SsmsPackage : AsyncPackage
    {
        private PlanHook _hook;

        protected override async Task InitializeAsync(CancellationToken cancellationToken, IProgress<ServiceProgressData> progress)
        {
            await JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            _hook = new PlanHook();
            RegisterEditorFactory(new PlanEditorFactory());
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _hook?.Dispose();
            base.Dispose(disposing);
        }
    }
}
