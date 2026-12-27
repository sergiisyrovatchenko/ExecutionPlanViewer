using System.Reflection;
using DevExpress.XtraSplashScreen;

namespace ExecutionPlan.Viewer
{
    // Shown while the application starts (Program.RunWindow), gone once the main window is on screen: icon, name, version and copyright, as AssemblyInfo gives them
    public partial class SplashScreenBox : SplashScreen
    {
        public SplashScreenBox()
        {
            InitializeComponent();
            var assembly = typeof(SplashScreenBox).Assembly;
            _name.Text = assembly.GetCustomAttribute<AssemblyTitleAttribute>()?.Title;
            _copyright.Text = "© " + assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright;
            _version.Text = assembly.GetName().Version.ToString(3);
        }

        // The version at the top right corner of the name, once the window is scaled to its screen
        protected override void OnLoad(System.EventArgs e)
        {
            base.OnLoad(e);
            var right = _name.Left + (_name.Width + _name.CalcBestSize().Width) / 2;
            _version.Location = new System.Drawing.Point(right, _name.Top - _version.Height / 2);
        }
    }
}
