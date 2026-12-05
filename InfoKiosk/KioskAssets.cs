using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace InfoKiosk;

internal sealed class KioskAssets
{
    private static readonly string[] Categories = { "Backgrounds", "Icons", "Logos" };
    private static readonly Regex ManagedName = new(@"\A[a-f0-9]{64}\.(png|jpg|gif|bmp|ico|img)\z");
    private readonly string root;
    private readonly HashSet<string> used = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> created = new();

    public KioskAssets(string root) => this.root = root;

    public static void ReadImages(KioskSettings settings, string root)
    {
        Transform(settings, (category, value) =>
        {
            if (!value.StartsWith("Assets/" + category + "/", StringComparison.Ordinal))
                return value; // Exported settings contain embedded images.
            string name = value.Substring(("Assets/" + category + "/").Length);
            if (!ManagedName.IsMatch(name))
                throw new InvalidDataException("Некорректный путь к изображению.");
            return Convert.ToBase64String(File.ReadAllBytes(Path.Combine(root, "Assets", category, name)));
        });
    }

    public void StoreImages(KioskSettings settings) => Transform(settings, Store);

    private static void Transform(KioskSettings settings, Func<string, string, string> convert)
    {
        if (!string.IsNullOrEmpty(settings.LogoImage))
            settings.LogoImage = convert("Logos", settings.LogoImage!);
        for (int i = 0; i < settings.Backgrounds.Count; i++)
            settings.Backgrounds[i] = convert("Backgrounds", settings.Backgrounds[i]);
        for (int i = 0; i < settings.SocialIcons.Count; i++)
            settings.SocialIcons[i] = convert("Icons", settings.SocialIcons[i]);
        foreach (var link in settings.Pages.SelectMany(page => page.Links).Concat(settings.Social))
            if (!string.IsNullOrEmpty(link.Icon))
                link.Icon = convert("Icons", link.Icon!);
    }

    private string Store(string category, string data)
    {
        byte[] bytes = Convert.FromBase64String(data);
        using var sha = SHA256.Create();
        string hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        string extension = bytes[0] switch
        {
            0x89 => "png", 0xff => "jpg", 0x47 => "gif", 0x42 => "bmp", 0 => "ico", _ => "img"
        };
        string relative = $"Assets/{category}/{hash}.{extension}";
        string path = Path.GetFullPath(Path.Combine(root, relative));
        if (used.Add(path) && !File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temporary, bytes);
                File.Move(temporary, path);
                created.Add(path);
            }
            finally { File.Delete(temporary); }
        }
        return relative;
    }

    public void Rollback()
    {
        foreach (string path in created)
            File.Delete(path);
    }

    public void RemoveUnused()
    {
        foreach (string category in Categories)
        {
            string directory = Path.Combine(root, "Assets", category);
            if (!Directory.Exists(directory))
                continue;
            foreach (string path in Directory.EnumerateFiles(directory))
                if (ManagedName.IsMatch(Path.GetFileName(path)) && !used.Contains(path))
                    File.Delete(path);
        }
    }
}
