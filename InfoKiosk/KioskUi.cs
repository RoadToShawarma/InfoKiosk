using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace InfoKiosk;

internal static class KioskUi
{
    public static readonly Brush VisitorInk = BrushFrom("#0F0F0F");
    public static readonly Brush VisitorBlue = BrushFrom("#387EE8");
    public static readonly Brush BrowserGray = BrushFrom("#4D4D4D");
    public static readonly Brush BrowserSurface = BrushFrom("#E4E4E4");

    public static Button VisitorButton(object content, Action click, string? label = null, string style = "VisitorButton")
    {
        var button = Button(content, click, label);
        button.SetResourceReference(FrameworkElement.StyleProperty, style);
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

    public static void MenuShadow(UIElement element) =>
        element.Effect = new System.Windows.Media.Effects.DropShadowEffect
        {
            Color = Colors.Black, BlurRadius = 8, ShadowDepth = 5, Opacity = 0.15
        };

    public static Button Button(object content, Action click, string? label = null, bool round = false)
    {
        var button = new Button { Content = content };
        button.SetResourceReference(FrameworkElement.StyleProperty, round ? "RoundButton" : "KioskButton");
        button.Click += (_, _) => click();
        if (label != null)
        {
            AutomationProperties.SetName(button, label);
            button.ToolTip = label;
        }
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

    public static ImageSource? DecodeImage(string? data)
    {
        if (string.IsNullOrEmpty(data))
            return null;
        try
        {
            using var stream = new MemoryStream(Convert.FromBase64String(data));
            var image = new BitmapImage();
            image.BeginInit();
            image.StreamSource = stream;
            image.DecodePixelWidth = 1920;
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception error) when (error is FormatException || error is IOException ||
                                     error is ArgumentException || error is InvalidOperationException ||
                                     error is NotSupportedException)
        {
            return null;
        }
    }

    public static void ApplyTheme(string theme)
    {
        var colors = theme switch
        {
            "Светлая" => new[] { "#E7ECE6", "#FAFCF7", "#8DACA1", "#193832", "#425C52", "#285A48", "#FFFFFF" },
            "Ночная" => new[] { "#131828", "#222B41", "#53627F", "#F2F4FD", "#BFCBE3", "#C7D8FF", "#182548" },
            _ => new[] { "#102C32", "#193D44", "#407076", "#F6F7EC", "#BCDBD6", "#D4F28C", "#172913" }
        };
        var keys = new[] { "Canvas", "Panel", "Border", "Ink", "Muted", "Accent", "AccentInk" };
        for (int i = 0; i < keys.Length; i++)
        {
            Application.Current.Resources[keys[i]] = BrushFrom(colors[i]);
        }
    }

    private static Brush BrushFrom(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }
}
