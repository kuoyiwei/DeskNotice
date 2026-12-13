using System;
using System.Collections.Generic;
using System.Linq;
using Forms = System.Windows.Forms;

namespace DeskNotice.Services;

public sealed record ScreenOption(string DeviceName, string DisplayName);

internal static class ScreenHelper
{
    public static IReadOnlyList<ScreenOption> GetAvailableScreens()
    {
        var screens = Forms.Screen.AllScreens;
        if (screens.Length == 0)
        {
            return new[] { new ScreenOption(string.Empty, LocalizationManager.Instance.GetString("ScreenPrimaryDefault")) };
        }

        // Order primary screen first, then others by X/Y coordinates so display numbering matches physical layout naturally.
        var ordered = screens
            .OrderByDescending(s => s.Primary)
            .ThenBy(s => s.Bounds.X)
            .ThenBy(s => s.Bounds.Y)
            .ToList();

        var result = new List<ScreenOption>(ordered.Count);
        for (int i = 0; i < ordered.Count; i++)
        {
            var s = ordered[i];
            string label = s.Primary
                ? LocalizationManager.Instance.Format("ScreenPrimaryFormat", i + 1)
                : LocalizationManager.Instance.Format("ScreenIndexedFormat", i + 1);
            result.Add(new ScreenOption(s.DeviceName, label));
        }

        return result;
    }

    public static Forms.Screen? ResolveScreen(string? deviceName)
    {
        var screens = Forms.Screen.AllScreens;
        if (screens.Length == 0)
        {
            return Forms.Screen.PrimaryScreen;
        }

        if (!string.IsNullOrWhiteSpace(deviceName))
        {
            var matched = screens.FirstOrDefault(s =>
                string.Equals(s.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase));
            if (matched != null)
            {
                return matched;
            }
        }

        return Forms.Screen.PrimaryScreen ?? screens[0];
    }

    public static string GetPrimaryDeviceName()
    {
        return Forms.Screen.PrimaryScreen?.DeviceName
            ?? Forms.Screen.AllScreens.FirstOrDefault()?.DeviceName
            ?? string.Empty;
    }

    public static string GetFriendlyScreenName(string? deviceName)
    {
        var options = GetAvailableScreens();
        if (!string.IsNullOrWhiteSpace(deviceName))
        {
            var matched = options.FirstOrDefault(o =>
                string.Equals(o.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase));
            if (matched != null)
            {
                return matched.DisplayName;
            }
        }

        return options.FirstOrDefault()?.DisplayName
            ?? LocalizationManager.Instance.GetString("ScreenPrimaryDefault");
    }

    public static double GetScreenDpiScale(Forms.Screen screen)
    {
        int cx = screen.Bounds.Left + screen.Bounds.Width / 2;
        int cy = screen.Bounds.Top + screen.Bounds.Height / 2;
        return NativeMethods.GetMonitorDpiScale(cx, cy);
    }
}
