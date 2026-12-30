using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Sheepshead.App;

public partial class App : Application
{
    // The graphics driver can be reset while the computer sleeps, which may leave a window that never draws again.
    // Cards and text are light work, so the processor draws them instead.
    public App() => RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
}
