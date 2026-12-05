using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace InfoKiosk;

public partial class MainWindow : Window
{
    private KioskSettings settings = new();
    private MenuView? menu;
    private IDisposable? webView;
    private IInputElement? focusBeforeAbout;

    public MainWindow()
    {
        InitializeComponent();
        AboutVersion.Text = $"Версия {BuildInfo.Version} · {BuildInfo.Flavor} · {BuildInfo.Architecture}";
        string? loadError = null;
        try { settings = SettingsStore.Load(); }
        catch (Exception error) { loadError = error.Message; }
        KioskUi.ApplyTheme(settings.Theme);
        ShowMenu();

        Loaded += (_, _) => Focus();
        PreviewKeyDown += (_, e) =>
        {
            if (AboutOverlay.IsVisible)
            {
                e.Handled = true;
                if (e.Key == Key.Escape)
                    HideAbout();
                return;
            }

            if (webView == null && e.Key == Key.F12 &&
                Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
            {
                e.Handled = true;
                OpenSettings();
            }
        };
        Closed += (_, _) => webView?.Dispose();
        if (loadError != null)
        {
            // Keep the menu available so an administrator can import a backup.
            Loaded += (_, _) => MessageBox.Show(this,
                "Не удалось прочитать сохранённые настройки. Откройте параметры сочетанием Ctrl+Shift+F12.\n\n" + loadError,
                Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ShowMenu()
    {
        webView?.Dispose();
        webView = null;
        Screen.Children.Clear();
        if (menu == null)
        {
            bool hasElements = settings.Pages.Any(page => page.Links.Count > 0) ||
                               settings.ShowMap || (settings.ShowSocial && settings.Social.Count > 0);
            menu = new MenuView(settings, OpenLink, ShowAbout,
                addElements: hasElements ? null : () => OpenSettings(editMenu: true),
                exit: hasElements ? null : Close, openMap: OpenMap,
                openSettings: hasElements ? null : () => OpenSettings());
            menu.ContextMenu = new ContextMenu { Style = (Style)FindResource("KioskContextMenu") };
            AddMenuAction("Параметры", KioskIcons.Gear, () => OpenSettings());
            AddMenuAction("Редактор", KioskIcons.Document, () => OpenSettings(true));
            AddMenuAction("Закрыть", KioskIcons.Close, Close);

            void AddMenuAction(string title, string symbol, Action action)
            {
                var item = new MenuItem { Header = title, Icon = KioskIcons.ActionIcon(symbol, 18) };
                item.Click += (_, _) => action();
                menu.ContextMenu.Items.Add(item);
            }
        }
        Screen.Children.Add(menu);

        if (IsLoaded)
            Focus();
    }

    private async void OpenLink(KioskLink link)
    {
        var browser = new BrowserView(this, settings, ShowMenu);
        ShowWebView(browser);
        await browser.OpenAsync(link);
    }

    private async void OpenMap()
    {
        var map = new MapView(this, settings, ShowMenu);
        ShowWebView(map);
        await map.OpenAsync(settings.MapUrl);
    }

    private void ShowWebView<T>(T view) where T : UIElement, IDisposable
    {
        webView?.Dispose();
        webView = view;
        Screen.Children.Clear();
        Screen.Children.Add(view);
    }

    private void OpenSettings(bool editMenu = false)
    {
        if (!Authorize(editMenu ? "Редактор" : "Параметры"))
            return;
        var originalTheme = settings.Theme;
        var originalMenu = menu;
        AdministrationWindow dialog = editMenu
            ? new EditorWindow(this, settings, PreviewEditor)
            : new SettingsWindow(this, settings, PreviewTheme);
        if (dialog.ShowDialog() != true)
        {
            if (editMenu || settings.Theme != originalTheme || menu != originalMenu)
            {
                settings.Theme = originalTheme;
                KioskUi.ApplyTheme(originalTheme);
                menu = originalMenu;
                ShowMenu();
            }
            return;
        }
        settings = dialog.Result;
        KioskUi.ApplyTheme(settings.Theme);
        menu = null;
        ShowMenu();

        void PreviewEditor(KioskSettings draft, int page, int link, int social)
        {
            bool empty = !draft.Pages.Any(p => p.Links.Count > 0) && !draft.ShowMap &&
                         !(draft.ShowSocial && draft.Social.Count > 0);
            Action? placeholder = empty ? () => { } : null;
            Screen.Children.Clear();
            Screen.Children.Add(new MenuView(draft, null, null, page, addElements: placeholder,
                exit: placeholder, openSettings: placeholder, initialLink: link, initialSocial: social));
        }

        void PreviewTheme(string theme)
        {
            if (settings.Theme == theme) return;
            settings.Theme = theme;
            KioskUi.ApplyTheme(theme);
            menu = null;
            ShowMenu();
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!e.Cancel && !Authorize("Выход"))
            e.Cancel = true;
    }

    private bool Authorize(string title)
    {
        var hash = settings.AdminPasswordHash;
        if (string.IsNullOrEmpty(hash))
            return true;
        var dialog = new PasswordDialog(this, title,
            password => AdminPassword.Matches(hash!, password) ? null : "Неверный пароль.");
        return dialog.ShowDialog() == true;
    }

    private void ShowAbout()
    {
        focusBeforeAbout = Keyboard.FocusedElement;
        AboutOverlay.Visibility = Visibility.Visible;
        AboutOverlay.Focus();
    }

    private void AboutOverlay_MouseUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        HideAbout();
    }

    private void HideAbout()
    {
        AboutOverlay.Visibility = Visibility.Collapsed;
        Keyboard.Focus(focusBeforeAbout ?? this);
        focusBeforeAbout = null;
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
