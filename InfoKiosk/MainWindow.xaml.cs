using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace InfoKiosk;

public partial class MainWindow : Window
{
    private KioskSettings settings = new();
    private BrowserView? browser;

    public MainWindow()
    {
        InitializeComponent();
        string? loadError = null;
        try { settings = SettingsStore.Load(); }
        catch (Exception error) { loadError = error.Message; }
        KioskUi.ApplyTheme(settings.Theme);
        ShowMenu();

        Loaded += (_, _) => Focus();
        PreviewKeyDown += (_, e) =>
        {
            if (browser == null && e.Key == Key.F12 &&
                Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
            {
                e.Handled = true;
                OpenSettings();
            }
        };
        Closed += (_, _) => browser?.Dispose();
        if (loadError != null)
        {
            // Keep the menu available so an administrator can import a backup.
            Loaded += (_, _) => MessageBox.Show(this,
                "Не удалось прочитать сохранённые настройки. Откройте редактор сочетанием Ctrl+Shift+F12.\n\n" + loadError,
                Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ShowMenu()
    {
        browser?.Dispose();
        browser = null;
        Screen.Children.Clear();
        bool hasElements = settings.Pages.Any(page => page.Links.Count > 0) ||
                           settings.ShowMap || (settings.ShowSocial && settings.Social.Count > 0);
        if (hasElements)
        {
            var menu = new MenuView(settings, OpenLink, ShowAbout);
            menu.PreviewMouseRightButtonUp += (_, e) =>
            {
                e.Handled = true;
                OpenSettings();
            };
            Screen.Children.Add(menu);
        }
        else
        {
            ShowEmptyMenu();
        }

        if (IsLoaded)
            Focus();
    }

    private void ShowEmptyMenu()
    {
        var content = new StackPanel();
        var plus = KioskUi.Text("+", 56, "Accent");
        plus.HorizontalAlignment = HorizontalAlignment.Center;
        content.Children.Add(plus);
        content.Children.Add(KioskUi.Text("Добавить элементы", 22));

        var add = KioskUi.Button(content, () => OpenSettings(editMenu: true), "Добавить элементы");
        add.HorizontalAlignment = HorizontalAlignment.Center;
        add.VerticalAlignment = VerticalAlignment.Center;
        add.Background = Brushes.Transparent;
        add.BorderBrush = Brushes.Transparent;
        Screen.Children.Add(add);

        var info = KioskUi.Button("О программе", ShowAbout);
        info.HorizontalAlignment = HorizontalAlignment.Right;
        info.VerticalAlignment = VerticalAlignment.Top;
        info.Margin = new Thickness(24, 12, 24, 12);
        Screen.Children.Add(info);
    }

    private async void OpenLink(KioskLink link)
    {
        browser = new BrowserView(this, settings, ShowMenu);
        Screen.Children.Clear();
        Screen.Children.Add(browser);
        await browser.OpenAsync(link);
    }

    private void OpenSettings(bool editMenu = false)
    {
        var dialog = new SettingsWindow(this, settings, editMenu);
        if (dialog.ShowDialog() != true)
            return;
        settings = dialog.Result;
        KioskUi.ApplyTheme(settings.Theme);
        ShowMenu();
    }

    private void ShowAbout()
    {
        var dialog = new Window
        {
            Owner = this,
            Title = "О программе",
            Icon = Icon,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            Width = Math.Min(540, ActualWidth),
            SizeToContent = SizeToContent.Height,
            FontFamily = FontFamily
        };
        dialog.SetResourceReference(BackgroundProperty, "Panel");
        var layout = new StackPanel { Margin = new Thickness(24) };
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var icon = new Image { Source = Icon, Width = 64, Height = 64, Margin = new Thickness(0, 0, 14, 0) };
        header.Children.Add(icon);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var title = KioskUi.Text(Title, 26);
        title.FontWeight = FontWeights.SemiBold;
        title.TextWrapping = TextWrapping.Wrap;
        titles.Children.Add(title);
        titles.Children.Add(KioskUi.Text($"Версия {BuildInfo.Version} · {BuildInfo.Flavor} · {BuildInfo.Architecture}", 15, "Muted"));
        header.Children.Add(titles);
        layout.Children.Add(header);

        foreach (string credit in new[]
        {
            "Функционал: RoadToShawarma",
            "Код: Codex",
            "UI/UX: Codex, RoadToShawarma",
            "Страница проекта: GitHub"
        })
        {
            var line = KioskUi.Text(credit);
            line.Margin = new Thickness(0, 3, 0, 3);
            layout.Children.Add(line);
        }

        var text = KioskUi.Text("Инфокиоск помогает посетителям библиотеки открывать полезные сайты, находить библиотеку на карте и переходить в её социальные сети.", 16, "Muted");
        text.TextWrapping = TextWrapping.Wrap;
        text.Margin = new Thickness(0, 12, 0, 14);
        layout.Children.Add(text);

        var close = KioskUi.Button("Закрыть", dialog.Close);
        close.IsCancel = true;
        close.HorizontalAlignment = HorizontalAlignment.Right;
        KioskUi.Accent(close);
        layout.Children.Add(close);
        dialog.Content = layout;
        dialog.ShowDialog();
    }
}

internal static class BuildInfo
{
#if LEGACY
    public const string Flavor = "Legacy";
#else
    public const string Flavor = "Modern";
#endif
    public static string Architecture => Environment.Is64BitProcess ? "x64" : "x86";
    public static string Version => typeof(BuildInfo).Assembly.GetName().Version!.ToString(3);
}
