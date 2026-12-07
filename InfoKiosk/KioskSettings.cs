using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using Microsoft.Win32;

namespace InfoKiosk;

public sealed class KioskSettings
{
    public int FormatVersion { get; set; } = 2;
    public bool AutoStart { get; set; }
    public string? AdminPasswordHash { get; set; }
    public bool AllowOnlyListed { get; set; }
    public bool IncludeLinkSites { get; set; } = true;
    public string AllowList { get; set; } = "";
    public string BlockList { get; set; } = "";
    public string Theme { get; set; } = BlueTheme;
    public string BrowserTitle { get; set; } = "Название";
    public bool ShowSocial { get; set; }
    public bool ShowLogo { get; set; }
    public bool ShowLogoBackground { get; set; }
    public double LogoScale { get; set; } = 100;
    public string? LogoImage { get; set; }
    public bool ShowBackground { get; set; } = true;
    public string BackgroundMode { get; set; } = "Заполнение";
    public ObservableCollection<string> Backgrounds { get; set; } = new();
    public ObservableCollection<string> SocialIcons { get; set; } = new();
    // Built-in backgrounds use 0, -1, ...; saved user backgrounds keep their one-based indices.
    internal const int BuiltInBackgroundCount = 2;
    public int BackgroundIndex { get; set; }
    public bool ShowMap { get; set; }
    public string? MapService => DetectMapService(MapUrl);
    public string MapUrl { get; set; } = "";
    public ObservableCollection<MenuPage> Pages { get; set; } = new() { new MenuPage() };
    public ObservableCollection<KioskLink> Social { get; set; } = new();

    public const string ConiferTheme = "Хвойная";
    public const string BlueTheme = "Синяя";
    public static readonly string[] Themes = { BlueTheme, "Светлая", ConiferTheme, "Ночная" };
    public static readonly string[] TitleModes = { "Название", "Адрес", "Название и адрес" };
    private static string? DetectMapService(string url)
    {
        if (SitePolicy.ConfiguredWebUri(url) is not { } uri)
            return null;
        var host = uri.IdnHost.TrimEnd('.');
        var path = uri.AbsolutePath.Trim('/');
        var segments = path.Split('/');
        bool Domain(string domain) => host == domain || host == "www." + domain;
        bool MapsPath() => segments[0].Equals("maps", StringComparison.OrdinalIgnoreCase);
        bool ShortLink(string domain) => host == domain && path.Length > 0;
        bool hasMapObject = segments.Take(segments.Length - 1).Any(segment =>
            segment is "firm" or "geo" or "search" or "route" or "directions");
        if (((Domain("2gis.ru") || Domain("2gis.com") || Domain("2gis.kz")) && hasMapObject) ||
            ShortLink("2gis.link") || ShortLink("go.2gis.com"))
            return "2ГИС";
        if ((MapsPath() && (Domain("yandex.ru") || Domain("yandex.com") || Domain("ya.ru") ||
                Domain("yandex.com.tr") || Domain("yandex.kz"))) ||
            (host == "yandex.ru" && segments.Length >= 3 && segments[0] == "navi" && segments[1] == "org"))
            return "Яндекс Карты";
        if (ShortLink("maps.app.goo.gl") || host == "goo.gl" && MapsPath() && segments.Length > 1 ||
            new[] { "google.com", "google.ru", "google.kz", "google.co.uk" }.Any(domain =>
                Domain(domain) && MapsPath() || host == "maps." + domain))
            return "Google Карты";
        return null;
    }

    internal bool UsesVisitorAccent => Theme is ConiferTheme or BlueTheme or "Светлая";

    public void Validate()
    {
        if (FormatVersion != 2)
            throw new InvalidDataException("Эта версия формата настроек не поддерживается.");
        if (!Themes.Contains(Theme) || !TitleModes.Contains(BrowserTitle))
            throw new InvalidDataException("Проверьте тему и режим заголовка.");
        if (!AdminPassword.IsValid(AdminPasswordHash))
            throw new InvalidDataException("Данные пароля администратора повреждены.");
        if (Pages == null || Pages.Count == 0 || Social == null)
            throw new InvalidDataException("Нужна хотя бы одна страница меню и список соцсетей.");
        if (ShowMap && MapService == null)
            throw new InvalidDataException("Введите ссылку на организацию в 2ГИС, Яндекс Картах или Google Картах.");
        if (!(LogoScale >= 25 && LogoScale <= 250))
            throw new InvalidDataException("Укажите масштаб логотипа от 25 до 250 %.");
        ValidateImage(LogoImage);
        foreach (var icon in SocialIcons)
        {
            if (string.IsNullOrEmpty(icon))
                throw new InvalidDataException("Изображение значка отсутствует.");
            ValidateImage(icon);
        }
        if (Backgrounds == null || BackgroundIndex <= -BuiltInBackgroundCount || BackgroundIndex > Backgrounds.Count ||
            !MenuPage.BackgroundModes.Contains(BackgroundMode))
            throw new InvalidDataException("Проверьте выбранное изображение и режим отображения фона.");
        foreach (var image in Backgrounds)
        {
            if (string.IsNullOrEmpty(image))
                throw new InvalidDataException("Изображение фона отсутствует.");
            ValidateImage(image);
        }
        foreach (var page in Pages)
        {
            if (page == null || page.Links == null || string.IsNullOrWhiteSpace(page.FontFamily) ||
                page.FontColor == null || !MenuPage.FontColors.ContainsKey(page.FontColor) ||
                !MenuPage.FontStyles.Contains(page.FontStyle) || page.FontSize < 14 || page.FontSize > 42 ||
                double.IsNaN(page.FontSize))
                throw new InvalidDataException("Проверьте шрифт, цвет и размер текста кнопок (от 14 до 42).");
            if (!(page.ButtonWidthPercent >= 50 && page.ButtonWidthPercent <= 200))
                throw new InvalidDataException("Укажите ширину кнопок от 50 до 200 %.");
            if (!(page.MenuScalePercent >= 50 && page.MenuScalePercent <= 200))
                throw new InvalidDataException("Укажите масштаб меню от 50 до 200 %.");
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
            if (!(link.IconScale >= 25 && link.IconScale <= 250))
                throw new InvalidDataException("Укажите масштаб значка от 25 до 250 %.");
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
    public string BackgroundMode { get; set; } = "Заполнение";
    public static readonly string[] BackgroundModes = { "Заполнение", "По размеру", "Растянуть", "Замостить" };
    public const string DefaultFontFamily = "Comfortaa";
    public string FontFamily { get; set; } = DefaultFontFamily;
    internal static readonly System.Collections.Generic.Dictionary<string, System.Windows.Media.FontFamily> FontFamilies = new()
    {
        ["Golos Text"] = BundledFont("Golos Text"),
        ["Calibri"] = new("Calibri"),
        ["Inter"] = BundledFont("Inter"),
        ["Arial"] = new("Arial"),
        [DefaultFontFamily] = BundledFont("Comfortaa"),
        ["RotondaC"] = BundledFont("RotondaC")
    };

    private static System.Windows.Media.FontFamily BundledFont(string family) =>
        new(new Uri("pack://application:,,,/"), $"./InfoKiosk;component/Fonts/#{family}");

    public string FontColor { get; set; } = ThemeFontColor;
    public const string ThemeFontColor = "Цвет темы";
    public static readonly System.Collections.Generic.Dictionary<string, System.Windows.Media.Brush?> FontColors = new()
    {
        [ThemeFontColor] = null,
        ["Чёрный"] = KioskUi.BrushFrom("#0f0f0f"),
        ["Тёмно-синий"] = KioskUi.BrushFrom("#222b41"),
        ["Хвойный"] = KioskUi.BrushFrom("#193d44"),
        ["Зелёный"] = KioskUi.BrushFrom("#226634"),
        ["Синий"] = KioskUi.VisitorBlue,
        ["Красный"] = KioskUi.BrushFrom("#7e1313"),
        ["Коричневый"] = KioskUi.BrushFrom("#3e322c"),
        ["Белый"] = System.Windows.Media.Brushes.White
    };
    public double FontSize { get; set; } = 24;
    public double ButtonWidthPercent { get; set; } = 100;
    public double MenuScalePercent { get; set; } = 100;
    public bool Underline { get; set; }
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
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SingleLineTitle)));
        }
    }
    public string SingleLineTitle => Title.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
    public string Url { get; set; } = "";
    public string? Icon { get; set; }
    public double IconScale { get; set; } = 100;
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

    internal static readonly string ProgramDirectory = GetProgramDirectory();
    private static readonly string SettingsPath = Path.Combine(ProgramDirectory, "settings.json");
    private static readonly DataContractJsonSerializer Serializer = new(typeof(KioskSettings));
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private static string GetProgramDirectory()
    {
        var directory = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
        return directory.Name.Equals("Data", StringComparison.OrdinalIgnoreCase) && directory.Parent != null &&
            File.Exists(Path.Combine(directory.Parent.FullName, "InfoKiosk.exe"))
            ? directory.Parent.FullName : directory.FullName;
    }

    public static KioskSettings Load()
    {
        if (File.Exists(SettingsPath))
            return Read(SettingsPath, loadingInstalledSettings: true);
        var oldPath = Path.Combine(DataDirectory, "settings.json");
        return File.Exists(oldPath) ? Read(oldPath, loadingInstalledSettings: true) : new KioskSettings();
    }

    public static KioskSettings Read(string path, bool loadingInstalledSettings = false)
    {
        using var stream = File.OpenRead(path);
        var settings = (KioskSettings?)Serializer.ReadObject(stream)
            ?? throw new InvalidDataException("Файл настроек пуст.");
        if (settings.FormatVersion == 1 && settings.Pages?.FirstOrDefault() is { } first)
        {
            settings.ShowBackground = first.ShowBackground;
            settings.BackgroundMode = first.BackgroundMode;
            settings.Backgrounds = new ObservableCollection<string>(
                settings.Pages.Select(page => page.BackgroundImage).OfType<string>().Where(image => image.Length > 0).Distinct());
            settings.BackgroundIndex = string.IsNullOrEmpty(first.BackgroundImage) ? 0 : 1;
            foreach (var page in settings.Pages)
                page.BackgroundImage = null;
            settings.FormatVersion = 2;
        }
        if (settings.FormatVersion == 2)
        {
            settings.SocialIcons ??= new ObservableCollection<string>();
            KioskAssets.ReadImages(settings, Path.GetDirectoryName(Path.GetFullPath(path))!);
            foreach (var icon in settings.Social.Select(link => link.Icon).OfType<string>())
                if (!string.IsNullOrEmpty(icon) && !settings.SocialIcons.Contains(icon))
                    settings.SocialIcons.Add(icon);
        }
        // Older versions accepted non-map URLs. Keep the menu available for correction.
        if (loadingInstalledSettings && settings.MapService == null)
            settings.ShowMap = false;
        settings.Validate();
        foreach (var page in settings.Pages!)
            if (!MenuPage.FontFamilies.ContainsKey(page.FontFamily))
                page.FontFamily = MenuPage.DefaultFontFamily;
        return settings;
    }

    public static byte[] Fingerprint(KioskSettings settings)
    {
        using var hash = SHA256.Create();
        using var stream = new CryptoStream(Stream.Null, hash, CryptoStreamMode.Write);
        Serializer.WriteObject(stream, settings);
        stream.FlushFinalBlock();
        return hash.Hash!;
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
        using var mutex = new System.Threading.Mutex(false, "InfoKiosk.PortableSettings");
        try { mutex.WaitOne(); }
        catch (System.Threading.AbandonedMutexException) { }
        try { SaveLocked(settings); }
        finally { mutex.ReleaseMutex(); }
    }

    private static void SaveLocked(KioskSettings settings)
    {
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

        var assets = new KioskAssets(ProgramDirectory);
        try
        {
            NormalizeUrls(settings);
            var stored = Copy(settings);
            assets.StoreImages(stored);
            WriteFile(stored, SettingsPath);
        }
        catch
        {
            assets.Rollback();
            if (previousValue == null)
                registry.DeleteValue("InfoKiosk", false);
            else
                registry.SetValue("InfoKiosk", previousValue, previousKind);
            throw;
        }
        assets.RemoveUnused();
    }

    public static void Export(KioskSettings settings, string path)
    {
        if (string.Equals(Path.GetFullPath(path), SettingsPath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Для экспорта выберите файл, отличающийся от рабочих настроек киоска.");
        WriteFile(settings, path);
    }

    private static void WriteFile(KioskSettings settings, string path)
    {
        NormalizeUrls(settings);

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

    private static void NormalizeUrls(KioskSettings settings)
    {
        settings.MapUrl = WithWebScheme(settings.MapUrl);
        foreach (var link in settings.Pages.SelectMany(page => page.Links).Concat(settings.Social))
            link.Url = WithWebScheme(link.Url);
    }

    private static string WithWebScheme(string url) =>
        SitePolicy.WebUri(url) == null && SitePolicy.ConfiguredWebUri(url) != null
            ? "https://" + url.Trim()
            : url;
}
