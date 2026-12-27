using DevExpress.Utils;
using DevExpress.XtraBars.Docking;
using DevExpress.XtraBars.Docking.Controller;
using ExecutionPlan.Core;
using ExecutionPlan.Render;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Xml.Linq;

namespace ExecutionPlan.Viewer
{
    // Panels of a dock manager in the window's look (caption font, menu icons, DockPanelFrame, a gap before the manager's
    // own buttons) and as the user leaves them (settings, under a key), with the designer's for Reset window layout
    // A layout of another version (another set of panels) is not loaded at all: loaded and undone, it took the unknown panels
    // off. Captions stay the designer's, not a saved layout's; the options it brings are set again by the owner (loaded)
    // The same panels may have several layouts, each under its key (the main window's: plan, server plan, execution
    // stats tab): Use switches, the one left is kept, all are saved
    internal sealed class DockLayout
    {
        #region Setup

        private readonly DockManager _dock;
        private readonly UserSettings _settings;
        private readonly string _version;
        private readonly Action _loaded;
        // The layout on screen (its key), the designer's of each layout, the ones left meanwhile (Use)
        private string _key;
        private readonly Dictionary<string, byte[]> _defaults = new Dictionary<string, byte[]>();
        private readonly Dictionary<string, byte[]> _kept = new Dictionary<string, byte[]>();

        // Dock takes the window's look at once; settings: none (a designer's instance): nothing is restored or saved
        public DockLayout(DockManager dock, UserSettings settings, string key, string version, Action loaded = null)
        {
            _dock = dock;
            _settings = settings;
            _key = key;
            _version = version;
            _loaded = loaded;
            var docking = dock.Controller?.AppearancesDocking;
            if (docking != null)
                docking.FloatFormCaption.Font = docking.FloatFormCaptionActive.Font = docking.PanelCaption.Font = docking.PanelCaptionActive.Font =
                    Theme.UiFont.ToFont(Theme.UiSize);
            dock.PopupMenuShowing += PanelMenu;
            DockPanelFrame.Attach(dock);
            AddGaps();
            foreach (DockPanel panel in dock.Panels) panel.ParentChanged += TakeFloatingKeys;
            dock.RegisterDockPanel += (s, e) => e.Panel.ParentChanged += TakeFloatingKeys;
        }

        private bool _panelsStay;

        #endregion

        #region Panels

        // Panels of a compare or deadlock tab, which could not be opened again: none is closed, auto-hidden or maximized, whatever a layout brings
        public void KeepPanels()
        {
            _panelsStay = true;
            _dock.PopupMenuShowing += (s, e) =>
            {
                var autoHide = e.Menu.Find(DockControllerCommand.AutoHide);
                if (autoHide != null) e.Menu.Items.Remove(autoHide);
            };
        }

        // Gives each panel with buttons of its own the gap, once. Again once the panels are there and after a layout is
        // loaded: a compare tab's makes its panels anew, without it
        private void AddGaps()
        {
            foreach (DockPanel panel in _dock.Panels)
                if (panel.CustomHeaderButtons.Count > 0 && !panel.CustomHeaderButtons.OfType<CustomHeaderButton>().Any(b => b.Tag == GapTag))
                    panel.CustomHeaderButtons.Insert(0, NewGap());
        }

        // The gap: a disabled button with a picture a pixel wide, ~9 px with padding (buttons are laid out from the
        // right, the manager's first, 2 px apart). Its Tag is unlike the designer's (string, int, null)
        private static readonly object GapTag = new object();

        private static CustomHeaderButton NewGap() =>
            new CustomHeaderButton { Caption = "", UseCaption = false, Enabled = false, UseImage = true, Tag = GapTag, ImageOptions = { Image = new Bitmap(1, 1) } };

        // Panel's caption menu (Float, Dock, Auto Hide, Close) wears the window's icons, as the grids' column menus do
        private static readonly Dictionary<DockControllerCommand, string> PanelMenuIcons = new Dictionary<DockControllerCommand, string>
        {
            [DockControllerCommand.Float] = Icons.Float,
            [DockControllerCommand.Dock] = Icons.Dock,
            [DockControllerCommand.AutoHide] = Icons.AutoHide,
            [DockControllerCommand.Close] = Icons.Close,
        };

        // A floating panel is a window of its own, which the main window's shortcuts do not reach: its keys are handed over
        private static void TakeFloatingKeys(object sender, EventArgs e)
        {
            if (!(((DockPanel)sender).Parent is FloatForm form)) return;
            form.KeyPreview = true;
            form.KeyDown -= OnFloatingKeyDown;
            form.KeyDown += OnFloatingKeyDown;
        }

        private static void OnFloatingKeyDown(object sender, KeyEventArgs e)
        {
            if (((Form)sender).Owner is MainForm window && window.RunShortcut(e.KeyData)) e.Handled = e.SuppressKeyPress = true;
        }

        // Close closes the panel the menu is for, never the group: that took panels that are never closed with it, and
        // only Reset window layout brought them back. For a group it is the active panel, as the group's close button
        // does; a panel without a close button has no Close
        private static void PanelMenu(object sender, PopupMenuShowingEventArgs e)
        {
            var dock = (DockManager)sender;
            var owner = dock.Panels.Cast<DockPanel>().FirstOrDefault(p => e.Menu.Find(DockControllerCommand.Close, p) != null);
            if (owner != null)
            {
                var target = owner.Count == 0 ? owner : owner.Tabbed ? owner.ActiveChild : null;
                if (target != owner) e.Menu.Remove(DockControllerCommand.Close, owner);
                if (target != null && !target.Options.ShowCloseButton) e.Menu.Remove(DockControllerCommand.Close, target);
                else if (target != null && target != owner) e.Menu.Add(DockControllerCommand.Close, target);
            }
            foreach (var icon in PanelMenuIcons)
            {
                var item = e.Menu.Find(icon.Key);
                if (item != null) item.ImageOptions.SvgImage = Icons.Get(icon.Value);
            }
        }

        #endregion

        #region Saved layouts

        // Keeps the panels as they are now as the designer's layout of key (before Restore, while they are the designer's)
        public void KeepDefault(string key)
        {
            _dock.LayoutVersion = _version;
            AddGaps();
            _defaults[key] = Bytes();
        }

        // The designer's layout kept, then the saved one, when there is one of this version
        public void Restore()
        {
            KeepDefault(_key);
            LoadSaved(_key, designerShown: true);
        }

        // The key of the layout on screen
        public string Key => _key;
        // The one on screen is the designer's (none saved, or reset), not the user's
        public bool IsDefault { get; private set; }

        // Switches to the layout of key: the one on screen is kept, the other comes as it was left, saved, or as the designer's
        public void Use(string key)
        {
            if (key == _key) return;
            _kept[_key] = Bytes();
            _key = key;
            if (_kept.TryGetValue(key, out var kept)) Load(kept);
            else LoadSaved(key, designerShown: false);
        }

        // Saved layout of key when there is one of this version, else the designer's (unless the panels are still as it left them)
        private void LoadSaved(string key, bool designerShown)
        {
            var saved = _settings?.Get(key) ?? "";
            if (saved.Length == 0)
            {
                if (!designerShown) Load(_defaults[key]);
                IsDefault = true;
                return;
            }
            var compatible = true;
            LayoutAllowEventHandler check = (s, e) => { if (e.PreviousVersion != _version) e.Allow = compatible = false; };
            _dock.BeforeLoadLayout += check;
            try { Load(Convert.FromBase64String(saved)); }
            catch (Exception) { compatible = false; }
            finally { _dock.BeforeLoadLayout -= check; }
            if (!compatible) Load(_defaults[key]);
        }

        // Designer's layout of the one on screen again (the owner saves it once it has set its own things)
        public void Reset()
        {
            if (_defaults.TryGetValue(_key, out var layout)) Load(layout);
        }

        // Every layout: the one on screen, the ones left meanwhile. A convenience: never in the way of closing
        public void Save()
        {
            if (_settings == null) return;
            try
            {
                foreach (var kept in _kept) if (kept.Key != _key) _settings.Set(kept.Key, Convert.ToBase64String(kept.Value));
                _settings.Set(_key, Convert.ToBase64String(Bytes()));
                _settings.Save();
            }
            catch (Exception) { }
        }

        private byte[] Bytes()
        {
            using (var ms = new MemoryStream())
            {
                _dock.SaveLayoutToStream(ms);
                return ms.ToArray();
            }
        }

        // Brings a group's saved tab to the front. DevExpress puts a closed panel of a restored group back in and out
        // again, and the tab beside it came to the front (a server tab's Statements came back behind its Query)
        // In the layout's XML: each panel's XtraID, its ID, its group's XtraActiveChildID
        private void ActivateSavedTabs(byte[] layout)
        {
            List<XElement> items;
            using (var ms = new MemoryStream(layout))
                items = XDocument.Load(ms).Descendants("property").Where(p => p.Elements("property").Any(e => (string)e.Attribute("name") == "XtraID")).ToList();
            string Value(XElement item, string name) => item.Elements("property").FirstOrDefault(e => (string)e.Attribute("name") == name)?.Value;
            var panels = _dock.Panels.Cast<DockPanel>().ToDictionary(p => p.ID.ToString());
            var byXtraId = items.ToDictionary(i => Value(i, "XtraID"), i => panels.TryGetValue(Value(i, "ID") ?? "", out var p) ? p : null);
            foreach (var item in items)
                if (byXtraId[Value(item, "XtraID")] is DockPanel group && group.Tabbed
                    && byXtraId.TryGetValue(Value(item, "XtraActiveChildID") ?? "", out var child) && child?.ParentPanel == group && group.ActiveChild != child)
                    group.ActiveChild = child;
        }

        private void Load(byte[] layout)
        {
            var captions = _dock.Panels.Cast<DockPanel>().Where(p => p.Count == 0).ToDictionary(p => p, p => p.Text);
            using (var ms = new MemoryStream(layout)) _dock.RestoreLayoutFromStream(ms);
            ActivateSavedTabs(layout);
            IsDefault = _defaults.TryGetValue(_key, out var designer) && layout == designer;
            foreach (var caption in captions) caption.Key.Text = caption.Value;
            _dock.LayoutVersion = _version;
            AddGaps();
            if (_panelsStay)
            {
                _dock.DockingOptions.ShowCaptionImage = true;
                _dock.DockingOptions.ShowAutoHideButton = false;
                _dock.DockingOptions.ShowMaximizeButton = false;
                foreach (DockPanel panel in _dock.Panels) panel.Options.ShowCloseButton = false;
            }
            _loaded?.Invoke();
        }

        #endregion
    }
}
