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
        (Default, "Стандартный"), (Globe, "Глобус"), ("vk", "ВКонтакте"),
        ("odnoklassniki", "Одноклассники"), ("max", "MAX"), ("tg", "Telegram"),
        ("instagram", "Instagram"), ("twitter", "X"), ("rutube", "Rutube"), ("youtube", "YouTube")
    };

    public const string Gear = "M10,1 L14,1 14.6,4 17,5 19.5,3.5 22,6 20.5,8.5 21.5,11 24,11.5 24,15 21,15.5 20,18 21.5,20.5 19,23 16.5,21.5 14,22.5 13.5,25 10,25 9.5,22 7,21 4.5,22.5 2,20 3.5,17.5 2.5,15 0,14.5 0,11 3,10.5 4,8 2.5,5.5 5,3 7.5,4.5 9.5,4 Z M16.5,13 A4.5,4.5 0 1 0 7.5,13 A4.5,4.5 0 1 0 16.5,13 Z";
    public const string Document = "M3,1 H15 L22,8 V25 H3 Z M5,3 V23 H20 V10 H13 V3 Z M15,4 V8 H19 Z M7,13 H18 V15 H7 Z M7,17 H16 V19 H7 Z";
    public const string Trash = "F0 M3,5 H8 V3 Q8,2 9,2 H15 Q16,2 16,3 V5 H21 V7 H3 Z M10,4 V5 H14 V4 Z M5,9 H19 L18,21 Q18,22 17,22 H7 Q6,22 6,21 Z M9,11 L9.5,19 H11 L10.5,11 Z M13.5,11 L13,19 H14.5 L15,11 Z";
    public const string Close = "M2,4 L4,2 12,10 20,2 22,4 14,12 22,20 20,22 12,14 4,22 2,20 10,12 Z";

    public static Path ActionIcon(string geometry, double size)
    {
        var path = new Path { Data = Geometry.Parse(geometry), Width = size, Height = size, Stretch = Stretch.Uniform };
        InheritForeground(path);
        return path;
    }

    public static Rectangle CommandGlyph(string resource, double size)
    {
        var glyph = MaskedGlyph((ImageSource)Application.Current.FindResource(resource), size, size, Brushes.Transparent);
        InheritForeground(glyph);
        return glyph;
    }

    private static void InheritForeground(Shape shape) =>
        shape.SetBinding(Shape.FillProperty, new System.Windows.Data.Binding
        {
            Path = new PropertyPath(System.Windows.Documents.TextElement.ForegroundProperty),
            RelativeSource = System.Windows.Data.RelativeSource.Self
        });

    public static FrameworkElement LinkGlyph(KioskLink link, double size, bool useAccent, bool night)
    {
        var custom = KioskUi.DecodeImage(link.Icon);
        if (custom != null)
            return new Image { Source = custom, Width = size, Height = size };
        var id = link.BuiltInIcon ?? Default;
        var source = KioskUi.VisitorImage($"Assets/{id}.png");
        if (night)
            return MaskedGlyph(source, size, size, Brushes.White);
        if (useAccent || id is Default or Globe)
            return MaskedGlyph(source, size, size, "Accent");
        return new Image { Source = source, Width = size, Height = size };
    }

    public static FrameworkElement VisitorGlyph(string path, double width, double height, bool useAccent, bool night)
    {
        var source = KioskUi.VisitorImage(path);
        if (night)
            return MaskedGlyph(source, width, height, Brushes.White);
        return useAccent
            ? MaskedGlyph(source, width, height, "Accent")
            : new Image { Source = source, Width = width, Height = height };
    }

    public static FrameworkElement AddGlyph(double size) =>
        MaskedGlyph(KioskUi.VisitorImage("Assets/add.png"), size, size, "Ink");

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

    public static FrameworkElement PageLinkGlyph(string id, double size, KioskSettings settings)
    {
        if (settings.Theme == "Ночная")
            return MaskedGlyph(KioskUi.VisitorImage($"Assets/{id}.png"), size, size, "Panel");
        if (settings.UsesVisitorAccent && id is Default or Globe)
            return MaskedGlyph(KioskUi.VisitorImage($"Assets/{id}.png"), size, size, Brushes.White);
        return PresetGlyph(id, size);
    }

    private static Rectangle MaskedGlyph(ImageSource source, double width, double height, string brush)
    {
        var glyph = MaskedGlyph(source, width, height, Brushes.Transparent);
        glyph.SetResourceReference(Shape.FillProperty, brush);
        return glyph;
    }

    public static Rectangle MaskedGlyph(ImageSource source, double width, double height, Brush fill) => new()
    {
        Width = width, Height = height, Fill = fill,
        OpacityMask = new ImageBrush(source) { Stretch = Stretch.Uniform }
    };
}
