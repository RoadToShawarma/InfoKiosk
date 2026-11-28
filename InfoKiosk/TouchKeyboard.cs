using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace InfoKiosk;

internal sealed class TouchKeyboard : Canvas
{
    public const double DesignWidth = 720;
    public const double DesignHeight = 314;

    private readonly Action<string, bool> send;
    private readonly Action close;
    private bool russian = true;
    private bool caps;
    private bool shift;

    public TouchKeyboard(Action<string, bool> send, Action close)
    {
        this.send = send;
        this.close = close;
        Width = DesignWidth;
        Height = DesignHeight;
        Focusable = false;
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.None);
        Fill();
    }

    private void Fill()
    {
        Children.Clear();
        var panel = new Border
        {
            Width = DesignWidth, Height = DesignHeight - 40, Background = KioskUi.BrowserSurface,
            CornerRadius = new CornerRadius(15, 0, 0, 0)
        };
        SetTop(panel, 40);
        Children.Add(panel);

        var hide = Key(KioskUi.VisitorIcon("BrowserClose", 26, 26), close, 660, 0, 60, 40, "Скрыть клавиатуру");
        hide.Background = KioskUi.BrowserSurface;
        hide.CornerRadius = new CornerRadius(10, 10, 0, 0);

        bool upper = caps ^ shift;
        AddCharacters(russian ? (upper ? "Ё!\"№;%:?*()_+" : "ё1234567890-=") :
            (upper ? "~!@#$%^&*()_+" : "`1234567890-="), 10, 50);
        Key("←", () => send("Backspace", false), 660, 50, label: "Удалить символ слева");

        AddCharacters(russian ? (upper ? "ЙЦУКЕНГШЩЗХЪ/" : "йцукенгшщзхъ\\") :
            (upper ? "QWERTYUIOP{}|" : "qwertyuiop[]\\"), 10, 100);
        Key("Del", () => send("Delete", false), 660, 100, label: "Удалить символ справа");

        var capsKey = Key(caps ? "CAPS" : "Caps", () => { caps = !caps; Fill(); }, 10, 150, 80, label: "Фиксация заглавных букв");
        var shiftKey = Key("Shift", () => { shift = !shift; Fill(); }, 10, 200, 98, label: "Сменить регистр для следующего символа");
        if (caps)
            Activate(capsKey);
        if (shift)
            Activate(shiftKey);

        AddCharacters(russian ? (upper ? "ФЫВАПРОЛДЖЭ" : "фывапролджэ") :
            (upper ? "ASDFGHJKL:\"" : "asdfghjkl;'"), 92, 150);
        AddCharacters(russian ? (upper ? "ЯЧСМИТЬБЮ," : "ячсмитьбю.") :
            (upper ? "ZXCVBNM<>?" : "zxcvbnm,./"), 110, 200);

        var enterFace = new Grid { Width = 98, Height = 98 };
        enterFace.Children.Add(new Path
        {
            Data = Geometry.Parse("M 32,10 Q 32,0 42,0 H 88 Q 98,0 98,10 V 88 Q 98,98 88,98 H 10 Q 0,98 0,88 V 60 Q 0,50 10,50 H 32 Z"),
            Fill = Brushes.White
        });
        enterFace.Children.Add(new TextBlock
        {
            Text = "↵", FontSize = 30, Margin = new Thickness(17, 20, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        });
        var enterKey = Key(enterFace, () => send("Enter", false), 610, 150, 98, 98, "Ввод");
        enterKey.Background = null;

        Key(Symbol("M 15,0 A 15,15 0 1 0 15,30 A 15,15 0 1 0 15,0 M 15,0 C 6,0 6,30 15,30 S 24,0 15,0 M 1,15 H 29 M 3,8 H 27 M 3,22 H 27"),
            () => { russian = !russian; shift = false; Fill(); }, 10, 250, label: "Сменить язык");
        Key(Symbol("M 0,0 V 5 H 46 V 0", new Thickness(0, 23, 0, 0)), () => Write(" "), 60, 250, 648, label: "Пробел");
    }

    private void AddCharacters(string characters, double x, double y)
    {
        foreach (char character in characters)
        {
            string value = character.ToString();
            Key(value, () => Write(value), x, y);
            x += 50;
        }
    }

    private void Write(string value)
    {
        send(value, true);
        if (shift)
        {
            shift = false;
            Fill();
        }
    }

    private VisitorButton Key(object content, Action action, double x, double y, double width = 48, double height = 48,
        string? label = null)
    {
        var key = KioskUi.VisitorButton(content, action, label);
        key.CornerRadius = new CornerRadius(10);
        key.Focusable = false;
        key.IsTabStop = false;
        key.Width = width;
        key.Height = height;
        key.FontSize = 23;
        SetLeft(key, x);
        SetTop(key, y);
        Children.Add(key);
        return key;
    }

    private static Path Symbol(string geometry, Thickness margin = default) => new()
    {
        Data = Geometry.Parse(geometry), Stroke = KioskUi.VisitorInk, StrokeThickness = 1.7, Margin = margin
    };

    private static void Activate(Button key)
    {
        key.Background = KioskUi.BrowserGray;
        key.Foreground = Brushes.White;
    }
}
