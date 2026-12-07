using System.Windows;
using Microsoft.Win32;
using FlowClone.Settings;
using Application = System.Windows.Application;

namespace FlowClone.UI;

public static class ThemeManager
{
    public static string Resolve(string mode)
    {
        if (mode == ThemeModes.Dark || mode == ThemeModes.Light)
        {
            return mode;
        }

        return IsSystemDark() ? ThemeModes.Dark : ThemeModes.Light;
    }

    public static void Apply(string mode)
    {
        var application = Application.Current;
        if (application is null)
        {
            return;
        }

        var effective = Resolve(mode);
        var uri = new Uri($"Themes/{effective}.xaml", UriKind.Relative);
        var dictionary = new ResourceDictionary { Source = uri };
        var merged = application.Resources.MergedDictionaries;

        for (var index = 0; index < merged.Count; index++)
        {
            var source = merged[index].Source?.OriginalString ?? string.Empty;
            if (source.Contains("Themes/", StringComparison.OrdinalIgnoreCase))
            {
                merged[index] = dictionary;
                return;
            }
        }

        merged.Insert(0, dictionary);
    }

    private static bool IsSystemDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var value = key?.GetValue("AppsUseLightTheme");
            return value is int light && light == 0;
        }
        catch
        {
            return true;
        }
    }
}
