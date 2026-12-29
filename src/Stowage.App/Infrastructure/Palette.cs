using System.Windows;
using Microsoft.Win32;

namespace Stowage.App.Infrastructure;

/// <summary>Keeps the colors of the application in step with Windows: light, dark or high contrast.</summary>
internal static class Palette
{
    private static ResourceDictionary? _current;

    /// <summary>Call before the first window is created.</summary>
    public static void Follow(Application application)
    {
        // Menus, tooltips and scroll bars come from the theme of WPF.
        application.ThemeMode = ThemeMode.System;
        Apply(application);
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.Accessibility or UserPreferenceCategory.VisualStyle)
            {
                application.Dispatcher.BeginInvoke(() => Apply(application));
            }
        };
    }

    internal static void Apply(Application application)
    {
        string name = SystemParameters.HighContrast ? "HighContrast" : IsDark(application.ThemeMode) ? "Dark" : "Light";
        var source = new Uri($"/Stowage;component/Themes/{name}.xaml", UriKind.Relative);

        // High contrast has more variants, so load it again even if it is already in use.
        if (_current?.Source != source || SystemParameters.HighContrast)
        {
            var palette = new ResourceDictionary { Source = source };
            application.Resources.MergedDictionaries.Add(palette);
            if (_current is not null)
            {
                application.Resources.MergedDictionaries.Remove(_current);
            }

            _current = palette;
        }
    }

    private static bool IsDark(ThemeMode mode) =>
        mode == ThemeMode.Dark
        || (mode == ThemeMode.System
            && Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0);
}
