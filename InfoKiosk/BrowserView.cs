using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace InfoKiosk;

internal sealed class BrowserView : Grid, IDisposable
{
    private readonly Window owner;
    private readonly SitePolicy policy;
    private readonly string titleMode;
    private readonly WebView2 web = new();
    private readonly Grid viewport = new();
    private readonly Border scrollTrack = new() { Width = 10 };
    private readonly Border scrollThumb = new() { Width = 6, CornerRadius = new CornerRadius(3) };
    private readonly Canvas scrollIndicator = new() { IsHitTestVisible = false };
    private readonly TextBlock caption = KioskUi.Text("Браузер", 16);
    private readonly TextBlock address = KioskUi.Text("", 15);
    private readonly TextBlock status = KioskUi.Text("", 14);
    private readonly Popup upPopup;
    private readonly Popup bottomControlsPopup;
    private readonly Popup keyboardPopup;
    private readonly Viewbox keyboardPanel;
    private readonly Image keyboardIcon;
    private readonly ImageSource keyboardInactiveImage;
    private readonly ImageSource keyboardActiveImage;
    private readonly DispatcherTimer scrollTimer = new() { Interval = TimeSpan.FromMilliseconds(220) };
    private readonly SemaphoreSlim inputQueue = new(1);
    private readonly Button back;
    private readonly Button forward;
    private readonly Button reload;
    private CoreWebView2? core;
    private bool keyboardVisible;
    private bool disposed;
    private bool readingScroll;
    private bool loading;

    public BrowserView(Window owner, KioskSettings settings, Action close)
    {
        this.owner = owner;
        policy = new SitePolicy(settings);
        titleMode = settings.BrowserTitle;
        Background = Brushes.White;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());

        var chrome = new DockPanel { Height = 85, Margin = new Thickness(14, 0, 14, 0) };
        back = BrowserButton(KioskUi.VisitorIcon("BrowserBack", 21, 33), () => core?.GoBack(), "Назад");
        forward = BrowserButton(KioskUi.VisitorIcon("BrowserForward", 21, 33), () => core?.GoForward(), "Вперёд");
        reload = BrowserButton(KioskUi.VisitorIcon("BrowserReload", 30, 30), () => core?.Reload(), "Обновить");
        back.IsEnabled = forward.IsEnabled = reload.IsEnabled = false;

        var navigation = new StackPanel { Orientation = Orientation.Horizontal };
        navigation.Children.Add(back);
        navigation.Children.Add(forward);
        navigation.Children.Add(reload);
        DockPanel.SetDock(navigation, Dock.Left);
        chrome.Children.Add(navigation);

        var home = BrowserButton(KioskUi.VisitorIcon("BrowserClose", 33, 33), close, "Закрыть браузер и вернуться в меню");
        DockPanel.SetDock(home, Dock.Right);
        chrome.Children.Add(home);

        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        caption.TextTrimming = address.TextTrimming = TextTrimming.CharacterEllipsis;
        caption.Foreground = address.Foreground = KioskUi.VisitorInk;
        caption.TextAlignment = address.TextAlignment = TextAlignment.Center;
        address.Visibility = Visibility.Collapsed;
        titles.Children.Add(caption);
        titles.Children.Add(address);
        chrome.Children.Add(new Border
        {
            Background = KioskUi.BrowserSurface, CornerRadius = new CornerRadius(20),
            Padding = new Thickness(16, 2, 16, 2), Margin = new Thickness(26, 0, 26, 0),
            MinHeight = 40, VerticalAlignment = VerticalAlignment.Center, Child = titles
        });

        var top = new StackPanel();
        top.Children.Add(chrome);
        status.Margin = new Thickness(6, 2, 6, 3);
        status.TextWrapping = TextWrapping.Wrap;
        status.Foreground = KioskUi.BrowserGray;
        status.TextAlignment = TextAlignment.Center;
        status.Visibility = Visibility.Collapsed;
        top.Children.Add(status);
        Children.Add(top);

        var content = new DockPanel();
        scrollTrack.Background = Brushes.White;
        scrollThumb.Background = KioskUi.BrowserGray;
        scrollThumb.Visibility = Visibility.Collapsed;
        Canvas.SetLeft(scrollThumb, 2);
        scrollIndicator.Children.Add(scrollThumb);
        scrollTrack.Child = scrollIndicator;
        DockPanel.SetDock(scrollTrack, Dock.Right);
        content.Children.Add(scrollTrack);
        viewport.ClipToBounds = true;
        viewport.Children.Add(web);
        content.Children.Add(viewport);
        SetRow(content, 1);
        Children.Add(content);

        upPopup = Overlay(SiteButton(KioskUi.VisitorIcon("BrowserUp", 60, 60), () => Scroll(-1), "Прокрутить вверх"));
        var bottomControls = new StackPanel();
        var down = SiteButton(KioskUi.VisitorIcon("BrowserDown", 60, 60), () => Scroll(1), "Прокрутить вниз");
        down.Margin = new Thickness(0, 0, 0, 9);
        bottomControls.Children.Add(down);
        keyboardIcon = KioskUi.VisitorIcon("BrowserKeyboard", 60, 60);
        keyboardInactiveImage = keyboardIcon.Source;
        keyboardActiveImage = (ImageSource)Application.Current.FindResource("BrowserKeyboardActive");
        bottomControls.Children.Add(SiteButton(keyboardIcon, ToggleKeyboard, "Показать или скрыть клавиатуру"));
        bottomControlsPopup = Overlay(bottomControls);
        keyboardPanel = new Viewbox { Child = new TouchKeyboard(SendKey, HideKeyboard) };
        keyboardPopup = Overlay(keyboardPanel);

        viewport.SizeChanged += ViewportChanged;
        owner.Activated += OwnerActivationChanged;
        owner.Deactivated += OwnerActivationChanged;
        scrollTimer.Tick += ReadScroll;
    }

    public async Task OpenAsync(KioskLink link)
    {
        caption.Text = link.Title;
        var uri = SitePolicy.ConfiguredWebUri(link.Url);
        if (uri == null || !policy.Allows(uri.AbsoluteUri))
        {
            SetStatus("Переход на этот сайт запрещён настройками киоска.");
            return;
        }

        loading = true;
        SetStatus("Запуск браузера…");
        try
        {
            string? runtimeDirectory = null;
#if LEGACY
            string fixedRuntime = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "WebView2Runtime");
            if (File.Exists(Path.Combine(fixedRuntime, "msedgewebview2.exe")))
                runtimeDirectory = fixedRuntime;
            string version = CoreWebView2Environment.GetAvailableBrowserVersionString(runtimeDirectory);
            if (!version.StartsWith("109.", StringComparison.Ordinal))
                throw new InvalidOperationException("Для сборки Legacy требуется WebView2 Runtime версии 109.");
#endif
            var profile = Path.Combine(SettingsStore.DataDirectory, "Browser", BuildInfo.Flavor, BuildInfo.Architecture);
            var environment = await CoreWebView2Environment.CreateAsync(runtimeDirectory, profile);
            if (disposed)
                return;
            await web.EnsureCoreWebView2Async(environment);
            if (disposed)
                return;

            core = web.CoreWebView2;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Settings.AreDefaultScriptDialogsEnabled = false;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsWebMessageEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            core.DownloadStarting += (_, e) => { e.Cancel = true; e.Handled = true; };
            core.NavigationStarting += NavigationStarting;
            core.FrameNavigationStarting += (_, e) => e.Cancel = e.Uri != "about:blank" && e.Uri != "about:srcdoc" && !policy.Allows(e.Uri);
            core.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                if (policy.Allows(e.Uri))
                    core.Navigate(e.Uri);
                else
                    SetStatus("Всплывающее окно заблокировано настройками киоска.");
            };
            core.NavigationCompleted += (_, e) =>
            {
                if (e.IsSuccess)
                    SetStatus("");
                else if (e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
                    SetStatus($"Не удалось загрузить страницу ({e.WebErrorStatus}).");
                UpdateCaption();
            };
            core.HistoryChanged += (_, _) => UpdateCaption();
            core.SourceChanged += (_, _) => UpdateCaption();
            core.DocumentTitleChanged += (_, _) => UpdateCaption();
            core.ProcessFailed += (_, _) => SetStatus("Сбой браузера. Обновите страницу или откройте её снова из меню.");

            using var resource = typeof(BrowserView).Assembly.GetManifestResourceStream("InfoKiosk.BrowserPage.js")!;
            using var reader = new StreamReader(resource);
            await core.AddScriptToExecuteOnDocumentCreatedAsync(reader.ReadToEnd());
            if (disposed)
                return;
            loading = false;
            core.Navigate(uri.AbsoluteUri);
            reload.IsEnabled = true;
            scrollTimer.Start();
            PositionOverlays();
        }
        catch (Exception error) when (!disposed)
        {
            loading = false;
            web.Visibility = Visibility.Hidden;
            string dependency = BuildInfo.Flavor == "Legacy"
                ? "Установите WebView2 Runtime 109 для этой сборки." : "Установите WebView2 Evergreen Runtime.";
            SetStatus($"Не удалось запустить браузер. {dependency} {error.Message}");
        }
        catch (Exception) when (disposed)
        {
            // Closing the view can interrupt asynchronous initialization.
        }
    }

    private void NavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (!policy.Allows(e.Uri))
        {
            e.Cancel = true;
            SetStatus("Переход на этот сайт запрещён настройками киоска.");
            return;
        }
        SetStatus("Загрузка страницы…");
        HideKeyboard();
        scrollThumb.Visibility = Visibility.Collapsed;
    }

    private void UpdateCaption()
    {
        if (core == null || disposed)
            return;
        string uri = core.Source;
        string title = core.DocumentTitle;
        bool hasAddress = SitePolicy.WebUri(uri) != null;
        caption.Text = titleMode == "Адрес" && hasAddress ? uri :
            !string.IsNullOrWhiteSpace(title) ? title : "Браузер";
        caption.ToolTip = caption.Text;
        address.Text = uri;
        address.ToolTip = uri;
        address.Visibility = titleMode == "Название и адрес" && hasAddress ? Visibility.Visible : Visibility.Collapsed;
        caption.FontSize = address.Visibility == Visibility.Visible ? 16 : 23;
        back.IsEnabled = core.CanGoBack;
        forward.IsEnabled = core.CanGoForward;
    }

    private void SetStatus(string message)
    {
        status.Text = message;
        status.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
    }

    private static Button BrowserButton(Image icon, Action click, string name)
    {
        var button = KioskUi.VisitorButton(icon, click, name);
        button.Focusable = false;
        button.IsTabStop = false;
        button.Width = 57;
        button.Height = 57;
        return button;
    }

    private static Button SiteButton(Image icon, Action click, string name)
    {
        var button = BrowserButton(icon, click, name);
        button.Width = button.Height = 60;
        button.Background = Brushes.Transparent;
        return button;
    }

    // The WPF WebView2 uses a child HWND. A non-activating popup can draw above it
    // while leaving keyboard focus in the web document, including inside frames.
    private Popup Overlay(UIElement child) => new()
    {
        PlacementTarget = viewport,
        Placement = PlacementMode.Relative,
        AllowsTransparency = true,
        Focusable = false,
        StaysOpen = true,
        Child = child
    };

    private void ViewportChanged(object sender, SizeChangedEventArgs e) => PositionOverlays();

    private void OwnerActivationChanged(object? sender, EventArgs e) => PositionOverlays();

    private void PositionOverlays()
    {
        bool visible = !disposed && !loading && core != null && owner.IsActive &&
                       viewport.ActualHeight > 0 && viewport.ActualWidth > 0;
        if (visible)
        {
            double width = viewport.ActualWidth;
            double height = viewport.ActualHeight;
            double controlsX = Math.Max(0, width - 67);
            upPopup.HorizontalOffset = bottomControlsPopup.HorizontalOffset = controlsX;
            upPopup.VerticalOffset = Math.Min(35, Math.Max(0, height - 189));
            bottomControlsPopup.VerticalOffset = Math.Max(0, height - 164);
            double sideInset = Math.Min(82, width / 5);
            const double keyboardAspect = TouchKeyboard.DesignWidth / TouchKeyboard.DesignHeight;
            keyboardPanel.Width = Math.Min(TouchKeyboard.DesignWidth, Math.Min(width - 2 * sideInset, height * 0.70 * keyboardAspect));
            keyboardPanel.Height = keyboardPanel.Width / keyboardAspect;
            keyboardPopup.HorizontalOffset = (width - keyboardPanel.Width) / 2;
            keyboardPopup.VerticalOffset = Math.Max(0, height - keyboardPanel.Height - 4);
        }
        upPopup.IsOpen = bottomControlsPopup.IsOpen = visible;
        keyboardIcon.Source = keyboardVisible ? keyboardActiveImage : keyboardInactiveImage;
        keyboardPopup.IsOpen = visible && keyboardVisible;
    }

    private void ToggleKeyboard()
    {
        keyboardVisible = !keyboardVisible;
        PositionOverlays();
        if (keyboardVisible)
            _ = RunScript("window.__infoKioskPage?.reveal()");
    }

    private void HideKeyboard()
    {
        keyboardVisible = false;
        PositionOverlays();
    }

    private void Scroll(int direction) => _ = RunScript($"window.__infoKioskPage?.scroll({direction})");

    private async void ReadScroll(object? sender, EventArgs e)
    {
        if (readingScroll || disposed || !owner.IsActive)
            return;
        readingScroll = true;
        try
        {
            string state = await RunScript("window.__infoKioskPage?.state()");
            var parts = state.Trim('"').Split(',');
            if (disposed || parts.Length != 3 ||
                !double.TryParse(parts[0], NumberStyles.Number, CultureInfo.InvariantCulture, out double offset) ||
                !double.TryParse(parts[1], NumberStyles.Number, CultureInfo.InvariantCulture, out double max) ||
                !double.TryParse(parts[2], NumberStyles.Number, CultureInfo.InvariantCulture, out double view) || max <= 0 || view <= 0)
            {
                scrollThumb.Visibility = Visibility.Collapsed;
                return;
            }
            double height = scrollTrack.ActualHeight;
            scrollThumb.Height = Math.Min(height, Math.Max(22, height * view / (max + view)));
            Canvas.SetTop(scrollThumb, (height - scrollThumb.Height) * Math.Min(1, Math.Max(0, offset / max)));
            scrollThumb.Visibility = Visibility.Visible;
        }
        finally
        {
            readingScroll = false;
        }
    }

    private async Task<string> RunScript(string script)
    {
        if (disposed || core == null)
            return "";
        try { return await core.ExecuteScriptAsync(script); }
        catch (InvalidOperationException) { return ""; }
        catch (System.Runtime.InteropServices.COMException) { return ""; }
    }

    private async void SendKey(string key, bool text)
    {
        await inputQueue.WaitAsync();
        try
        {
            if (disposed || core == null || !keyboardVisible)
                return;
            if (text)
            {
                // All text comes from the built-in keyboard layout.
                var escaped = key.Replace("\\", "\\\\").Replace("\"", "\\\"");
                await core.CallDevToolsProtocolMethodAsync("Input.insertText", "{\"text\":\"" + escaped + "\"}");
                return;
            }
            int virtualKey = key switch
            {
                "Backspace" => 8, "Enter" => 13, "Delete" => 46,
                _ => throw new ArgumentOutOfRangeException(nameof(key))
            };
            string properties = $",\"key\":\"{key}\",\"code\":\"{key}\",\"windowsVirtualKeyCode\":{virtualKey}";
            await core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", "{\"type\":\"rawKeyDown\"" + properties + "}");
            if (disposed)
                return;
            if (key == "Enter")
                await core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", "{\"type\":\"char\",\"text\":\"\\r\"" + properties + "}");
            if (!disposed)
                await core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", "{\"type\":\"keyUp\"" + properties + "}");
        }
        catch (InvalidOperationException) { }
        catch (System.Runtime.InteropServices.COMException) { }
        finally
        {
            inputQueue.Release();
        }
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        scrollTimer.Stop();
        upPopup.IsOpen = bottomControlsPopup.IsOpen = false;
        keyboardPopup.IsOpen = false;
        owner.Activated -= OwnerActivationChanged;
        owner.Deactivated -= OwnerActivationChanged;
        viewport.SizeChanged -= ViewportChanged;
        web.Dispose();
    }
}
