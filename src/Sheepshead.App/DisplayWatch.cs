using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Sheepshead.App;

/// <summary>Tells a window when Windows switches the display off (as it does for sleep) and on again.</summary>
internal static class DisplayWatch
{
    private const int PowerBroadcast = 0x218, SettingChange = 0x8013;
    private static Guid displayState = new("6FE69556-704A-47A0-8F24-C28D936FDA47");

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr RegisterPowerSettingNotification(IntPtr window, ref Guid setting, int flags);

    [DllImport("user32.dll")]
    private static extern bool UnregisterPowerSettingNotification(IntPtr handle);

    /// <summary>Call once the window has a handle. The action gets false for off, and true for on or dimmed.</summary>
    public static void Start(Window window, Action<bool> changed)
    {
        var source = (HwndSource)PresentationSource.FromVisual(window);
        source.AddHook((IntPtr _, int message, IntPtr kind, IntPtr data, ref bool _) =>
        {
            // The data is the setting's id, the length of its value, and the value.
            if (message == PowerBroadcast && kind == SettingChange && data != IntPtr.Zero && Marshal.PtrToStructure<Guid>(data) == displayState)
                changed(Marshal.ReadInt32(data, 20) != 0);
            return IntPtr.Zero;
        });
        var registration = RegisterPowerSettingNotification(source.Handle, ref displayState, 0);
        if (registration != IntPtr.Zero) window.Closed += (_, _) => UnregisterPowerSettingNotification(registration);
    }
}
