using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace InfoKiosk;

internal sealed class KioskWebView : IDisposable
{
    private const string Blocked = "Переход на этот сайт запрещён настройками киоска.";
    private readonly SitePolicy policy;
    private readonly Action<string>? setStatus;
    private bool disposed;

    public WebView2 Element { get; } = new();
    public CoreWebView2? Core { get; private set; }

    public KioskWebView(KioskSettings settings, Action<string>? setStatus = null)
    {
        policy = new SitePolicy(settings);
        this.setStatus = setStatus;
    }

    public async Task<Uri?> PrepareAsync(string url)
    {
        var uri = SitePolicy.ConfiguredWebUri(url);
        if (uri == null || !policy.Allows(uri.AbsoluteUri))
        {
            setStatus?.Invoke(Blocked);
            return null;
        }

        setStatus?.Invoke("Запуск браузера…");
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
            return null;
        var options = environment.CreateCoreWebView2ControllerOptions();
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        options.ProfileName = "Visitor-" + process.Id;
        options.IsInPrivateModeEnabled = true;
        await Element.EnsureCoreWebView2Async(environment, options);
        if (disposed)
            return null;

        var core = Core = Element.CoreWebView2;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.Settings.AreDefaultScriptDialogsEnabled = false;
        core.Settings.AreHostObjectsAllowed = false;
        core.Settings.IsWebMessageEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        core.DownloadStarting += (_, e) => { e.Cancel = true; e.Handled = true; };
        core.NavigationStarting += (_, e) =>
        {
            e.Cancel = !policy.Allows(e.Uri);
            setStatus?.Invoke(e.Cancel ? Blocked : "");
        };
        core.FrameNavigationStarting += (_, e) =>
            e.Cancel = e.Uri != "about:blank" && e.Uri != "about:srcdoc" && !policy.Allows(e.Uri);
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            if (policy.Allows(e.Uri))
                core.Navigate(e.Uri);
            else
                setStatus?.Invoke("Всплывающее окно заблокировано настройками киоска.");
        };
        core.NavigationCompleted += (_, e) =>
        {
            if (e.IsSuccess)
                setStatus?.Invoke("");
            else if (e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
                setStatus?.Invoke($"Не удалось загрузить страницу ({e.WebErrorStatus}).");
        };
        core.ProcessFailed += (_, _) => setStatus?.Invoke("Сбой браузера. Откройте страницу снова из меню.");
        return uri;
    }

    public void ShowStartupError(Exception error)
    {
        Element.Visibility = Visibility.Hidden;
        if (error is WebView2RuntimeNotFoundException)
        {
            setStatus?.Invoke(BuildInfo.Flavor == "Legacy"
                ? "Для запуска браузера установите WebView2 Runtime 109."
                : "Для запуска браузера установите WebView2 Evergreen Runtime.");
            return;
        }
        setStatus?.Invoke($"Не удалось открыть страницу. {error.Message}");
    }

    public async Task<string> RunScriptAsync(string script)
    {
        if (Core == null)
            return "";
        try { return await Core.ExecuteScriptAsync(script); }
        catch (InvalidOperationException) { return ""; }
        catch (COMException) { return ""; }
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        Core = null;
        Element.Dispose();
    }
}
