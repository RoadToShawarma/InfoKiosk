using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace InfoKiosk;

internal sealed class BrowserView : Grid, IDisposable
{
    private readonly Window owner;
    private readonly string titleMode;
    private readonly KioskWebView web;
    private readonly Grid viewport = new();
    private readonly Border scrollTrack = new() { Width = 10 };
    private readonly Border scrollThumb = new() { Width = 6, CornerRadius = new CornerRadius(3) };
    private readonly Canvas scrollIndicator = new() { IsHitTestVisible = false };
    private readonly TextBlock caption = KioskUi.Text("Браузер", 23);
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
    private readonly RotateTransform reloadRotation = new();
    private ulong? activeNavigation;
    private CoreWebView2? core => web.Core;
    private bool keyboardVisible;
    private bool disposed;
    private bool readingScroll;
    private bool loading;

    public BrowserView(Window owner, KioskSettings settings, Action close)
    {
        this.owner = owner;
        web = new KioskWebView(settings, SetStatus);
        titleMode = settings.BrowserTitle;
        Background = Brushes.White;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());

        var chrome = new DockPanel { Height = 85, Margin = new Thickness(14, 0, 14, 0) };
        back = BrowserButton(KioskUi.VisitorIcon("BrowserBack", 21, 33), () => core?.GoBack(), "Назад");
        forward = BrowserButton(KioskUi.VisitorIcon("BrowserForward", 21, 33), () => core?.GoForward(), "Вперёд");
        back.Background = forward.Background = Brushes.Transparent;
        var reloadIcon = KioskUi.VisitorIcon("BrowserReload", 30, 30);
        reloadIcon.RenderTransformOrigin = new Point(0.5, 0.5);
        reloadIcon.RenderTransform = reloadRotation;
        reload = BrowserButton(reloadIcon, () => core?.Reload(), "Обновить");
        back.IsEnabled = forward.IsEnabled = reload.IsEnabled = false;

        var navigation = new StackPanel { Orientation = Orientation.Horizontal };
        navigation.Children.Add(back);
        navigation.Children.Add(forward);
        navigation.Children.Add(reload);
        DockPanel.SetDock(navigation, Dock.Left);
        chrome.Children.Add(navigation);

        var home = BrowserButton(KioskUi.VisitorIcon("BrowserClose", 33, 33), close, "Закрыть браузер и вернуться в меню");
        Loaded += (_, _) => home.Focus();
        DockPanel.SetDock(home, Dock.Right);
        chrome.Children.Add(home);

        var titles = new CaptionViewport { Child = caption, ClipToBounds = true };
        caption.FontFamily = MenuPage.FontFamilies[MenuPage.DefaultFontFamily];
        caption.Foreground = KioskUi.VisitorInk;
        caption.TextAlignment = TextAlignment.Center;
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
        viewport.Children.Add(web.Element);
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

        LayoutUpdated += BrowserLayoutUpdated;
        owner.Activated += OwnerActivationChanged;
        owner.Deactivated += OwnerActivationChanged;
        scrollTimer.Tick += ReadScroll;
    }

    public async Task OpenAsync(KioskLink link)
    {
        SetCaption(link.Title, link.Url);
        loading = true;
        try
        {
            var uri = await web.PrepareAsync(link.Url);
            if (uri == null || core is not { } session)
                return;

            session.NavigationStarting += (_, e) =>
            {
                if (e.Cancel)
                    return;
                if (activeNavigation == null)
                {
                    double angle = reloadRotation.Angle % 360;
                    var spin = new DoubleAnimation(angle, angle + 360, TimeSpan.FromSeconds(1)) { RepeatBehavior = RepeatBehavior.Forever };
                    reloadRotation.BeginAnimation(RotateTransform.AngleProperty, spin);
                }
                activeNavigation = e.NavigationId;
                HideKeyboard();
                scrollThumb.Visibility = Visibility.Collapsed;
            };
            session.NavigationCompleted += (_, e) =>
            {
                if (activeNavigation == e.NavigationId)
                    FinishReloadAnimation();
                UpdateCaption();
            };
            session.ProcessFailed += (_, _) => StopReloadAnimation();
            session.HistoryChanged += (_, _) => UpdateCaption();
            session.SourceChanged += (_, _) => UpdateCaption();
            session.DocumentTitleChanged += (_, _) => UpdateCaption();

            using var resource = typeof(BrowserView).Assembly.GetManifestResourceStream("InfoKiosk.BrowserPage.js")!;
            using var reader = new StreamReader(resource);
            await session.AddScriptToExecuteOnDocumentCreatedAsync(reader.ReadToEnd());
            if (disposed)
                return;
            session.Navigate(uri.AbsoluteUri);
            reload.IsEnabled = true;
            scrollTimer.Start();
        }
        catch (Exception error)
        {
            if (!disposed)
                web.ShowStartupError(error);
        }
        finally
        {
            loading = false;
            PositionOverlays();
        }
    }

    private void FinishReloadAnimation()
    {
        activeNavigation = null;
        double angle = reloadRotation.Angle % 360;
        var finish = new DoubleAnimation(angle, 360, TimeSpan.FromSeconds((360 - angle) / 360))
        {
            FillBehavior = FillBehavior.Stop
        };
        reloadRotation.BeginAnimation(RotateTransform.AngleProperty, finish);
    }

    private void StopReloadAnimation()
    {
        activeNavigation = null;
        reloadRotation.BeginAnimation(RotateTransform.AngleProperty, null);
    }

    private void UpdateCaption()
    {
        if (core == null || disposed)
            return;
        SetCaption(core.DocumentTitle, SitePolicy.WebUri(core.Source) == null ? "" : core.Source);
        back.IsEnabled = core.CanGoBack;
        forward.IsEnabled = core.CanGoForward;
    }

    private void SetCaption(string title, string url)
    {
        bool hasTitle = !string.IsNullOrWhiteSpace(title);
        string name = hasTitle ? title : "Браузер";
        caption.Text = titleMode switch
        {
            "Адрес" when url.Length > 0 => url,
            "Название и адрес" when url.Length > 0 => $"{name}  ·  {url}",
            _ => name
        };
        caption.FontFamily = MenuPage.FontFamilies[hasTitle || caption.Text != name ? "RotondaC" : MenuPage.DefaultFontFamily];
        caption.ToolTip = caption.Text;
    }

    private sealed class CaptionViewport : Decorator
    {
        protected override Size MeasureOverride(Size availableSize)
        {
            Child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
            return new Size(0, Child.DesiredSize.Height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var text = (TextBlock)Child;
            double width = finalSize.Width;
            text.Foreground = width > 0 && text.DesiredSize.Width > width
                ? new LinearGradientBrush(((SolidColorBrush)KioskUi.VisitorInk).Color, Colors.White,
                    new Point(Math.Max(0, width - 48), 0), new Point(width, 0))
                    { MappingMode = BrushMappingMode.Absolute }
                : KioskUi.VisitorInk;
            text.Arrange(new Rect(0, 0, Math.Max(width, text.DesiredSize.Width), finalSize.Height));
            return finalSize;
        }
    }

    private void SetStatus(string message)
    {
        status.Text = message;
        status.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
    }

    private static VisitorButton BrowserButton(Image icon, Action click, string name)
    {
        var button = KioskUi.VisitorButton(icon, click, name);
        button.Width = 57;
        button.Height = 57;
        button.CornerRadius = new CornerRadius(28.5);
        return button;
    }

    private static Button SiteButton(Image icon, Action click, string name)
    {
        var button = BrowserButton(icon, click, name);
        button.Focusable = false;
        button.IsTabStop = false;
        button.Width = button.Height = 64;
        button.CornerRadius = new CornerRadius(32);
        button.Background = Brushes.Transparent;
        return button;
    }

    // The WPF WebView2 uses a child HWND. A non-activating popup can draw above it
    // while leaving keyboard focus in the web document, including inside frames.
    private Popup Overlay(UIElement child) => new()
    {
        PlacementTarget = this,
        Placement = PlacementMode.Relative,
        AllowsTransparency = true,
        Focusable = false,
        StaysOpen = true,
        Child = child
    };

    private void BrowserLayoutUpdated(object? sender, EventArgs e) => PositionOverlays();

    private void OwnerActivationChanged(object? sender, EventArgs e) => PositionOverlays();

    private void PositionOverlays()
    {
        bool visible = !disposed && !loading && core != null && web.Element.Visibility == Visibility.Visible && owner.IsActive &&
                       viewport.ActualHeight > 0 && viewport.ActualWidth > 0;
        if (visible)
        {
            double width = viewport.ActualWidth;
            double height = viewport.ActualHeight;
            var origin = viewport.TranslatePoint(new Point(), this);
            const double inset = 35;
            const double controlsHeight = 64 * 2 + 9;
            double controlsX = origin.X + Math.Max(0, width - 71);
            upPopup.HorizontalOffset = bottomControlsPopup.HorizontalOffset = controlsX;
            upPopup.VerticalOffset = origin.Y + Math.Min(inset, Math.Max(0, height - controlsHeight - 64 - inset));
            bottomControlsPopup.VerticalOffset = origin.Y + Math.Max(0, height - controlsHeight - inset);
            double sideInset = Math.Min(82, width / 5);
            const double keyboardAspect = TouchKeyboard.DesignWidth / TouchKeyboard.DesignHeight;
            keyboardPanel.Width = Math.Min(TouchKeyboard.DesignWidth, Math.Min(Math.Max(0, width - 2 * sideInset), height * 0.70 * keyboardAspect));
            keyboardPanel.Height = keyboardPanel.Width / keyboardAspect;
            keyboardPopup.HorizontalOffset = origin.X + (width - keyboardPanel.Width) / 2;
            keyboardPopup.VerticalOffset = origin.Y + Math.Max(0, height - keyboardPanel.Height);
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

    private Task<string> RunScript(string script) => web.RunScriptAsync(script);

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
        StopReloadAnimation();
        scrollTimer.Stop();
        upPopup.IsOpen = bottomControlsPopup.IsOpen = false;
        keyboardPopup.IsOpen = false;
        owner.Activated -= OwnerActivationChanged;
        owner.Deactivated -= OwnerActivationChanged;
        LayoutUpdated -= BrowserLayoutUpdated;
        web.Dispose();
    }
}
