using System;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace InfoKiosk;

internal static class AdminPassword
{
    private const int SaltSize = 16;
    private const int HashSize = 32;
    private const int Iterations = 600_000;
    private const string Prefix = "pbkdf2-sha256:";

    public static string Create(string password)
    {
        var salt = new byte[SaltSize];
        using var random = RandomNumberGenerator.Create();
        random.GetBytes(salt);
        var result = new byte[SaltSize + HashSize];
        Buffer.BlockCopy(salt, 0, result, 0, SaltSize);
        Buffer.BlockCopy(Derive(password, salt), 0, result, SaltSize, HashSize);
        return Prefix + Convert.ToBase64String(result);
    }

    public static bool IsValid(string? hash) => string.IsNullOrEmpty(hash) || Read(hash!) != null;

    public static bool Matches(string hash, string password)
    {
        var expected = Read(hash);
        if (expected == null)
            return false;
        var salt = new byte[SaltSize];
        Buffer.BlockCopy(expected, 0, salt, 0, SaltSize);
        byte[] actual = Derive(password, salt);
        int difference = 0;
        for (int i = 0; i < HashSize; i++)
            difference |= expected[SaltSize + i] ^ actual[i];
        return difference == 0;
    }

    private static byte[] Derive(string password, byte[] salt)
    {
#if LEGACY
        using var derive = new Rfc2898DeriveBytes(password, salt, Iterations, HashAlgorithmName.SHA256);
        return derive.GetBytes(HashSize);
#else
        return Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, HashSize);
#endif
    }

    private static byte[]? Read(string hash)
    {
        if (!hash.StartsWith(Prefix, StringComparison.Ordinal))
            return null;
        try
        {
            var bytes = Convert.FromBase64String(hash.Substring(Prefix.Length));
            return bytes.Length == SaltSize + HashSize ? bytes : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}

internal sealed class PasswordDialog : Window
{
    private readonly PasswordBox password = new() { MinHeight = 32 };

    public PasswordDialog(Window owner, string title, Func<string, string?> submit, bool repeatPassword = false)
    {
        Owner = owner;
        KioskUi.UseSettingsControls(this);
        Title = title;
        Icon = owner.Icon;
        Width = Math.Min(400, owner.ActualWidth);
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        FontFamily = owner.FontFamily;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;

        var layout = new StackPanel { Margin = new Thickness(18) };
        var heading = KioskUi.Text(title, 20);
        heading.Margin = new Thickness(0, 0, 0, 10);
        layout.Children.Add(heading);
        var repeated = new PasswordBox { MinHeight = 32 };
        var error = KioskUi.Text("", 14, "Muted");
        error.TextWrapping = TextWrapping.Wrap;
        Button? toggle = null;
        bool showPassword = false;
        if (repeatPassword)
        {
            const string eye = "F0 M0,8 Q10,-6 20,8 Q10,22 0,8 Z M3,8 Q10,-1 17,8 Q10,17 3,8 Z M13,8 A3,3 0 1 1 7,8 A3,3 0 1 1 13,8 Z";
            toggle = KioskUi.Button(KioskIcons.ActionIcon(eye, 20), label: "Показать пароль");
            toggle.MinHeight = 32;
            toggle.Padding = new Thickness(8, 0, 8, 0);
            toggle.Margin = new Thickness(4, 0, 0, 0);
            toggle.Click += (_, _) =>
            {
                showPassword = !showPassword;
                string action = showPassword ? "Скрыть пароль" : "Показать пароль";
                toggle.ToolTip = action;
                System.Windows.Automation.AutomationProperties.SetName(toggle, action);
            };
        }
        AddField(repeatPassword ? "Новый пароль" : "Пароль администратора", password);
        if (repeatPassword)
            AddField("Повторите пароль", repeated);

        layout.Children.Add(error);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = repeatPassword ? KioskUi.CancelButton(Close) : KioskUi.Button("Отмена", Close);
        cancel.IsCancel = true;
        actions.Children.Add(cancel);
        void Submit()
        {
            string entered = password.Password;
            string? message = string.IsNullOrWhiteSpace(entered) ? "Введите пароль." :
                repeatPassword && entered != repeated.Password ? "Пароли не совпадают." : submit(entered);
            if (message == null)
                DialogResult = true;
            else
            {
                error.Text = message;
                if (password.IsVisible)
                    password.Focus();
            }
        }
        var ok = repeatPassword
            ? KioskUi.Button(KioskIcons.CommandGlyph("Apply", 22), Submit, "Применить", round: true)
            : KioskUi.Button("Продолжить", Submit);
        ok.IsDefault = true;
        KioskUi.Accent(ok);
        actions.Children.Add(ok);
        var footer = new DockPanel();
        if (repeatPassword)
        {
            var input = InputLanguageManager.Current;
            var language = KioskUi.Text("", 14, "Muted");
            void RefreshLanguage() => language.Text = input.CurrentInputLanguage.TwoLetterISOLanguageName.ToUpperInvariant();
            void Changed(object sender, InputLanguageEventArgs e) => RefreshLanguage();
            Loaded += (_, _) =>
            {
                RefreshLanguage();
                input.InputLanguageChanged += Changed;
            };
            Closed += (_, _) => input.InputLanguageChanged -= Changed;
            var frame = KioskUi.Panel(language, new Thickness(8, 0, 8, 0));
            frame.MinHeight = 32;
            frame.CornerRadius = new CornerRadius(12);
            frame.BorderThickness = new Thickness(1);
            frame.SetResourceReference(Border.BorderBrushProperty, "Border");
            frame.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(frame, Dock.Left);
            footer.Children.Add(frame);
        }
        footer.Children.Add(actions);
        layout.Children.Add(footer);
        var panel = KioskUi.Panel(layout, new Thickness(0));
        panel.CornerRadius = new CornerRadius(24);
        panel.BorderThickness = new Thickness(1);
        panel.SetResourceReference(Border.BorderBrushProperty, "Border");
        panel.BorderThickness = new Thickness(1);
        panel.SetResourceReference(Border.BorderBrushProperty, "Border");
        Content = panel;
        Loaded += (_, _) => password.Focus();

        void AddField(string label, PasswordBox field)
        {
            var caption = new Label
            {
                Content = label, Target = field, Padding = new Thickness(0, 0, 0, 4)
            };
            caption.SetResourceReference(Control.ForegroundProperty, "Ink");
            layout.Children.Add(caption);
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var editors = new Grid();
            editors.Children.Add(field);
            if (toggle != null)
            {
                var visible = new TextBox { Visibility = Visibility.Collapsed, IsUndoEnabled = false };
                editors.Children.Add(visible);
                visible.TextChanged += (_, _) =>
                {
                    if (visible.Visibility == Visibility.Visible)
                        field.Password = visible.Text;
                };
                toggle.Click += (_, _) =>
                {
                    if (showPassword)
                        visible.Text = field.Password;
                    field.Visibility = showPassword ? Visibility.Collapsed : Visibility.Visible;
                    visible.Visibility = showPassword ? Visibility.Visible : Visibility.Collapsed;
                    caption.Target = showPassword ? visible : field;
                    if (!showPassword)
                        visible.Clear();
                    if (field == password)
                    {
                        caption.Target.Focus();
                        if (showPassword)
                            visible.CaretIndex = visible.Text.Length;
                    }
                };
                if (field == password)
                {
                    DockPanel.SetDock(toggle, Dock.Right);
                    row.Children.Add(toggle);
                }
            }
            row.Children.Add(editors);
            layout.Children.Add(row);
        }
    }
}
