using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;

namespace InfoKiosk;

internal sealed class MapView : Grid, IDisposable
{
    private readonly KioskWebView web;
    private readonly TextBlock status = KioskUi.Text("", 14);
    private readonly Window owner;
    private readonly Popup overlay;
    private readonly SemaphoreSlim inputQueue = new(1);
    private bool disposed;

    public MapView(Window owner, KioskSettings settings, Action close)
    {
        this.owner = owner;
        web = new KioskWebView(settings, SetStatus);
        Background = Brushes.White;
        Children.Add(web.Element);

        var footer = new StackPanel();
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(6) };
        AddControl(MapArrow(0), "Вверх", () => MoveMap(0, -1));
        AddControl(MapArrow(180), "Вниз", () => MoveMap(0, 1));
        AddControl(MapArrow(-90), "Влево", () => MoveMap(-1, 0));
        AddControl(MapArrow(90), "Вправо", () => MoveMap(1, 0));
        AddControl(KioskIcons.Cross(22, plus: true, fill: Brushes.White), "Приблизить", () => ZoomMap(-120));
        var minus = new Border { Width = 26, Height = 5, CornerRadius = new CornerRadius(2.5), Background = Brushes.White };
        AddControl(minus, "Отдалить", () => ZoomMap(120));
        AddControl(KioskIcons.Cross(26, fill: Brushes.White), "Закрыть карту", close);

        status.TextAlignment = TextAlignment.Center;
        status.TextWrapping = TextWrapping.Wrap;
        status.Foreground = KioskUi.BrowserGray;
        status.Background = KioskUi.BrowserSurface;
        status.HorizontalAlignment = HorizontalAlignment.Center;
        status.Visibility = Visibility.Collapsed;
        footer.Children.Add(status);
        footer.Children.Add(buttons);
        // WebView2 owns a child HWND, so a WPF sibling cannot cover the map.
        overlay = new Popup
        {
            PlacementTarget = this, Placement = PlacementMode.Relative,
            AllowsTransparency = true, StaysOpen = true, Focusable = false, Child = footer
        };
        SizeChanged += (_, _) =>
        {
            footer.MaxWidth = ActualWidth;
            UpdateOverlay(this, EventArgs.Empty);
        };
        footer.SizeChanged += (_, _) => UpdateOverlay(this, EventArgs.Empty);
        IsVisibleChanged += (_, _) => UpdateOverlay(this, EventArgs.Empty);
        owner.Activated += UpdateOverlay;
        owner.Deactivated += UpdateOverlay;

        void AddControl(FrameworkElement glyph, string label, Action action)
        {
            var button = KioskUi.VisitorButton(glyph, action, label);
            button.Width = button.Height = 60;
            button.CornerRadius = new CornerRadius(30);
            button.Background = KioskUi.BrowserGray;
            button.Margin = new Thickness(4);
            buttons.Children.Add(button);
        }
    }

    public async Task OpenAsync(string url)
    {
        try
        {
            var uri = await web.PrepareAsync(url);
            if (uri == null || web.Core is not { } core)
                return;
            core.Settings.IsZoomControlEnabled = false;
            core.Navigate(uri.AbsoluteUri);
        }
        catch (Exception error)
        {
            if (!disposed)
                web.ShowStartupError(error);
        }
    }

    private static Image MapArrow(double angle)
    {
        var arrow = KioskUi.VisitorIcon("BrowserUp", 60, 60);
        arrow.RenderTransformOrigin = new Point(0.5, 0.5);
        arrow.RenderTransform = new RotateTransform(angle);
        return arrow;
    }

    private void SetStatus(string message)
    {
        status.Text = message;
        status.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void UpdateOverlay(object? sender, EventArgs e)
    {
        var footer = (FrameworkElement)overlay.Child;
        overlay.HorizontalOffset = Math.Max(0, (ActualWidth - footer.ActualWidth) / 2);
        overlay.VerticalOffset = Math.Max(0, ActualHeight - footer.ActualHeight);
        overlay.IsOpen = !disposed && IsVisible && owner.IsActive && ActualWidth > 0 && ActualHeight > 0;
    }

    private void MoveMap(int horizontal, int vertical) => _ = SendGesture(async (core, x, y) =>
    {
        // Drag the map in the opposite direction to move the visible area.
        double dx = -horizontal * Math.Min(145, web.Element.ActualWidth / 5);
        double dy = -vertical * Math.Min(145, web.Element.ActualHeight / 4);
        await MouseEvent(core, "mouseMoved", x, y);
        await MouseEvent(core, "mousePressed", x, y, ",\"button\":\"left\",\"buttons\":1,\"clickCount\":1");
        try
        {
            const int steps = 6;
            for (int step = 1; step <= steps && !disposed; step++)
                await MouseEvent(core, "mouseMoved", x + dx * step / steps, y + dy * step / steps, ",\"buttons\":1");
        }
        finally
        {
            if (!disposed)
                await MouseEvent(core, "mouseReleased", x + dx, y + dy, ",\"button\":\"left\",\"clickCount\":1");
        }
    });

    private void ZoomMap(int delta) => _ = SendGesture((core, x, y) =>
        MouseEvent(core, "mouseWheel", x, y, FormattableString.Invariant($",\"deltaX\":0,\"deltaY\":{delta}")));

    private async Task SendGesture(Func<CoreWebView2, double, double, Task> gesture)
    {
        await inputQueue.WaitAsync();
        try
        {
            if (disposed || web.Core is not { } core)
                return;
            // The map services can leave an organisation card on the left side.
            await gesture(core, web.Element.ActualWidth * 0.66, web.Element.ActualHeight / 2);
        }
        catch (InvalidOperationException) { }
        catch (COMException) { }
        finally
        {
            inputQueue.Release();
        }
    }

    private static Task MouseEvent(CoreWebView2 core, string type, double x, double y, string fields = "")
    {
        var parameters = string.Format(CultureInfo.InvariantCulture,
            "{{\"type\":\"{0}\",\"x\":{1},\"y\":{2}{3}}}", type, x, y, fields);
        return core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", parameters);
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        owner.Activated -= UpdateOverlay;
        owner.Deactivated -= UpdateOverlay;
        overlay.IsOpen = false;
        web.Dispose();
    }
}
