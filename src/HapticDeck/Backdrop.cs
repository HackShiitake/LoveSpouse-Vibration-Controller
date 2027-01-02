using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace HapticDeck
{
    /// <summary>Lets the blurred desktop show through the window.</summary>
    static class Backdrop
    {
        const string Personalize = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

        public static bool DarkMode => Registry.GetValue(Personalize, "AppsUseLightTheme", 1) is int light && light == 0;

        /// <summary>Off when the user disabled transparency effects or is in high contrast.</summary>
        public static bool Wanted =>
            !SystemInformation.HighContrast && !(Registry.GetValue(Personalize, "EnableTransparency", 1) is int on && on == 0);

        /// <summary>Returns false on Windows versions without acrylic windows (before 11 22H2).</summary>
        public static bool Apply(IntPtr window)
        {
            const int SystemBackdropType = 38;
            int acrylic = 3;
            var all = new Margins { L = -1, R = -1, T = -1, B = -1 };
            return DwmSetWindowAttribute(window, SystemBackdropType, ref acrylic, 4) == 0
                && DwmExtendFrameIntoClientArea(window, ref all) == 0;
        }

        public static void SetDarkFrame(IntPtr window) { int dark = DarkMode ? 1 : 0; DwmSetWindowAttribute(window, 20, ref dark, 4); }

        struct Margins { public int L, R, T, B; }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attribute, ref int value, int size);
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref Margins m);
    }
}
