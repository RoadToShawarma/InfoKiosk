using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Path = System.Windows.Shapes.Path;

namespace InfoKiosk;

internal static class KioskUi
{
    public static readonly Brush VisitorInk = BrushFrom("#0F0F0F");
    private const string VisitorBlueColor = "#387EE8";
    public static readonly Brush VisitorBlue = BrushFrom(VisitorBlueColor);
    public static readonly Brush BrowserGray = BrushFrom("#4D4D4D");
    public static readonly Brush BrowserSurface = BrushFrom("#E4E4E4");

    public static VisitorButton VisitorButton(object content, Action click, string? label = null)
    {
        var button = new VisitorButton { Content = content };
        button.SetResourceReference(FrameworkElement.StyleProperty, "VisitorButton");
        Connect(button, click, label);
        return button;
    }

    public static Image VisitorIcon(string resource, double width, double height) => new()
    {
        Source = (ImageSource)Application.Current.FindResource(resource),
        Width = width,
        Height = height
    };

    public static BitmapImage VisitorImage(string path) =>
        new(new Uri("pack://application:,,,/InfoKiosk;component/" + path, UriKind.Absolute));

    private static readonly Lazy<ImageSource>[] builtInBackgrounds = Enumerable.Range(1, KioskSettings.BuiltInBackgroundCount)
        .Select(number => new Lazy<ImageSource>(() => VisitorImage($"Assets/Backgrounds/Background_{number:00}.jpg"))).ToArray();

    public static ImageSource BackgroundImage(KioskSettings settings, int index) =>
        index <= 0 ? builtInBackgrounds[-index].Value :
        DecodeImage(settings.Backgrounds[index - 1]) ?? builtInBackgrounds[0].Value;

    public static Path NavigationArrow(bool back, bool useAccent)
    {
        var arrow = new Path
        {
            Data = Geometry.Parse(back ? "M 12,0 L 0,12 L 12,24" : "M 0,0 L 12,12 L 0,24"),
            Width = 17,
            Height = 29,
            Stretch = Stretch.Uniform,
            Stroke = VisitorBlue,
            StrokeThickness = 5,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (useAccent)
            arrow.SetResourceReference(Path.StrokeProperty, "Accent");
        return arrow;
    }

    public static void MenuShadow(UIElement element) =>
        element.Effect = new System.Windows.Media.Effects.DropShadowEffect
        {
            Color = Colors.Black, BlurRadius = 8, ShadowDepth = 5, Opacity = 0.15
        };

    public static Button Button(object content, Action? click = null, string? label = null, bool round = false)
    {
        var button = new Button { Content = content };
        button.SetResourceReference(FrameworkElement.StyleProperty, round ? "RoundButton" : "KioskButton");
        Connect(button, click, label);
        return button;
    }

    private static void Connect(Button button, Action? click, string? label)
    {
        if (click != null)
            button.Click += (_, _) => click();
        if (label != null)
        {
            AutomationProperties.SetName(button, label);
            button.ToolTip = label;
        }
    }

    public static Button CancelButton(Action cancel)
    {
        var button = Button(KioskIcons.CommandGlyph("BrowserClose", 22), cancel, "Отмена", round: true);
        button.SetResourceReference(Control.ForegroundProperty, "CancelInk");
        return button;
    }

    public static void Accent(Button button)
    {
        button.SetResourceReference(Control.BackgroundProperty, "Accent");
        button.SetResourceReference(Control.ForegroundProperty, "AccentInk");
    }

    public static TextBlock Text(string text, double size = 16, string brush = "Ink")
    {
        var block = new TextBlock { Text = text, FontSize = size, VerticalAlignment = VerticalAlignment.Center };
        block.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return block;
    }

    public static Border Panel(UIElement child, Thickness padding)
    {
        var border = new Border { Child = child, Padding = padding };
        border.SetResourceReference(Border.BackgroundProperty, "Panel");
        return border;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<string, BitmapImage> decodedImages = new();

    public static ImageSource? DecodeImage(string? data)
    {
        if (string.IsNullOrEmpty(data))
            return null;
        try
        {
            return decodedImages.GetValue(data!, encoded =>
            {
                using var stream = new MemoryStream(Convert.FromBase64String(encoded));
                var frame = BitmapFrame.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                int width = Math.Min(1920, frame.PixelWidth);
                stream.Position = 0;
                var image = new BitmapImage();
                image.BeginInit();
                image.StreamSource = stream;
                image.DecodePixelWidth = width;
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.EndInit();
                image.Freeze();
                return image;
            });
        }
        catch (Exception error) when (error is FormatException || error is IOException ||
                                     error is ArgumentException || error is InvalidOperationException ||
                                     error is NotSupportedException)
        {
            return null;
        }
    }

    internal static string[] ThemeColors(string theme) =>
        theme switch
        {
            KioskSettings.BlueTheme => new[] { "#EAF2FF", "#FFFFFF", "#8EAEDB", "#13294A", "#435D80", VisitorBlueColor, "#FFFFFF" },
            "Светлая" => new[] { "#E7ECE6", "#FAFCF7", "#8DACA1", "#193832", "#425C52", "#285A48", "#FFFFFF" },
            "Ночная" => new[] { "#131828", "#222B41", "#53627F", "#F2F4FD", "#BFCBE3", "#C7D8FF", "#182548" },
            _ => new[] { "#102C32", "#193D44", "#407076", "#F6F7EC", "#BCDBD6", "#226634", "#FFFFFF" }
        };

    internal static Brush ApplyInk(string theme) =>
        theme == "Ночная" ? BrushFrom(ThemeColors(theme)[6]) : Brushes.White;

    internal static void UseSettingsControls(Window window) =>
        window.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("/InfoKiosk;component/SettingsControls.xaml", UriKind.Relative)
        });

    internal static Brush MenuTextBrush(string theme) =>
        theme == "Ночная" ? Brushes.White : BrushFrom(ThemeColors(theme)[5]);

    public static void ApplyTheme(string theme)
    {
        var colors = ThemeColors(theme);
        Application.Current.Resources["ApplyInk"] = ApplyInk(theme);
        Application.Current.Resources["CancelInk"] = BrushFrom(colors[theme == KioskSettings.BlueTheme ? 5 : 3]);
        var keys = new[] { "Canvas", "Panel", "Border", "Ink", "Muted", "Accent", "AccentInk" };
        for (int i = 0; i < keys.Length; i++)
        {
            Application.Current.Resources[keys[i]] = BrushFrom(colors[i]);
        }
    }

    internal static Brush BrushFrom(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }
}

public sealed class VisitorButton : Button
{
    public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.Register(
        nameof(CornerRadius), typeof(CornerRadius), typeof(VisitorButton), new PropertyMetadata(new CornerRadius(40)));

    public CornerRadius CornerRadius
    {
        get => (CornerRadius)GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }
}
