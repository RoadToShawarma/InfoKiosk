using System;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;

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
        SetResourceReference(BackgroundProperty, "Panel");

        var layout = new StackPanel { Margin = new Thickness(18) };
        var repeated = new PasswordBox { MinHeight = 32 };
        var error = KioskUi.Text("", 14, "Muted");
        error.TextWrapping = TextWrapping.Wrap;
        AddField(repeatPassword ? "Новый пароль" : "Пароль администратора", password);
        if (repeatPassword)
            AddField("Повторите пароль", repeated);

        layout.Children.Add(error);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = KioskUi.Button("Отмена", Close);
        cancel.IsCancel = true;
        actions.Children.Add(cancel);
        var ok = KioskUi.Button(repeatPassword ? "Применить" : "Продолжить", () =>
        {
            string entered = password.Password;
            string? message = string.IsNullOrWhiteSpace(entered) ? "Введите пароль." :
                repeatPassword && entered != repeated.Password ? "Пароли не совпадают." : submit(entered);
            if (message == null)
                DialogResult = true;
            else
            {
                error.Text = message;
                password.Focus();
            }
        });
        ok.IsDefault = true;
        KioskUi.Accent(ok);
        actions.Children.Add(ok);
        layout.Children.Add(actions);
        Content = layout;
        Loaded += (_, _) => password.Focus();

        void AddField(string label, PasswordBox field)
        {
            var caption = new Label
            {
                Content = label, Target = field, Padding = new Thickness(0, 0, 0, 4)
            };
            caption.SetResourceReference(Control.ForegroundProperty, "Ink");
            layout.Children.Add(caption);
            field.Margin = new Thickness(0, 0, 0, 8);
            layout.Children.Add(field);
        }
    }
}
