using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace InfoKiosk;

internal static class KioskIcons
{
    public const string Default = "site";
    private const string Globe = "globe";

    public static readonly (string Id, string Name)[] Presets =
    {
        (Default, "Стандартный"), ("vk", "ВКонтакте"), ("tg", "Telegram"), ("max", "MAX"),
        ("odnoklassniki", "Одноклассники"), ("rutube", "Rutube"), ("youtube", "YouTube"),
        ("instagram", "Instagram"), ("twitter", "Twitter"), (Globe, "Глобус")
    };

    public static FrameworkElement LinkGlyph(KioskLink link, double size, bool useAccent)
    {
        var custom = KioskUi.DecodeImage(link.Icon);
        if (custom != null)
            return new Image { Source = custom, Width = size, Height = size };

        return PresetGlyph(link.BuiltInIcon ?? Default, size, useAccent);
    }

    public static FrameworkElement VisitorGlyph(string path, double width, double height, bool useAccent)
    {
        var source = KioskUi.VisitorImage(path);
        return useAccent
            ? MaskedGlyph(source, width, height, "Accent")
            : new Image { Source = source, Width = width, Height = height };
    }

    public static FrameworkElement Cross(double size, bool plus = false, Brush? fill = null)
    {
        var source = (ImageSource)Application.Current.FindResource("BrowserClose");
        var glyph = fill == null
            ? MaskedGlyph(source, size, size, "Accent")
            : MaskedGlyph(source, size, size, fill);
        if (plus)
        {
            glyph.RenderTransformOrigin = new Point(0.5, 0.5);
            glyph.RenderTransform = new RotateTransform(45);
        }
        return glyph;
    }

    public static FrameworkElement PresetGlyph(string id, double size, bool useAccent = false)
    {
        var source = KioskUi.VisitorImage($"Assets/{id}.png");
        if (useAccent)
            return MaskedGlyph(source, size, size, "Accent");
        if (id == Default)
            return MaskedGlyph(source, size, size, "AccentInk");
        return new Image { Source = source, Width = size, Height = size };
    }

    public static FrameworkElement PageLinkGlyph(string id, double size, bool useAccent)
    {
        if (useAccent && id is Default or Globe)
            return MaskedGlyph(KioskUi.VisitorImage($"Assets/{id}.png"), size, size, Brushes.White);
        return PresetGlyph(id, size);
    }

    private static Rectangle MaskedGlyph(ImageSource source, double width, double height, string brush)
    {
        var glyph = MaskedGlyph(source, width, height, Brushes.Transparent);
        glyph.SetResourceReference(Shape.FillProperty, brush);
        return glyph;
    }

    private static Rectangle MaskedGlyph(ImageSource source, double width, double height, Brush fill) => new()
    {
        Width = width, Height = height, Fill = fill,
        OpacityMask = new ImageBrush(source) { Stretch = Stretch.Uniform }
    };
}
