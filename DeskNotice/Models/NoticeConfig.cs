using System;
using System.Windows;
using System.Windows.Media;

namespace DeskNotice.Models;

public class NoticeConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    // Main title
    public string Text { get; set; } = string.Empty;

    public string FontFamily { get; set; } = "Microsoft YaHei";

    public double FontSize { get; set; } = 64;

    public string ForegroundHex { get; set; } = "#E81123";

    public string FontWeightName { get; set; } = "Bold";

    public double OpacityPercent { get; set; } = 100;

    // Subtitle
    public string SubtitleText { get; set; } = string.Empty;

    public string SubtitleFontFamily { get; set; } = "SimHei";

    public double SubtitleFontSize { get; set; } = 40;

    public string SubtitleForegroundHex { get; set; } = "#E81123";

    public string SubtitleFontWeightName { get; set; } = "Normal";

    public double SubtitleOpacityPercent { get; set; } = 100;

    /// <summary>
    /// "Left", "Center", or "Right"
    /// </summary>
    public string SubtitleAlignment { get; set; } = "Right";

    // Window behavior & position
    public bool IsClickThrough { get; set; } = true;

    public bool IsTopmost { get; set; } = true;

    /// <summary>
    /// Target monitor device name (e.g. \\.\DISPLAY1). Empty means primary screen.
    /// </summary>
    public string TargetScreenDeviceName { get; set; } = string.Empty;

    /// <summary>
    /// "TopLeft", "TopCenter", "TopRight", "MiddleLeft", "Center", "MiddleRight", "BottomLeft", "BottomCenter", "BottomRight"
    /// </summary>
    public string PositionPreset { get; set; } = "TopRight";

    public bool UseCustomPosition { get; set; } = false;

    public double CustomLeft { get; set; } = 0;

    public double CustomTop { get; set; } = 0;

    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    public bool HasAnyText => !string.IsNullOrWhiteSpace(Text) || !string.IsNullOrWhiteSpace(SubtitleText);

    public NoticeConfig Clone()
    {
        return new NoticeConfig
        {
            Id = Id,
            Text = Text,
            FontFamily = FontFamily,
            FontSize = FontSize,
            ForegroundHex = ForegroundHex,
            FontWeightName = FontWeightName,
            OpacityPercent = OpacityPercent,
            SubtitleText = SubtitleText,
            SubtitleFontFamily = SubtitleFontFamily,
            SubtitleFontSize = SubtitleFontSize,
            SubtitleForegroundHex = SubtitleForegroundHex,
            SubtitleFontWeightName = SubtitleFontWeightName,
            SubtitleOpacityPercent = SubtitleOpacityPercent,
            SubtitleAlignment = SubtitleAlignment,
            IsClickThrough = IsClickThrough,
            IsTopmost = IsTopmost,
            TargetScreenDeviceName = TargetScreenDeviceName,
            PositionPreset = PositionPreset,
            UseCustomPosition = UseCustomPosition,
            CustomLeft = CustomLeft,
            CustomTop = CustomTop,
            UpdatedAt = UpdatedAt
        };
    }

    public static FontWeight ParseFontWeight(string? weightName, FontWeight fallback)
    {
        return weightName switch
        {
            "Normal" => FontWeights.Normal,
            "Medium" => FontWeights.Medium,
            "SemiBold" => FontWeights.SemiBold,
            "Bold" => FontWeights.Bold,
            "ExtraBold" => FontWeights.ExtraBold,
            _ => fallback
        };
    }

    public static SolidColorBrush ParseBrush(string? hex)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(hex))
            {
                var color = (Color)ColorConverter.ConvertFromString(hex);
                var brush = new SolidColorBrush(color);
                brush.Freeze();
                return brush;
            }
        }
        catch
        {
            // Fallback below.
        }

        return Brushes.Red;
    }

    public FontWeight GetFontWeight() => ParseFontWeight(FontWeightName, FontWeights.Bold);

    public SolidColorBrush GetForegroundBrush() => ParseBrush(ForegroundHex);

    public FontWeight GetSubtitleFontWeight() => ParseFontWeight(SubtitleFontWeightName, FontWeights.Normal);

    public SolidColorBrush GetSubtitleForegroundBrush() => ParseBrush(SubtitleForegroundHex);
}
