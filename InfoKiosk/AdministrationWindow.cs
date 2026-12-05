using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using Microsoft.Win32;

namespace InfoKiosk;

internal abstract class AdministrationWindow : Window
{
    protected KioskSettings draft;
    protected readonly TextBlock status = KioskUi.Text("", 14, "Muted");
    protected readonly DockPanel Layout = new() { Margin = new Thickness(16) };
    public KioskSettings Result => draft;

    protected AdministrationWindow(Window owner, KioskSettings current, string title)
    {
        Owner = owner;
        Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("/InfoKiosk;component/AdministrationScrollBar.xaml", UriKind.Relative)
        });
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Width = Math.Min(960, owner.ActualWidth);
        Height = Math.Min(720, owner.ActualHeight);
        Title = title;
        FontFamily = owner.FontFamily;
        FontSize = 15;
        Icon = owner.Icon;
        draft = SettingsStore.Copy(current);
        var footer = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var save = KioskUi.Button(KioskIcons.CommandGlyph("Apply", 22), Save, "Сохранить", round: true);
        KioskUi.Accent(save);
        save.SetResourceReference(ForegroundProperty, "ApplyInk");
        var actions = Row(KioskUi.CancelButton(Close), save);
        DockPanel.SetDock(actions, Dock.Right);
        footer.Children.Add(actions);
        status.TextWrapping = TextWrapping.Wrap;
        footer.Children.Add(status);
        DockPanel.SetDock(footer, Dock.Bottom);
        Layout.Children.Add(footer);
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        ResizeMode = ResizeMode.NoResize;
        Background = System.Windows.Media.Brushes.Transparent;
        var surface = new Border { CornerRadius = new CornerRadius(32), Child = Layout };
        surface.SetResourceReference(Border.BackgroundProperty, "Canvas");
        Content = surface;
        surface.PreviewMouseLeftButtonDown += (_, e) =>
        {
            var source = e.OriginalSource as DependencyObject;
            while (source != null && source != surface)
            {
                if (source is ButtonBase or TextBoxBase or PasswordBox or ListBox or ComboBox or
                    TabItem or ScrollBar or Thumb or Slider or Label { Target: not null })
                    return;
                source = source is System.Windows.Media.Visual
                    ? System.Windows.Media.VisualTreeHelper.GetParent(source)
                    : LogicalTreeHelper.GetParent(source);
            }
            if (source == surface)
            {
                e.Handled = true;
                DragMove();
            }
        };
    }

    private void Save() => Attempt(() =>
    {
        SettingsStore.Save(draft);
        DialogResult = true;
    });

    protected bool Confirm(string title, string message, string confirmLabel)
    {
        var dialog = new Window
        {
            Owner = this, Title = title, Icon = Icon, FontFamily = FontFamily,
            Width = Math.Min(440, ActualWidth), SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, AllowsTransparency = true,
            Background = System.Windows.Media.Brushes.Transparent
        };
        var content = new StackPanel();
        content.Children.Add(KioskUi.Text(dialog.Title, 20));
        var question = KioskUi.Text(message);
        question.TextWrapping = TextWrapping.Wrap;
        question.Margin = new Thickness(0, 10, 0, 14);
        content.Children.Add(question);
        var cancel = KioskUi.CancelButton(dialog.Close);
        cancel.IsCancel = true;
        var confirm = KioskUi.Button(KioskIcons.CommandGlyph("Apply", 22), () => dialog.DialogResult = true,
            confirmLabel, round: true);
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
        return dialog.ShowDialog() == true;
    }

    protected void Attempt(Action action)
    {
        try
        {
            status.Text = "";
            action();
        }
        catch (Exception error)
        {
            MessageBox.Show(this, error.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    protected static StackPanel Group() => new() { Margin = new Thickness(14, 6, 14, 8) };

    protected static StackPanel Row(params UIElement[] elements)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var element in elements)
            row.Children.Add(element);
        return row;
    }

    protected static FrameworkElement Field(string label, Control control)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 6, 8, 3) };
        panel.Children.Add(new Label { Content = label, Target = control, Padding = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(control);
        return panel;
    }

    protected static FrameworkElement Field(string label, FrameworkElement element)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 6, 0, 3) };
        panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(element);
        return panel;
    }

    protected static TextBox Input(object source, string property, bool multiline = false)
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

    protected static ComboBox Choice(object source, string property, System.Collections.IEnumerable options)
    {
        var box = new ComboBox { ItemsSource = options, MinWidth = 120, MinHeight = 32 };
        box.SetBinding(Selector.SelectedItemProperty, Edit(source, property));
        return box;
    }

    protected static CheckBox Check(string label, object source, string property)
    {
        var check = new CheckBox { Content = label, Margin = new Thickness(0, 10, 0, 6) };
        check.SetBinding(ToggleButton.IsCheckedProperty, Edit(source, property));
        return check;
    }

    protected static ListBox List(System.Collections.IEnumerable items, int height) =>
        new() { ItemsSource = items, DisplayMemberPath = "Title", Height = height };

    protected static Binding Edit(object source, string property) =>
        new(property) { Source = source, Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged,
            NotifyOnSourceUpdated = true };
}
