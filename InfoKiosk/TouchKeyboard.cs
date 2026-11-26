using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace InfoKiosk;

internal sealed class TouchKeyboard : Grid
{
    private static readonly string[] Russian = { "йцукенгшщзхъ", "фывапролджэ", "ячсмитьбюё" };
    private static readonly string[] English = { "qwertyuiop", "asdfghjkl", "zxcvbnm" };
    private readonly Action<string, bool> send;
    private readonly Action close;
    private bool russian = true;
    private bool shifted;

    public TouchKeyboard(Action<string, bool> send, Action close)
    {
        this.send = send;
        this.close = close;
        Margin = new Thickness(5);
        Focusable = false;
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.None);
        Fill();
    }

    private void Fill()
    {
        Children.Clear();
        RowDefinitions.Clear();
        for (int row = 0; row < 5; row++)
            RowDefinitions.Add(new RowDefinition());

        var digits = NewRow(0);
        foreach (char digit in "1234567890")
            AddText(digits, digit.ToString());
        AddText(digits, "-");
        AddText(digits, "@");
        Add(digits, "⌫", () => send("Backspace", false), 1.4, "Удалить символ слева");

        var letters = russian ? Russian : English;
        for (int index = 0; index < letters.Length; index++)
        {
            var row = NewRow(index + 1);
            if (index == 2)
                Add(row, "⇧", () => { shifted = !shifted; Fill(); }, 1.35, "Заглавная буква", shifted);
            foreach (char character in letters[index])
            {
                var letter = shifted ? char.ToUpperInvariant(character) : character;
                AddText(row, letter.ToString(), true);
            }
            if (index == 0)
                AddText(row, "_");
            if (index == 1)
                Add(row, "Ввод", () => send("Enter", false), 1.65);
            if (index == 2)
            {
                AddText(row, ",");
                AddText(row, ".");
            }
        }

        var footer = NewRow(4);
        Add(footer, russian ? "РУ / EN" : "EN / РУ", () => { russian = !russian; Fill(); }, 1.6, "Сменить язык");
        Add(footer, "Tab", () => send("Tab", false), 1.25);
        AddText(footer, "/");
        AddText(footer, ":");
        Add(footer, "Пробел", () => send(" ", true), 4);
        AddText(footer, "?");
        Add(footer, "←", () => send("ArrowLeft", false), label: "Курсор влево");
        Add(footer, "→", () => send("ArrowRight", false), label: "Курсор вправо");
        Add(footer, "Скрыть", close, 1.7);
    }

    private Grid NewRow(int index)
    {
        var row = new Grid();
        SetRow(row, index);
        Children.Add(row);
        return row;
    }

    private void AddText(Grid row, string value, bool letter = false) => Add(row, value, () =>
    {
        send(value, true);
        if (shifted && letter)
        {
            shifted = false;
            Fill();
        }
    });

    private static void Add(Grid row, string text, Action action, double width = 1, string? label = null, bool accent = false)
    {
        int index = row.ColumnDefinitions.Count;
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width, GridUnitType.Star) });
        var key = KioskUi.Button(text, action, label);
        key.Focusable = false;
        key.IsTabStop = false;
        key.MinHeight = 0;
        key.Padding = new Thickness(0);
        key.Margin = new Thickness(2);
        if (accent)
            KioskUi.Accent(key);
        SetColumn(key, index);
        row.Children.Add(key);
    }
}
