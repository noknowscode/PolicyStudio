using System;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;
using PolicyStudio.Rendering;

namespace PolicyStudio.Presentation;

public sealed partial class AuditKindToGlyphConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language) => value switch
    {
        AuditKind.Pass => "✓",     // ✓
        AuditKind.Fail => "✕",     // ✕
        AuditKind.Decision => "◆", // ◆
        AuditKind.Error => "!",
        _ => string.Empty,
    };

    public object ConvertBack(object value, Type targetType, object parameter, string language)
        => throw new NotSupportedException();
}

public sealed partial class AuditKindToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        var palette = Application.Current?.RequestedTheme == ApplicationTheme.Light
            ? CanvasPalette.Light
            : CanvasPalette.Dark;

        var color = value switch
        {
            AuditKind.Pass => palette.Pass,
            AuditKind.Fail => palette.Fail,
            AuditKind.Decision => palette.Accent,
            AuditKind.Error => palette.Review,
            _ => palette.Muted,
        };

        return new SolidColorBrush(Windows.UI.Color.FromArgb(color.Alpha, color.Red, color.Green, color.Blue));
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
        => throw new NotSupportedException();
}
