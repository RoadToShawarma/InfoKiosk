using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using Microsoft.Win32;

namespace InfoKiosk;

internal sealed class SettingsWindow : Window
{
    private const int MenuTabIndex = 2;

    private KioskSettings draft;
    private readonly TabControl tabs = new();
    private readonly TextBlock status = KioskUi.Text("", 14, "Muted");
    private readonly string originalTheme;

    public KioskSettings Result => draft;

    public SettingsWindow(Window owner, KioskSettings current, bool editMenu)
    {
        Owner = owner;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Width = Math.Min(960, owner.ActualWidth);
        Height = Math.Min(720, owner.ActualHeight);
        Title = "Настройки инфокиоска";
        FontFamily = owner.FontFamily;
        FontSize = 15;
        Icon = owner.Icon;
        SetResourceReference(BackgroundProperty, "Canvas");
        originalTheme = current.Theme;
        draft = SettingsStore.Copy(current);

        var layout = new DockPanel { Margin = new Thickness(12) };
        var footer = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var save = KioskUi.Button("Сохранить", Save);
        KioskUi.Accent(save);
        var actions = Row(KioskUi.Button("Импорт", Import), KioskUi.Button("Экспорт", Export),
            KioskUi.Button("Отмена", () => Close()), save);
        DockPanel.SetDock(actions, Dock.Right);
        footer.Children.Add(actions);
        status.TextWrapping = TextWrapping.Wrap;
        footer.Children.Add(status);
        DockPanel.SetDock(footer, Dock.Bottom);
        layout.Children.Add(footer);
        layout.Children.Add(tabs);
        Content = layout;
        BuildTabs(editMenu ? MenuTabIndex : 0);
    }

    private void BuildTabs(int activeTab)
    {
        tabs.Items.Clear();
        var general = Group();
        general.Children.Add(Check("Запускать при входе в Windows", draft, nameof(draft.AutoStart)));
        general.Children.Add(Field("Цветовая схема", Choice(draft, nameof(draft.Theme), KioskSettings.Themes)));
        general.Children.Add(Check("Разрешать переходы только на сайты из белого списка", draft, nameof(draft.AllowOnlyListed)));
        general.Children.Add(Field("Белый список · по одному домену на строку", Input(draft, nameof(draft.AllowList), true)));
        general.Children.Add(Field("Чёрный список · по одному домену на строку", Input(draft, nameof(draft.BlockList), true)));
        general.Children.Add(new TextBlock
        {
            Text = "Домен включает свои поддомены. Чёрный список имеет приоритет. Проверяются переходы и адреса вложенных страниц.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0)
        });
        general.Children.Add(PasswordEditor());
        general.Children.Add(KioskUi.Button("Сбросить настройки до заводских", Reset));
        AddTab("Общие", general);

        var browser = Group();
        browser.Children.Add(Field("Заголовок браузера", Choice(draft, nameof(draft.BrowserTitle), KioskSettings.TitleModes)));
        AddTab("Браузер", browser);

        var menu = Group();
        var pages = List(draft.Pages, 96);
        var pageDetails = Group();
        pages.SelectionChanged += (_, _) =>
        {
            pageDetails.Children.Clear();
            if (pages.SelectedItem is not MenuPage page)
                return;
            pageDetails.Children.Add(Field("Название страницы", Input(page, nameof(page.Title))));
            pageDetails.Children.Add(Row(
                Field("Начертание кнопок", Choice(page, nameof(page.FontStyle), MenuPage.FontStyles)),
                Field("Размер шрифта", Choice(page, nameof(page.FontSize),
                    new double[] { 14, 16, 18, 20, 22, 24, 26, 28, 30, 32, 36, 40, 42 }))));
            pageDetails.Children.Add(Check("Показывать фоновое изображение", page, nameof(page.ShowBackground)));
            pageDetails.Children.Add(ImageEditor("Фон", () => page.BackgroundImage, data => page.BackgroundImage = data));
            pageDetails.Children.Add(LinkEditor(page.Links, false));
        };
        menu.Children.Add(Field("Страницы меню", pages));
        menu.Children.Add(Row(
            KioskUi.Button("Добавить страницу", () =>
            {
                var page = new MenuPage { Title = $"Страница {draft.Pages.Count + 1}" };
                draft.Pages.Add(page);
                pages.SelectedItem = page;
            }),
            KioskUi.Button("Удалить страницу", () =>
            {
                if (draft.Pages.Count > 1)
                    RemoveSelected(draft.Pages, pages);
            }),
            KioskUi.Button("↑", () => MoveSelected(draft.Pages, pages, -1), "Переместить страницу вверх"),
            KioskUi.Button("↓", () => MoveSelected(draft.Pages, pages, 1), "Переместить страницу вниз"),
            KioskUi.Button("Предпросмотр", () => Preview(pages.SelectedIndex))));
        menu.Children.Add(pageDetails);
        pages.SelectedIndex = 0;
        AddTab("Меню и ссылки", menu);

        var extras = Group();
        extras.Children.Add(Check("Показывать блок соцсетей", draft, nameof(draft.ShowSocial)));
        extras.Children.Add(LinkEditor(draft.Social, true));
        extras.Children.Add(Check("Показывать кнопку карты", draft, nameof(draft.ShowMap)));
        extras.Children.Add(Field("Сервис карт", Choice(draft, nameof(draft.MapService), KioskSettings.MapServices)));
        extras.Children.Add(Field("Ссылка на организацию (без протокола добавится https://)", Input(draft, nameof(draft.MapUrl))));
        AddTab("Соцсети и карта", extras);
        tabs.SelectedIndex = activeTab;
    }

    private void AddTab(string title, UIElement content) =>
        tabs.Items.Add(new TabItem
        {
            Header = title,
            Content = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
        });

    private StackPanel LinkEditor(ObservableCollection<KioskLink> links, bool social)
    {
        var editor = Group();
        var list = List(links, 96);
        var fields = Group();
        list.SelectionChanged += (_, _) =>
        {
            fields.Children.Clear();
            if (list.SelectedItem is not KioskLink link)
                return;
            fields.Children.Add(Field("Название", Input(link, nameof(link.Title))));
            fields.Children.Add(Field("Ссылка (например, example.org)", Input(link, nameof(link.Url))));
            fields.Children.Add(social
                ? SocialIconEditor(link)
                : ImageEditor("Иконка", () => link.Icon, data => link.Icon = data));
        };
        editor.Children.Add(Field(social ? "Социальные сети" : "Кнопки страницы", list));
        editor.Children.Add(Row(
            KioskUi.Button(social ? "Добавить соцсеть" : "Добавить ссылку", () =>
            {
                var link = new KioskLink { Title = social ? "Новая соцсеть" : "Новая ссылка" };
                links.Add(link);
                list.SelectedItem = link;
                status.Text = "";
            }),
            KioskUi.Button("Удалить", () => RemoveSelected(links, list)),
            KioskUi.Button("↑", () => MoveSelected(links, list, -1), "Переместить вверх"),
            KioskUi.Button("↓", () => MoveSelected(links, list, 1), "Переместить вниз")));
        editor.Children.Add(fields);
        if (links.Count > 0)
            list.SelectedIndex = 0;
        return editor;
    }

    private FrameworkElement SocialIconEditor(KioskLink link)
    {
        var picker = new ComboBox { MinHeight = 32 };
        ComboBoxItem? customItem = null;
        foreach (var (id, name) in KioskIcons.Presets)
        {
            var item = IconOption(name, KioskIcons.PresetGlyph(id, 16), id);
            picker.Items.Add(item);
            if (id == (link.BuiltInIcon ?? KioskIcons.Default))
                picker.SelectedItem = item;
        }
        if (KioskUi.DecodeImage(link.Icon) is { } custom)
            SelectCustom(custom);

        picker.SelectionChanged += (_, _) =>
        {
            if (picker.SelectedItem is ComboBoxItem { Tag: string id })
            {
                link.BuiltInIcon = id == KioskIcons.Default ? null : id;
                link.Icon = null;
                if (customItem != null)
                {
                    picker.Items.Remove(customItem);
                    customItem = null;
                }
            }
        };

        var upload = KioskUi.Button("Загрузить свой значок", () => Attempt(() =>
        {
            if (ChooseImage() is not { } file)
                return;
            link.Icon = file.Data;
            link.BuiltInIcon = null;
            SelectCustom(file.Image);
        }));
        return Field("Значок", Row(picker, upload));

        void SelectCustom(System.Windows.Media.ImageSource source)
        {
            if (customItem != null)
                picker.Items.Remove(customItem);
            customItem = IconOption("Свой значок", new Image { Source = source, Width = 16, Height = 16 });
            picker.Items.Add(customItem);
            picker.SelectedItem = customItem;
        }
    }

    private static ComboBoxItem IconOption(string name, FrameworkElement glyph, string? id = null)
    {
        var badge = new Border
        {
            CornerRadius = new CornerRadius(12), Width = 24, Height = 24,
            Margin = new Thickness(0, 0, 8, 0), Child = glyph
        };
        if (id == KioskIcons.Default)
            badge.SetResourceReference(Border.BackgroundProperty, "Accent");
        var row = Row(badge, new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
        return new ComboBoxItem { Content = row, Tag = id };
    }

    private FrameworkElement ImageEditor(string label, Func<string?> read, Action<string?> write)
    {
        var image = new Image { Width = 56, Height = 44, Source = KioskUi.DecodeImage(read()) };
        return Field(label, Row(image, KioskUi.Button("Выбрать файл", () => Attempt(() =>
        {
            if (ChooseImage() is { } file)
            {
                write(file.Data);
                image.Source = file.Image;
            }
        })), KioskUi.Button("Убрать", () =>
        {
            write(null);
            image.Source = null;
        })));
    }

    private (string Data, System.Windows.Media.ImageSource Image)? ChooseImage()
    {
        var dialog = new OpenFileDialog { Filter = "Изображения|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.ico" };
        if (dialog.ShowDialog(this) != true)
            return null;
        if (new FileInfo(dialog.FileName).Length > 12 * 1024 * 1024)
            throw new InvalidDataException("Выберите изображение размером до 12 МБ.");
        var data = Convert.ToBase64String(File.ReadAllBytes(dialog.FileName));
        var image = KioskUi.DecodeImage(data) ?? throw new InvalidDataException("Не удалось открыть изображение.");
        return (data, image);
    }

    private void Preview(int pageIndex)
    {
        if (pageIndex < 0)
            return;
        var preview = new Window
        {
            Owner = this,
            Title = "Предпросмотр меню",
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Width = Math.Min(Owner.ActualWidth, 920),
            Height = Math.Min(Owner.ActualHeight, 680),
            Icon = Icon
        };
        var canvas = new MenuView(draft, null, null, pageIndex)
        {
            Width = Owner.ActualWidth,
            Height = Owner.ActualHeight
        };
        preview.Content = new Viewbox { Child = canvas, Stretch = System.Windows.Media.Stretch.Uniform };
        KioskUi.ApplyTheme(draft.Theme);
        try { preview.ShowDialog(); }
        finally { KioskUi.ApplyTheme(originalTheme); }
    }

    private void Import() => Attempt(() =>
    {
        var dialog = new OpenFileDialog { Filter = "Настройки инфокиоска|*.json" };
        if (dialog.ShowDialog(this) != true)
            return;
        var imported = SettingsStore.Read(dialog.FileName);
        imported.AdminPasswordHash = draft.AdminPasswordHash;
        draft = imported;
        BuildTabs(tabs.SelectedIndex);
        status.Text = "Настройки загружены в редактор. Нажмите «Сохранить», чтобы применить.";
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

    private void Save() => Attempt(() =>
    {
        SettingsStore.Save(draft);
        DialogResult = true;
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
        var answer = MessageBox.Show(this,
            "Все настройки, страницы, кнопки, соцсети, карта и пароль администратора будут удалены. Сбросить настройки до заводских?",
            "Сброс настроек", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes)
            return;

        Attempt(() =>
        {
            var factory = new KioskSettings();
            SettingsStore.Save(factory);
            draft = factory;
            DialogResult = true;
        });
    }

    private void Attempt(Action action)
    {
        try
        {
            status.Text = "";
            action();
        }
        catch (Exception error)
        {
            MessageBox.Show(this, error.Message, "Настройки инфокиоска", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static void RemoveSelected<T>(ObservableCollection<T> items, ListBox list)
    {
        int index = list.SelectedIndex;
        if (index < 0)
            return;
        items.RemoveAt(index);
        list.SelectedIndex = Math.Min(index, items.Count - 1);
    }

    private static void MoveSelected<T>(ObservableCollection<T> items, ListBox list, int direction)
    {
        int index = list.SelectedIndex;
        int target = index + direction;
        if (index < 0 || target < 0 || target >= items.Count)
            return;
        items.Move(index, target);
        list.SelectedIndex = target;
    }

    private static StackPanel Group() => new() { Margin = new Thickness(14, 6, 14, 8) };

    private static StackPanel Row(params UIElement[] elements)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var element in elements)
            row.Children.Add(element);
        return row;
    }

    private static FrameworkElement Field(string label, Control control)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 6, 8, 3) };
        panel.Children.Add(new Label { Content = label, Target = control, Padding = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(control);
        return panel;
    }

    private static FrameworkElement Field(string label, FrameworkElement element)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 6, 0, 3) };
        panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(element);
        return panel;
    }

    private static TextBox Input(object source, string property, bool multiline = false)
    {
        var box = new TextBox
        {
            MinHeight = multiline ? 65 : 32,
            MaxHeight = multiline ? 110 : double.PositiveInfinity,
            AcceptsReturn = multiline,
            VerticalScrollBarVisibility = multiline ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden,
            VerticalContentAlignment = multiline ? VerticalAlignment.Top : VerticalAlignment.Center,
            Padding = new Thickness(6, 2, 6, 2)
        };
        box.SetBinding(TextBox.TextProperty, Edit(source, property));
        return box;
    }

    private static ComboBox Choice(object source, string property, System.Collections.IEnumerable options)
    {
        var box = new ComboBox { ItemsSource = options, MinWidth = 120, MinHeight = 32 };
        box.SetBinding(Selector.SelectedItemProperty, Edit(source, property));
        return box;
    }

    private static CheckBox Check(string label, object source, string property)
    {
        var check = new CheckBox { Content = label, Margin = new Thickness(0, 10, 0, 6) };
        check.SetBinding(ToggleButton.IsCheckedProperty, Edit(source, property));
        return check;
    }

    private static ListBox List(System.Collections.IEnumerable items, int height) =>
        new() { ItemsSource = items, DisplayMemberPath = "Title", Height = height };

    private static Binding Edit(object source, string property) =>
        new(property) { Source = source, Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged };
}
