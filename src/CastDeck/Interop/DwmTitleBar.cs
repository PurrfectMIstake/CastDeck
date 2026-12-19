using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace CastDeck.Interop;

/// <summary>Applies a dark Windows title bar to a WPF window (Windows 10 1809+ and Windows 11).</summary>
public static class DwmTitleBar
{
    private const int DwmwaUseImmersiveDarkModeBefore20H1 = 19;
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;
    private const int DwmwaBorderColor = 34;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public static void Apply(Window window, string captionHex = "#090C12")
    {
        try
        {
            var handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero)
            {
                return;
            }

            var enabled = 1;
            if (DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref enabled, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkModeBefore20H1, ref enabled, sizeof(int));
            }

            if (TryToColorRef(captionHex, out var caption))
            {
                DwmSetWindowAttribute(handle, DwmwaCaptionColor, ref caption, sizeof(int));
                DwmSetWindowAttribute(handle, DwmwaBorderColor, ref caption, sizeof(int));
            }

            if (TryToColorRef("#F2F6FC", out var text))
            {
                DwmSetWindowAttribute(handle, DwmwaTextColor, ref text, sizeof(int));
            }
        }
        catch
        {
            // Older Windows builds don't support every attribute; the app still works with the default title bar.
        }
    }

    private static bool TryToColorRef(string hex, out int colorRef)
    {
        colorRef = 0;
        try
        {
            var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex)!;
            colorRef = color.R | (color.G << 8) | (color.B << 16);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
