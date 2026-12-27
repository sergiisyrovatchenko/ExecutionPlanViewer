using ExecutionPlan.Core;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Xml;
using OleServiceProvider = Microsoft.VisualStudio.OLE.Interop.IServiceProvider;

namespace ExecutionPlan.SSMS
{
    // Opens .sqlplan files instead of SSMS's editor (a higher priority in ExecutionPlan.SSMS.pkgdef), which builds its
    // diagrams first; that one stays in "Open With"
    [Guid(Id)]
    internal sealed class PlanEditorFactory : IVsEditorFactory
    {
        public const string Id = "8b1f6d0e-2c47-4a95-b3d8-5e90c7a1f264";

        private const int UnsupportedFormat = unchecked((int)0x80041FEB); // VS_E_UNSUPPORTEDFORMAT: the shell asks the next editor

        public int SetSite(OleServiceProvider site) => VSConstants.S_OK;
        public int Close() => VSConstants.S_OK;

        // One view for whatever is asked for
        public int MapLogicalView(ref Guid logicalView, out string physicalView)
        {
            physicalView = null;
            return VSConstants.S_OK;
        }

        public int CreateEditorInstance(uint flags, string path, string physicalView, IVsHierarchy hierarchy, uint item, IntPtr existingData,
            out IntPtr view, out IntPtr data, out string caption, out Guid commands, out int cancelled)
        {
            view = data = IntPtr.Zero;
            caption = "";
            commands = new Guid(Id);
            cancelled = 0;
            if (existingData != IntPtr.Zero) return VSConstants.VS_E_INCOMPATIBLEDOCDATA; // Open in another editor
            if (!IsPlan(path)) return UnsupportedFormat;
            var editor = new PlanEditor();
            view = Marshal.GetIUnknownForObject(editor);
            data = Marshal.GetIUnknownForObject(editor);
            return VSConstants.S_OK;
        }

        // The root element alone is read; a JSON plan of Fabric or a broken file is left to SSMS
        private static bool IsPlan(string path)
        {
            try
            {
                using (var file = new StreamReader(path, true))
                using (var reader = ShowplanXml.CreateReader(file))
                    return reader.MoveToContent() == XmlNodeType.Element && reader.LocalName == "ShowPlanXML";
            }
            catch (Exception ex) when (ex is XmlException || ex is FormatException || ex is IOException || ex is UnauthorizedAccessException) { return false; }
        }
    }

    // The window of a plan file: PlanPane, and SSMS's control under it once that is asked for
    // Its document too, kept in memory: a plan clicked in the results comes in a file SSMS deletes once it is open, as
    // one not saved yet (SetDocDataDirty)
    internal sealed class PlanEditor : WindowPane, IVsPersistDocData2, IPersistFileFormat
    {
        private const string SsmsPackageId = "4058755a-8fbe-41c7-bc99-3dbf5c74ba62"; // Of SqlEditors.dll

        private readonly Panel _window = new Panel();
        private readonly PlanPane _pane = new PlanPane();
        private string _path;
        private byte[] _content;
        private int _dirty, _readOnly;

        public PlanEditor() : base(null) => _window.Controls.Add(_pane);

        public override IWin32Window Window => _window;

        protected override void Dispose(bool disposing)
        {
            if (disposing) _window.Dispose();
            base.Dispose(disposing);
        }

        private void DrawSsms()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var package = new Guid(SsmsPackageId);
            ErrorHandler.ThrowOnFailure(((IVsShell)GetService(typeof(SVsShell))).LoadPackage(ref package, out _));
            var type = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "SqlEditors").GetType(PlanHook.PlanControlType, true);
            var control = (Control)Activator.CreateInstance(type);
            control.Dock = DockStyle.Fill;
            _window.Controls.Add(control);
            control.BringToFront();
            type.GetInterface("Microsoft.SqlServer.Management.SqlMgmt.IObjectWithSite").GetMethod("SetSite").Invoke(control, new object[] { this });

            // It reads a file: a copy when the plan's own is gone
            var file = File.Exists(_path) ? _path : Path.GetTempFileName();
            try
            {
                if (file != _path) File.WriteAllBytes(file, _content);
                type.GetMethod("LoadFile", new[] { typeof(string) }).Invoke(control, new object[] { file });
            }
            finally { if (file != _path) File.Delete(file); }
        }

        #region The document

        public int LoadDocData(string path)
        {
            _path = path;
            _content = File.ReadAllBytes(path);
            _pane.ShowFile(_content, path, DrawSsms);
            return VSConstants.S_OK;
        }

        public int SaveDocData(VSSAVEFLAGS flags, out string newPath, out int cancelled)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return ((IVsUIShell)GetService(typeof(SVsUIShell))).SaveDocDataToFile(flags, this, _path, out newPath, out cancelled);
        }

        public int Save(string path, int remember, uint format)
        {
            if (string.IsNullOrEmpty(path)) path = _path;
            var own = string.Equals(path, _path, StringComparison.OrdinalIgnoreCase);
            if (own && _dirty == 0) return VSConstants.S_OK;
            File.WriteAllBytes(path, _content);
            if (own || remember != 0)
            {
                _path = path;
                _dirty = 0;
            }
            return VSConstants.S_OK;
        }

        public int RenameDocData(uint attributes, IVsHierarchy hierarchy, uint item, string path)
        {
            _path = path;
            return VSConstants.S_OK;
        }

        public int GetCurFile(out string path, out uint format)
        {
            path = _path;
            format = 0;
            return VSConstants.S_OK;
        }

        public int GetFormatList(out string formats)
        {
            formats = "Execution Plan Files (*.sqlplan)\n*.sqlplan\n";
            return VSConstants.S_OK;
        }

        public int GetGuidEditorType(out Guid id)
        {
            id = new Guid(PlanEditorFactory.Id);
            return VSConstants.S_OK;
        }

        public int GetClassID(out Guid id) => GetGuidEditorType(out id);
        int Microsoft.VisualStudio.OLE.Interop.IPersist.GetClassID(out Guid id) => GetGuidEditorType(out id);

        public int IsDocDataDirty(out int dirty)
        {
            dirty = _dirty;
            return VSConstants.S_OK;
        }

        public int IsDirty(out int dirty) => IsDocDataDirty(out dirty);

        public int SetDocDataDirty(int dirty)
        {
            _dirty = dirty;
            return VSConstants.S_OK;
        }

        public int IsDocDataReadOnly(out int readOnly)
        {
            readOnly = _readOnly;
            return VSConstants.S_OK;
        }

        public int SetDocDataReadOnly(int readOnly)
        {
            _readOnly = readOnly;
            return VSConstants.S_OK;
        }

        public int IsDocDataReloadable(out int reloadable)
        {
            reloadable = 0;
            return VSConstants.S_OK;
        }

        public int Close() => VSConstants.S_OK;
        public int OnRegisterDocData(uint cookie, IVsHierarchy hierarchy, uint item) => VSConstants.S_OK;
        public int SetUntitledDocPath(string path) => VSConstants.S_OK;
        public int SaveCompleted(string path) => VSConstants.S_OK;
        public int ReloadDocData(uint flags) => VSConstants.E_NOTIMPL;
        public int InitNew(uint format) => VSConstants.E_NOTIMPL;
        public int Load(string path, uint mode, int readOnly) => VSConstants.E_NOTIMPL;

        #endregion
    }
}
