using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace MarllersShakeNLaunch;

internal static class Ui
{
    internal static void Init(Window window, bool light, Settings? palette = null)
    {
        window.FontFamily = new FontFamily("Segoe UI, Yu Gothic UI, Microsoft YaHei UI, Microsoft JhengHei UI");
        window.FontSize = 13;
        window.ShowInTaskbar = false;
        window.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/MarllersShakeNLaunch;component/Theme.xaml")
        });
        Theme(window, light, palette);
        window.SetResourceReference(Control.ForegroundProperty, "Ink");
        window.SetResourceReference(Control.BackgroundProperty, "Panel");
    }

    internal static void Theme(FrameworkElement element, bool light, Settings? palette = null)
    {
        if (palette is not null && PublicPalette.TryApply(element, palette.Palette, palette.CustomBackground, palette.CustomAccent))
            return;
        var r = element.Resources;
        r["Panel"] = Brush(light ? "#F5F7FC" : "#181E2A");
        r["Surface"] = Brush(light ? "#FFFFFF" : "#222B3A");
        r["Hover"] = Brush(light ? "#E5EDFD" : "#2D405A");
        r["Selected"] = Brush(light ? "#D9E6FF" : "#293F62");
        r["Line"] = Brush(light ? "#BBC9DF" : "#3B4A62");
        r["Ink"] = Brush(light ? "#17233B" : "#EFF4FF");
        r["Muted"] = Brush(light ? "#4D5C74" : "#A8B7D1");
        r["Accent"] = Brush(light ? "#245AC5" : "#8AB5FF");
        r[SystemColors.WindowBrushKey] = r["Surface"];
        r[SystemColors.WindowTextBrushKey] = r["Ink"];
        r[SystemColors.ControlBrushKey] = r["Surface"];
        r[SystemColors.ControlTextBrushKey] = r["Ink"];
    }

    private static SolidColorBrush Brush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    internal static Button Button(object label, Action click, string? accessibleName = null)
    {
        var button = new Button { Content = label };
        if (accessibleName is not null)
        {
            button.ToolTip = accessibleName;
            AutomationProperties.SetName(button, accessibleName);
        }
        button.Click += (_, _) => click();
        return button;
    }

    internal static WrapPanel LanguageChoices(string active, Action<string> select)
    {
        var row = new WrapPanel { Margin = new Thickness(0, 2, 0, 6) };
        foreach (var code in I18n.Codes)
        {
            string label = I18n.Label(code);
            var button = Button((code == active ? "✓ " : "") + label, () => select(code), label);
            button.Margin = new Thickness(0, 0, 6, 5);
            if (code == active)
            {
                Color(button, Control.BackgroundProperty, "Selected");
                Color(button, Control.BorderBrushProperty, "Accent");
            }
            row.Children.Add(button);
        }
        return row;
    }

    internal static TextBlock Text(string text, string color = "Ink", double size = 13)
    {
        var block = new TextBlock { Text = text, FontSize = size };
        block.SetResourceReference(TextBlock.ForegroundProperty, color);
        return block;
    }

    internal static TextBlock Glyph(string symbol, double size = 16) =>
        new() { Text = symbol, FontSize = size, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets") };

    internal static void Color(FrameworkElement element, DependencyProperty property, string color) =>
        element.SetResourceReference(property, color);

    internal static void Error(Window? owner, string action, Exception exception)
    {
        string message = action + "\n\n" + exception.Message;
        if (owner is { IsVisible: true, ShowActivated: true })
            MessageBox.Show(owner, message, "Marller's Shake'n'Launch", MessageBoxButton.OK, MessageBoxImage.Warning);
        else
            MessageBox.Show(message, "Marller's Shake'n'Launch", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    internal static WindowDialog Dialog(string title, bool light, double width = 520) => new(title, light, width);

    internal static string? AskName(Window owner, bool light, string title, string current)
    {
        var dialog = Dialog(title, light, 350);
        var name = dialog.Field(I18n.T("名前"), current);
        dialog.Accept(I18n.T("保存"), () => !string.IsNullOrWhiteSpace(name.Text), name);
        return dialog.Show(owner) ? name.Text.Trim() : null;
    }
}

internal sealed class WindowDialog
{
    internal Window Window { get; }
    internal StackPanel Fields { get; } = new();
    private Control? focus;

    internal WindowDialog(string title, bool light, double width)
    {
        Window = new Window
        {
            Title = title, Width = width, SizeToContent = SizeToContent.Height,
            MaxHeight = SystemParameters.WorkArea.Height, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        Ui.Init(Window, light);
        Window.Content = new ScrollViewer
        {
            Padding = new Thickness(18), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = Fields
        };
        Window.Loaded += (_, _) => focus?.Focus();
    }

    internal TextBox Field(string label, string text, params Button[] actions)
    {
        var dock = new DockPanel();
        foreach (var action in actions)
        {
            action.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(action, Dock.Right);
            dock.Children.Add(action);
        }
        var edit = new TextBox { Text = text, VerticalContentAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(edit, label);
        dock.Children.Add(edit);
        Add(label, dock);
        return edit;
    }

    internal void Add(string label, FrameworkElement control)
    {
        var heading = Ui.Text(label, "Muted");
        heading.Margin = new Thickness(0, 8, 0, 4);
        Fields.Children.Add(heading);
        Fields.Children.Add(control);
    }

    internal void Accept(string label, Func<bool> validate, Control? initialFocus = null)
    {
        focus = initialFocus;
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 16, 0, 0)
        };
        var ok = Ui.Button(label, () => { if (validate()) Window.DialogResult = true; });
        ok.IsDefault = true;
        buttons.Children.Add(ok);
        buttons.Children.Add(new Button { Content = I18n.T("キャンセル"), IsCancel = true, Margin = new Thickness(6, 0, 0, 0) });
        Fields.Children.Add(buttons);
    }

    internal bool Show(Window owner)
    {
        Window.Owner = owner;
        return Window.ShowDialog() == true;
    }
}
