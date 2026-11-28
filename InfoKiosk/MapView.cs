using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;

namespace InfoKiosk;

internal sealed class MapView : Grid, IDisposable
{
    private readonly KioskWebView web;
    private readonly TextBlock status = KioskUi.Text("", 14);
    private readonly List<Button> mapControls = new();
    private readonly SemaphoreSlim inputQueue = new(1);
    private bool disposed;

    public MapView(KioskSettings settings, Action close)
    {
        web = new KioskWebView(settings, SetStatus);
        Background = Brushes.White;
        RowDefinitions.Add(new RowDefinition());
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Children.Add(web.Element);

        var footer = new StackPanel { Background = KioskUi.BrowserSurface };
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(6) };
        AddControl(MapArrow(true, 90), "Вверх", () => MoveMap(0, -1));
        AddControl(MapArrow(true, -90), "Вниз", () => MoveMap(0, 1));
        AddControl(MapArrow(true), "Влево", () => MoveMap(-1, 0));
        AddControl(MapArrow(false), "Вправо", () => MoveMap(1, 0));
        AddControl(KioskIcons.Cross(22, plus: true), "Приблизить", () => ZoomMap(-120));
        var minus = new Border { Width = 26, Height = 5, CornerRadius = new CornerRadius(2.5) };
        minus.SetResourceReference(Border.BackgroundProperty, "Accent");
        AddControl(minus, "Отдалить", () => ZoomMap(120));
        buttons.Children.Add(CreateButton(KioskIcons.Cross(26), close, "Закрыть карту"));

        status.TextAlignment = TextAlignment.Center;
        status.TextWrapping = TextWrapping.Wrap;
        status.Foreground = KioskUi.BrowserGray;
        status.Visibility = Visibility.Collapsed;
        footer.Children.Add(status);
        footer.Children.Add(buttons);
        SetRow(footer, 1);
        Children.Add(footer);

        void AddControl(FrameworkElement glyph, string label, Action action)
        {
            var button = CreateButton(glyph, action, label);
            button.IsEnabled = false;
            mapControls.Add(button);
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
            core.NavigationStarting += (_, e) =>
            {
                if (!e.Cancel)
                    EnableControls(false);
            };
            core.NavigationCompleted += (_, e) =>
            {
                if (e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
                    EnableControls(e.IsSuccess);
            };
            core.ProcessFailed += (_, _) => EnableControls(false);
            core.Navigate(uri.AbsoluteUri);
        }
        catch (Exception error)
        {
            if (!disposed)
                web.ShowStartupError(error);
        }
    }

    private static FrameworkElement MapArrow(bool back, double angle = 0)
    {
        var arrow = KioskUi.NavigationArrow(back, useAccent: true);
        arrow.RenderTransformOrigin = new Point(0.5, 0.5);
        // Offset toward the tip before rotating to keep the chevron optically centered.
        var transform = new TransformGroup();
        transform.Children.Add(new TranslateTransform(back ? -2 : 2, 0));
        transform.Children.Add(new RotateTransform(angle));
        arrow.RenderTransform = transform;
        return arrow;
    }

    private static VisitorButton CreateButton(FrameworkElement glyph, Action action, string label)
    {
        var button = KioskUi.VisitorButton(glyph, action, label);
        button.Width = button.Height = 60;
        button.CornerRadius = new CornerRadius(30);
        button.Margin = new Thickness(4);
        return button;
    }

    private void SetStatus(string message)
    {
        status.Text = message;
        status.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void EnableControls(bool enabled)
    {
        foreach (var button in mapControls)
            button.IsEnabled = enabled;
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
            if (web.Core is not { } core || !mapControls[0].IsEnabled)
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
        web.Dispose();
    }
}
