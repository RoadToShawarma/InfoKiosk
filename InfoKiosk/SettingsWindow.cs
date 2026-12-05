using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using Microsoft.Win32;

namespace InfoKiosk;

internal sealed class SettingsWindow : AdministrationWindow
{
    private readonly ScrollViewer scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly Action<string> previewTheme;

    public SettingsWindow(Window owner, KioskSettings current, Action<string> previewTheme) : base(owner, current, "Параметры")
    {
        this.previewTheme = previewTheme;
        SetResourceReference(ForegroundProperty, "Ink");
        KioskUi.UseSettingsControls(this);
        Layout.Children.Add(scroll);
        BuildForm();
    }

    private void BuildForm()
    {
        var sections = new StackPanel();
        scroll.Content = sections;
        StackPanel Section(string title)
        {
            var group = new StackPanel();
            group.Children.Add(KioskUi.Text(title, 20));
            var card = KioskUi.Panel(group, new Thickness(18, 12, 18, 14));
            card.CornerRadius = new CornerRadius(16);
            card.Margin = new Thickness(0, 0, 6, 8);
            sections.Children.Add(card);
            return group;
        }
        var general = Section("Общие");
        general.Children.Add(Check("Запускать при входе в Windows", draft, nameof(draft.AutoStart)));
        general.Children.Add(ThemePicker());
        general.Children.Add(PasswordEditor());
        var browser = Section("Браузер");
        browser.Children.Add(Field("Выводить в заголовке браузера:", BrowserTitlePicker()));
        var restrict = Check("Разрешать переходы только на сайты из белого списка", draft, nameof(draft.AllowOnlyListed));
        browser.Children.Add(restrict);
        var include = Check("Добавить в белый список сайты из созданных ссылок", draft, nameof(draft.IncludeLinkSites));
        include.SetBinding(IsEnabledProperty, new Binding("IsChecked") { Source = restrict });
        browser.Children.Add(include);
        browser.Children.Add(Field("Белый список · по одному домену на строку", Input(draft, nameof(draft.AllowList), true)));
        browser.Children.Add(Field("Чёрный список · по одному домену на строку", Input(draft, nameof(draft.BlockList), true)));
        browser.Children.Add(new TextBlock
        {
            Text = "Домен включает свои поддомены. Чёрный список имеет приоритет. Проверяются переходы и адреса вложенных страниц.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0)
        });
        var files = Section("Управление настройками");
        files.Children.Add(new WrapPanel
        {
            Margin = new Thickness(0, 8, 0, 0),
            Children =
            {
                KioskUi.Button("Импорт настроек", Import),
                KioskUi.Button("Экспорт настроек", Export),
                KioskUi.Button("Сбросить до заводских настроек", Reset)
            }
        });
    }

    private FrameworkElement BrowserTitlePicker()
    {
        var row = new WrapPanel();
        foreach (var mode in KioskSettings.TitleModes)
        {
            string label = mode switch { "Название" => "Только название", "Адрес" => "Только адрес", _ => mode };
            var option = new RadioButton { Content = label, IsChecked = draft.BrowserTitle == mode };
            option.Checked += (_, _) => draft.BrowserTitle = mode;
            row.Children.Add(option);
        }
        return row;
    }

    private FrameworkElement ThemePicker()
    {
        var row = new WrapPanel();
        static string Name(string theme) => theme switch
        {
            KioskSettings.ConiferTheme => "Хвойная (тёмная)",
            "Светлая" => "Хвойная (светлая)",
            _ => theme
        };
        static string Caption(string theme) => $"Цветовая схема: {Name(theme)}";
        var selected = KioskUi.Text(Caption(draft.Theme));
        selected.Margin = new Thickness(0, 0, 0, 4);
        foreach (var theme in KioskSettings.Themes)
        {
            var colors = KioskUi.ThemeColors(theme);
            var button = KioskUi.Button("", label: Name(theme));
            button.Width = button.Height = 44;
            button.MinHeight = 0;
            button.Padding = new Thickness(0);
            button.Background = KioskUi.BrushFrom(theme switch
            {
                KioskSettings.ConiferTheme => "#164E38",
                "Светлая" => "#FFFFFF",
                "Ночная" => "#222B41",
                _ => colors[5]
            });
            button.Foreground = theme == "Светлая" ? KioskUi.BrushFrom(colors[5]) : System.Windows.Media.Brushes.White;
            button.Content = theme == draft.Theme ? KioskIcons.CommandGlyph("Apply", 22) : null;
            button.Click += (_, _) =>
            {
                draft.Theme = theme;
                previewTheme(theme);
                foreach (Button choice in row.Children)
                    choice.Content = choice == button ? KioskIcons.CommandGlyph("Apply", 22) : null;
                selected.Text = Caption(theme);
            };
            row.Children.Add(button);
        }
        return new StackPanel { Margin = new Thickness(0, 6, 0, 3), Children = { selected, row } };
    }

    private void Import() => Attempt(() =>
    {
        var dialog = new OpenFileDialog { Filter = "Настройки инфокиоска|*.json" };
        if (dialog.ShowDialog(this) != true)
            return;
        var imported = SettingsStore.Read(dialog.FileName);
        imported.AdminPasswordHash = draft.AdminPasswordHash;
        draft = imported;
        previewTheme(draft.Theme);
        BuildForm();
        status.Text = "Настройки загружены. Нажмите «Сохранить», чтобы применить.";
    });

    private void Export() => Attempt(() =>
    {
        draft.Validate();
        var dialog = new SaveFileDialog
        {
            Filter = "Настройки инфокиоска|*.json", DefaultExt = ".json", FileName = "infokiosk.json"
        };
        if (dialog.ShowDialog(this) != true)
            return;
        var exported = SettingsStore.Copy(draft);
        exported.AdminPasswordHash = null;
        SettingsStore.Write(exported, dialog.FileName);
        status.Text = "Настройки и изображения экспортированы.";
    });

    private FrameworkElement PasswordEditor()
    {
        var summary = KioskUi.Text("", 14, "Muted");
        var change = KioskUi.Button("Установить пароль");
        var remove = KioskUi.Button("Убрать пароль");
        change.Click += (_, _) => Attempt(() =>
        {
            var dialog = new PasswordDialog(this, "Пароль администратора", password =>
            {
                draft.AdminPasswordHash = AdminPassword.Create(password);
                return null;
            }, repeatPassword: true);
            if (dialog.ShowDialog() == true)
            {
                Refresh();
                status.Text = "Нажмите «Сохранить», чтобы применить пароль.";
            }
        });
        remove.Click += (_, _) =>
        {
            draft.AdminPasswordHash = null;
            Refresh();
            status.Text = "Нажмите «Сохранить», чтобы убрать пароль.";
        };
        var layout = new StackPanel();
        layout.Children.Add(summary);
        layout.Children.Add(Row(change, remove));
        Refresh();
        return Field("Пароль администратора", layout);

        void Refresh()
        {
            bool hasPassword = !string.IsNullOrEmpty(draft.AdminPasswordHash);
            summary.Text = hasPassword ? "Пароль установлен" : "Без пароля";
            change.Content = hasPassword ? "Изменить пароль" : "Установить пароль";
            remove.IsEnabled = hasPassword;
        }
    }

    private void Reset()
    {
        var dialog = new Window
        {
            Owner = this, Title = "Сброс настроек", Icon = Icon, FontFamily = FontFamily,
            Width = Math.Min(440, ActualWidth), SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, AllowsTransparency = true,
            Background = System.Windows.Media.Brushes.Transparent
        };
        var content = new StackPanel();
        content.Children.Add(KioskUi.Text(dialog.Title, 20));
        var question = KioskUi.Text("Все настройки, страницы, кнопки, соцсети, карта и пароль администратора будут удалены. Сбросить настройки до заводских?");
        question.TextWrapping = TextWrapping.Wrap;
        question.Margin = new Thickness(0, 10, 0, 14);
        content.Children.Add(question);
        var cancel = KioskUi.CancelButton(dialog.Close);
        cancel.IsCancel = true;
        var confirm = KioskUi.Button(KioskIcons.CommandGlyph("Apply", 22), () => dialog.DialogResult = true,
            "Сбросить", round: true);
        KioskUi.Accent(confirm);
        var actions = Row(cancel, confirm);
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        content.Children.Add(actions);
        var panel = KioskUi.Panel(content, new Thickness(22));
        panel.CornerRadius = new CornerRadius(24);
        panel.BorderThickness = new Thickness(1);
        panel.SetResourceReference(Border.BorderBrushProperty, "Border");
        dialog.Content = panel;
        dialog.Loaded += (_, _) => cancel.Focus();
        if (dialog.ShowDialog() != true)
            return;

        Attempt(() =>
        {
            var factory = new KioskSettings();
            SettingsStore.Save(factory);
            draft = factory;
            DialogResult = true;
        });
    }

}
