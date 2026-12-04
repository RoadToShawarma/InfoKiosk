using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using Microsoft.Win32;

namespace InfoKiosk;

public sealed class KioskSettings
{
    public int FormatVersion { get; set; } = 1;
    public bool AutoStart { get; set; }
    public string? AdminPasswordHash { get; set; }
    public bool AllowOnlyListed { get; set; }
    public bool IncludeLinkSites { get; set; } = true;
    public string AllowList { get; set; } = "";
    public string BlockList { get; set; } = "";
    public string Theme { get; set; } = ConiferTheme;
    public string BrowserTitle { get; set; } = "Название и адрес";
    public bool ShowSocial { get; set; }
    public bool ShowMap { get; set; }
    public string MapService { get; set; } = "Яндекс Карты";
    public string MapUrl { get; set; } = "";
    public ObservableCollection<MenuPage> Pages { get; set; } = new() { new MenuPage() };
    public ObservableCollection<KioskLink> Social { get; set; } = new();

    public const string ConiferTheme = "Хвойная";
    public const string BlueTheme = "Синяя";
    public static readonly string[] Themes = { ConiferTheme, "Светлая", "Ночная", BlueTheme };
    public static readonly string[] TitleModes = { "Название", "Название и адрес", "Адрес" };
    public static readonly string[] MapServices = { "Яндекс Карты", "2ГИС" };

    internal bool UsesVisitorAccent => Theme is ConiferTheme or BlueTheme or "Светлая";

    public void Validate()
    {
        if (FormatVersion != 1)
            throw new InvalidDataException("Эта версия формата настроек не поддерживается.");
        if (!Themes.Contains(Theme) || !TitleModes.Contains(BrowserTitle) || !MapServices.Contains(MapService))
            throw new InvalidDataException("Проверьте тему, режим заголовка и сервис карт.");
        if (!AdminPassword.IsValid(AdminPasswordHash))
            throw new InvalidDataException("Данные пароля администратора повреждены.");
        if (Pages == null || Pages.Count == 0 || Social == null)
            throw new InvalidDataException("Нужна хотя бы одна страница меню и список соцсетей.");
        if (ShowMap || !string.IsNullOrWhiteSpace(MapUrl))
        {
            var map = SitePolicy.ConfiguredWebUri(MapUrl);
            var domains = MapService == "2ГИС" ? new[] { "2gis.ru", "2gis.com" } : new[] { "yandex.ru", "yandex.com", "ya.ru", "yandex.com.tr" };
            if (map == null || !domains.Any(domain => SitePolicy.Matches(map.IdnHost, domain)))
                throw new InvalidDataException($"Введите действительную ссылку сервиса «{MapService}».");
        }
        foreach (var page in Pages)
        {
            if (page == null || string.IsNullOrWhiteSpace(page.Title) || page.Links == null ||
                !MenuPage.FontStyles.Contains(page.FontStyle) || page.FontSize < 14 || page.FontSize > 42 ||
                double.IsNaN(page.FontSize))
                throw new InvalidDataException("Укажите название страницы, начертание и размер шрифта от 14 до 42.");
            ValidateImage(page.BackgroundImage);
            ValidateLinks(page.Links);
        }
        ValidateLinks(Social);
        _ = new SitePolicy(this);
    }

    private static void ValidateLinks(ObservableCollection<KioskLink> links)
    {
        foreach (var link in links)
        {
            if (link == null || string.IsNullOrWhiteSpace(link.Title) || SitePolicy.ConfiguredWebUri(link.Url) == null)
                throw new InvalidDataException("Для каждой кнопки и соцсети укажите название и адрес сайта, например example.org.");
            ValidateImage(link.Icon);
            if (link.BuiltInIcon != null && !KioskIcons.Presets.Any(icon => icon.Id == link.BuiltInIcon))
                throw new InvalidDataException("Выберите значок из предложенных.");
        }
    }

    private static void ValidateImage(string? image)
    {
        if (!string.IsNullOrEmpty(image) && KioskUi.DecodeImage(image) == null)
            throw new InvalidDataException("Одно из изображений повреждено или имеет неподдерживаемый формат.");
    }
}

public sealed class MenuPage : INotifyPropertyChanged
{
    private string title = "Главная";
    public event PropertyChangedEventHandler? PropertyChanged;

    public string Title
    {
        get => title;
        set
        {
            title = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Title)));
        }
    }
    public bool ShowBackground { get; set; } = true;
    public string? BackgroundImage { get; set; }
    public double FontSize { get; set; } = 24;
    public string FontStyle { get; set; } = "Полужирный";
    public ObservableCollection<KioskLink> Links { get; set; } = new();

    public static readonly string[] FontStyles = { "Обычный", "Полужирный", "Курсив", "Полужирный курсив" };
}

public sealed class KioskLink : INotifyPropertyChanged
{
    private string title = "Новая ссылка";
    public event PropertyChangedEventHandler? PropertyChanged;

    public string Title
    {
        get => title;
        set
        {
            title = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Title)));
        }
    }
    public string Url { get; set; } = "";
    public string? Icon { get; set; }
    public string? BuiltInIcon { get; set; }
}

internal sealed class SitePolicy
{
    private readonly bool whitelist;
    private readonly string[] allowed;
    private readonly string[] blocked;

    public SitePolicy(KioskSettings settings)
    {
        whitelist = settings.AllowOnlyListed;
        allowed = ReadHosts(settings.AllowList);
        if (whitelist && settings.IncludeLinkSites)
        {
            var sites = settings.Pages.SelectMany(page => page.Links).Concat(settings.Social)
                .Select(link => ConfiguredWebUri(link.Url)?.IdnHost.TrimEnd('.'))
                .OfType<string>();
            allowed = allowed.Union(sites, StringComparer.OrdinalIgnoreCase).ToArray();
        }
        blocked = ReadHosts(settings.BlockList);
    }

    public bool Allows(string? url)
    {
        var uri = WebUri(url);
        if (uri == null)
            return false;
        string host = uri.IdnHost.TrimEnd('.');
        return !blocked.Any(domain => Matches(host, domain)) &&
               (!whitelist || allowed.Any(domain => Matches(host, domain)));
    }

    public static Uri? WebUri(string? url) =>
        Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
        uri.Host.Length > 0 && uri.UserInfo.Length == 0 ? uri : null;

    public static Uri? ConfiguredWebUri(string? url)
    {
        var address = url?.Trim();
        if (address == null || address.Length == 0)
            return null;
        if (WebUri(address) is { } explicitUri)
            return explicitUri;

        int endOfAuthority = address.IndexOfAny(new[] { '/', '?', '#' });
        string authority = endOfAuthority < 0 ? address : address.Substring(0, endOfAuthority);
        if (authority.Length == 0 || authority.EndsWith(":", StringComparison.Ordinal) || authority.Contains("\\"))
            return null;

        var uri = WebUri("https://" + address);
        return uri != null && uri.HostNameType != UriHostNameType.Basic ? uri : null;
    }

    public static bool Matches(string host, string domain) =>
        host.TrimEnd('.').Equals(domain, StringComparison.OrdinalIgnoreCase) ||
        host.TrimEnd('.').EndsWith("." + domain, StringComparison.OrdinalIgnoreCase);

    private static string[] ReadHosts(string? list) =>
        (list ?? "").Split(new[] { '\r', '\n', ' ', '\t', ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(entry =>
            {
                var uri = WebUri(entry.Contains("://") ? entry : "https://" + entry.TrimStart('.'));
                if (uri == null || uri.HostNameType == UriHostNameType.Basic || uri.Host.Contains("*"))
                    throw new InvalidDataException($"Некорректный сайт в списке — {entry}");
                return uri.IdnHost.TrimEnd('.');
            }).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
}

internal static class SettingsStore
{
    public static readonly string DataDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InfoKiosk");

    private static readonly string SettingsPath = Path.Combine(DataDirectory, "settings.json");
    private static readonly DataContractJsonSerializer Serializer = new(typeof(KioskSettings));
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static KioskSettings Load() => File.Exists(SettingsPath) ? Read(SettingsPath) : new KioskSettings();

    public static KioskSettings Read(string path)
    {
        using var stream = File.OpenRead(path);
        var settings = (KioskSettings?)Serializer.ReadObject(stream)
            ?? throw new InvalidDataException("Файл настроек пуст.");
        settings.Validate();
        return settings;
    }

    public static KioskSettings Copy(KioskSettings settings)
    {
        using var stream = new MemoryStream();
        Serializer.WriteObject(stream, settings);
        stream.Position = 0;
        return (KioskSettings)Serializer.ReadObject(stream)!;
    }

    public static void Save(KioskSettings settings)
    {
        settings.Validate();
        Directory.CreateDirectory(DataDirectory);
        using var registry = Registry.CurrentUser.CreateSubKey(RunKey);
        var previousValue = registry.GetValue("InfoKiosk");
        var previousKind = previousValue == null ? RegistryValueKind.String : registry.GetValueKind("InfoKiosk");
        if (settings.AutoStart)
        {
            using var process = Process.GetCurrentProcess();
            registry.SetValue("InfoKiosk", "\"" + process.MainModule!.FileName + "\"");
        }
        else
        {
            registry.DeleteValue("InfoKiosk", false);
        }

        try
        {
            Write(settings, SettingsPath);
        }
        catch
        {
            if (previousValue == null)
                registry.DeleteValue("InfoKiosk", false);
            else
                registry.SetValue("InfoKiosk", previousValue, previousKind);
            throw;
        }
    }

    public static void Write(KioskSettings settings, string path)
    {
        settings.MapUrl = WithWebScheme(settings.MapUrl);
        foreach (var link in settings.Pages.SelectMany(page => page.Links).Concat(settings.Social))
            link.Url = WithWebScheme(link.Url);

        var destination = Path.GetFullPath(path);
        var temporary = Path.Combine(Path.GetDirectoryName(destination)!, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = File.Create(temporary))
                Serializer.WriteObject(stream, settings);

            if (File.Exists(destination))
                File.Replace(temporary, destination, null);
            else
                File.Move(temporary, destination);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    private static string WithWebScheme(string url) =>
        SitePolicy.WebUri(url) == null && SitePolicy.ConfiguredWebUri(url) != null
            ? "https://" + url.Trim()
            : url;
}
