using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MarllersShakeNLaunch;

internal sealed partial class LauncherPanel : Window
{
    private const string MoveFormat = "MarllerGestureLauncher.ItemId";
    private readonly Controller app;
    private readonly Border surface;
    private readonly DockPanel contentPanel;
    private readonly StackPanel categories = new() { Orientation = Orientation.Horizontal };
    private readonly UniformGrid tiles = new() { VerticalAlignment = VerticalAlignment.Top };
    private readonly ScrollViewer itemScroll;
    private readonly TextBlock footer = Ui.Text("", "Muted", 12);
    private readonly TextBlock empty = Ui.Text(I18n.T("＋から登録するか、ここにファイルをドロップ"), "Muted");
    private readonly Button add;
    private readonly Button settings;
    private readonly Canvas header = new() { Height = 40, Margin = new Thickness(0, 0, 0, 10), ClipToBounds = true };
    private readonly ScrollViewer tabs;
    private readonly StackPanel headerButtons = new() { Orientation = Orientation.Horizontal };
    private readonly TranslateTransform slide = new();
    private Native.Monitor monitor;
    private Native.Rect bounds;
    private Guid? activeCategory;
    private Point dragOrigin;
    private Guid? dragCandidate;
    private bool dragging;
    private bool incomingDrag;
    private bool incomingDragOutside;
    private bool closing;
    private bool editing;
    private (bool Light, string Scheme, string Background, string Accent)? lastPalette;
    private bool appliedPlacement;
    private int? setupIcon;
    private int dragGeneration;
    private ContextMenu? openMenu;
    private long clickReadyAt;
    private Native.Point? openingPointer;
    private bool openingClickBlocked;
    private bool initialClickGuard;

    internal bool Held
    {
        get
        {
            if (incomingDragOutside && !Native.MouseDown)
                incomingDragOutside = false;
            return Environment.TickCount64 < clickReadyAt || editing || dragging || incomingDrag || incomingDragOutside || openMenu?.IsOpen == true;
        }
    }
    internal bool BusyWithItems => dragging || incomingDrag || dragCandidate!=null || openMenu?.IsOpen==true || IsMouseCaptured;
    internal bool ClosingAnimation => closing;
    internal Native.Rect Bounds => bounds;
    internal Guid ActiveCategory => Current.Id;
    private ItemCategory Current => VisibleTabs.FirstOrDefault(c => c.Id == activeCategory)
        ?? VisibleTabs[0];

    internal LauncherPanel(Controller app)
    {
        this.app = app;
        Title = "Marller's Shake'n'Launch";
        Ui.Init(this, app.State.LightTheme, app.State);
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowActivated = false;
        Topmost = true;
        ShowInTaskbar = false;
        SourceInitialized += (_, _) => Native.PreventActivation(this);
        UseLayoutRounding = true;
        AllowDrop = true;

        var stack = contentPanel = new DockPanel { Margin = new Thickness(14, 10, 14, 11) };
        settings = Ui.Button(Ui.Glyph("\uE713"), app.OpenSettings, I18n.T("オプション"));
        add = Ui.Button(Ui.Glyph("\uE710"), ToggleEdit, I18n.T("アプリケーション追加モード"));
        add.Margin = new Thickness(0, 0, 5, 0);
        headerButtons.Children.Add(add);
        headerButtons.Children.Add(settings);
        header.Children.Add(headerButtons);

        tabs = new ScrollViewer
        {
            Content = categories, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(0, 0, 10, 0)
        };
        tabs.PreviewMouseWheel += (_, e) =>
        {
            if (tabs.ScrollableWidth <= 0)
                return;
            tabs.ScrollToHorizontalOffset(tabs.HorizontalOffset - e.Delta / 2.0);
            e.Handled = true;
        };
        header.Children.Add(tabs);
        header.SizeChanged += (_, _) => PositionHeader();
        DockPanel.SetDock(header, Dock.Top);
        stack.Children.Add(header);

        footer.Margin = new Thickness(0, 8, 0, 0);
        footer.TextTrimming = TextTrimming.CharacterEllipsis;
        DockPanel.SetDock(footer, Dock.Bottom);
        stack.Children.Add(footer);

        var body = new Grid { Background = Brushes.Transparent };
        body.Children.Add(tiles);
        empty.HorizontalAlignment = HorizontalAlignment.Center;
        empty.VerticalAlignment = VerticalAlignment.Center;
        empty.TextWrapping = TextWrapping.Wrap;
        empty.IsHitTestVisible = false;
        body.Children.Add(empty);
        itemScroll = new ScrollViewer
        {
            Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        stack.Children.Add(itemScroll);

        surface = new Border
        {
            CornerRadius = new CornerRadius(0, 0, 17, 17), BorderThickness = new Thickness(1, 0, 1, 1),
            Child = stack, RenderTransform = slide
        };
        Ui.Color(surface, Border.BackgroundProperty, "Panel");
        Ui.Color(surface, Border.BorderBrushProperty, "Line");
        var viewport = new Grid { ClipToBounds = true };
        viewport.Children.Add(surface);
        Content = viewport;
        InstallSelection(viewport);
        PreviewMouseMove += TryReorder;
        PreviewMouseWheel += (_, e) =>
        {
            var shown=VisibleTabs;
            if (shown.Count < 2) return;
            int index = shown.FindIndex(c => c.Id == Current.Id);
            index = (index + (e.Delta < 0 ? 1 : -1) + shown.Count) % shown.Count;
            activeCategory = shown[index].Id;
            Refresh(resetScroll: true);
            e.Handled = true;
        };
        PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (!initialClickGuard) return;
            Native.Point? point = Native.GetCursorPos(out var p) ? p : null;
            if (!Native.AcceptInitialClick(Environment.TickCount64, clickReadyAt, openingPointer, point))
            {
                openingClickBlocked = true;
                e.Handled = true;
                return;
            }
            initialClickGuard = false;
        };
        PreviewMouseLeftButtonUp += (_, e) =>
        {
            dragCandidate = null;
            if (!openingClickBlocked) return;
            e.Handled = true;
            openingClickBlocked = false;
        };
        DragEnter += OnDragOver;
        DragOver += OnDragOver;
        DragLeave += (_, _) =>
        {
            int generation = ++dragGeneration;
            Dispatcher.BeginInvoke(() =>
            {
                if (generation == dragGeneration && incomingDrag)
                {
                    incomingDrag = false;
                    incomingDragOutside = Native.MouseDown;
                }
            });
        };
        Drop += DropOnPanel;
    }

    internal void Refresh(bool resetScroll = false)
    {
        var colors = (app.State.LightTheme, app.State.Palette, app.State.CustomBackground, app.State.CustomAccent);
        if (lastPalette != colors)
        {
            Ui.Theme(this, app.State.LightTheme, app.State);
            lastPalette = colors;
        }
        empty.Text = editing
            ? I18n.V("ここにファイルやショートカットをドロップ", "Drop a file or shortcut here", "将文件或快捷方式拖到这里", "將檔案或捷徑拖到這裡")
            : I18n.V("＋を押して固定すると、ファイルをドロップできます", "Press + to keep this open before dropping a file", "先点击 + 固定面板，再拖入文件", "先按下 + 固定面板，再拖入檔案");
        AutomationProperties.SetName(settings, I18n.T("オプション"));
        SetOpacity(app.State.BackgroundOpacity, app.State.ControlsOpacity);
        var current = Current;
        if(selectionTab!=current.Id || !editing || !app.State.Multi){selected.Clear();anchor=null;}
        selectionTab=current.Id;
        selected.RemoveWhere(id=>!current.Items.Any(i=>i.Id==id));
        activeCategory = current.Id;
        var (icon, gap) = setupIcon is int preview ? (preview, app.State.GridGap) : app.LayoutPreview ?? (app.State.IconSize, app.State.GridGap);
        double tabHeight = app.State.TabSize switch { 0 => 28, 2 => 48, 3 => Math.Max(56, icon), _ => 38 };
        double buttonHeight = app.State.ButtonSize switch { 0 => 28, 2 => 48, 3 => Math.Max(56, icon), _ => 38 };
        double tabScale = tabHeight / 38.0;
        var work = Native.PanelArea(monitor);
        var width = Math.Min(app.State.PanelWidth / Math.Max(.1, monitor.Scale), work.Width / Math.Max(.1, monitor.Scale));
        if (width < 90)
            width = 620;
        double cell = Math.Max(88, icon + 24) + gap;
        int columns = Math.Max(1, (int)((width - 48) / cell));
        tiles.Columns = columns;

        categories.Children.Clear();
        foreach (var category in VisibleTabs)
        {
            var tab = Ui.Button(category.Name, () => { activeCategory = category.Id; Refresh(resetScroll: true); });
            tab.MaxWidth = 160 * tabScale;
            tab.Padding = new Thickness(12 * tabScale, 3, 12 * tabScale, 3);
            tab.Margin = new Thickness(0, 0, 5, 0);
            tab.ToolTip = category.Name;
            var label=app.State.Inbox.Badge && category.Id==(app.State.Inbox.Target??app.State.Inbox.Dedicated)
                && app.State.Inbox.Enabled && category.Items.Count>0 ? $"{category.Name} · {category.Items.Count}" : category.Name;
            var text = Ui.Text(label, size: 13 * tabScale);
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            var tabContent = new StackPanel { Orientation = Orientation.Horizontal };
            if (!string.IsNullOrWhiteSpace(category.IconPath))
            {
                if (PresetIcons.Find(category.IconPath) is { } preset)
                {
                    Brush? iconColor = null;
                    if (!string.IsNullOrWhiteSpace(category.Color))
                    {
                        try { iconColor = (Brush)new BrushConverter().ConvertFromString(category.Color)!; }
                        catch (FormatException) { }
                    }
                    var pictogram = PresetIcons.Create(preset, 20 * tabScale, iconColor);
                    pictogram.Margin = new Thickness(0, 0, 5 * tabScale, 0);
                    tabContent.Children.Add(pictogram);
                }
                else
                {
                    var picture = app.Shell.Icon(new LauncherItem { Path = category.IconPath, IconPath = category.IconPath });
                    if (picture != null)
                        tabContent.Children.Add(new Image { Source = picture, Width = 20 * tabScale, Height = 20 * tabScale, Margin = new Thickness(0, 0, 5 * tabScale, 0) });
                }
            }
            tabContent.Children.Add(text);
            tab.Content = tabContent;
            AutomationProperties.SetName(tab, category.Name);
            if (category.Id == current.Id)
                Ui.Color(tab, Control.BackgroundProperty, "Selected");
            if (!string.IsNullOrWhiteSpace(category.Color))
            {
                try { tab.BorderBrush = (Brush)new BrushConverter().ConvertFromString(category.Color)!; }
                catch (FormatException) { }
            }
            tab.Height = tabHeight;
            tab.Drop += (_, e) => DropData(e, category.Id, null);
            categories.Children.Add(tab);
        }
        header.Height = Math.Max(40, Math.Max(buttonHeight, tabHeight)) + 2;
        add.Height = settings.Height = buttonHeight;
        add.Width = settings.Width = buttonHeight;
        add.Padding = settings.Padding = new Thickness(0);
        settings.Content = Ui.Glyph("\uE713", 16 * buttonHeight / 38.0);
        PositionHeader();

        tiles.Children.Clear();
        if (setupIcon is not null && current.Items.Count == 0)
        {
            tiles.Children.Add(PreviewTile(I18n.V("メモ", "Notes", "笔记", "筆記"), "\uE70F", icon, gap));
            tiles.Children.Add(PreviewTile(I18n.V("フォルダー", "Folder", "文件夹", "資料夾"), "\uE8B7", icon, gap));
            tiles.Children.Add(PreviewTile(I18n.V("作業", "Work", "工作", "工作"), "\uE8A5", icon, gap));
        }
        else
            foreach (var item in current.Items)
                tiles.Children.Add(MakeTile(current, item, icon, gap));
        empty.Visibility = tiles.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (resetScroll)
            itemScroll.ScrollToTop();

        footer.Text = I18n.V("固定中：ドロップで追加、✓で完了", "Pinned: drop to add, ✓ when done", "已固定：拖入文件添加，点击 ✓ 完成", "已固定：拖入檔案新增，按 ✓ 完成");
        PaintSelection();
        footer.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        Ui.Color(add, Control.BackgroundProperty, editing ? "Selected" : "Surface");
        add.Content = Ui.Glyph(editing ? "\uE73E" : "\uE710", 16 * buttonHeight / 38.0);
        add.ToolTip = editing ? I18n.T("追加モードを終了") : I18n.T("アプリケーション追加モード");

        if (monitor.Handle == 0 && !appliedPlacement)
            return;
        double scale = monitor.Scale;
        int maxItems = Math.Max(tiles.Children.Count, app.State.Categories.Max(c => c.Items.Count));
        double height = 80 + Math.Max(0, header.Height - 40) + Math.Max((maxItems + columns - 1) / columns, 1) *
            (icon + 45 + gap) + (editing ? 25 : 0);
        Width = width;
        Height = Math.Min(height, work.Height / scale);
        bounds = Native.PlacePanel(work, scale, Width, Height, trigger, upward, anchorBottom);
        nint handle = new WindowInteropHelper(this).Handle;
        if (handle != 0)
            Native.PutWindow(handle, bounds);
    }

    internal void SetOpacity(int background, int controls)
    {
        var brush = ((Brush)FindResource("Panel")).Clone();
        brush.Opacity = Math.Clamp(background, 0, 100) / 100.0;
        surface.Background = brush;
        contentPanel.Opacity = Math.Clamp(controls, 0, 100) / 100.0;
    }

    private void PositionHeader()
    {
        double available = header.ActualWidth;
        if (available <= 0) return;
        headerButtons.Measure(new Size(double.PositiveInfinity, header.Height));
        double buttonWidth = headerButtons.DesiredSize.Width;
        double buttonX = Math.Clamp(available * app.State.ButtonPosition / 100.0 - buttonWidth / 2, 0, Math.Max(0, available - buttonWidth));
        Canvas.SetLeft(headerButtons, buttonX);
        categories.Measure(new Size(double.PositiveInfinity, header.Height));
        double desired = Math.Min(categories.DesiredSize.Width + 10, available);
        double tabX = Math.Clamp(available * app.State.TabPosition / 100.0 - desired / 2, 0, Math.Max(0, available - desired));
        if (tabX < buttonX + buttonWidth && tabX + desired > buttonX)
        {
            if (tabX < buttonX) desired = Math.Max(0, buttonX - tabX);
            else { tabX = buttonX + buttonWidth; desired = Math.Max(0, Math.Min(desired, available - tabX)); }
        }
        tabs.Width = desired;
        Canvas.SetLeft(tabs, tabX);
    }

    internal static Button PreviewTile(string name, string glyph, int icon, int gap)
    {
        var face = CreateTileFace(name, icon, null, glyph);
        var button = new Button { Content = face, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Width = Math.Max(88, icon + 24), Height = icon + 44, Padding = new Thickness(5, 7, 5, 7),
            Margin = new Thickness(gap / 2d), Focusable = false, IsTabStop = false, IsHitTestVisible = false };
        return button;
    }

    private static StackPanel CreateTileFace(string title, int icon, ImageSource? image, string glyph)
    {
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Stretch };
        stack.Children.Add(image is null
            ? new Border
            {
                Width = icon, Height = icon, Child = new Viewbox
                {
                    MaxWidth = icon * .75, MaxHeight = icon * .75, Child = Ui.Glyph(glyph)
                }
            }
            : new Image { Source = image, Width = icon, Height = icon, Stretch = Stretch.Uniform });
        var name = Ui.Text(title, "Ink", 12);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.TextAlignment = TextAlignment.Center;
        name.Margin = new Thickness(0, 7, 0, 0);
        stack.Children.Add(name);
        return stack;
    }

    private Button MakeTile(ItemCategory category, LauncherItem item, int icon, int gap)
    {
        var title = StartMenuItems.IsTarget(item.Path) || ShellItems.IsSupported(app.Shell.Resolve(item.Path)) ? item.Name : "⚠ " + item.Name;
        var stack = CreateTileFace(title, icon, app.Shell.Icon(item), "\uE7F4");

        var tile = Ui.Button(stack, () =>
        {
            if(editing && app.State.Multi) {
                selected.Clear();selected.Add(item.Id);anchor=item.Id;PaintSelection();
            }
            else if (editing)
                app.OpenItemEditor(category.Id, item.Id);
            else
                app.Launch(item);
        }, item.Name);
        tile.Tag=item.Id;
        tile.ToolTip = item.Name + "\n" + item.Path;
        tile.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        tile.Padding = new Thickness(5, 7, 5, 7);
        tile.Height = icon + 44;
        tile.Margin = new Thickness(gap / 2d);
        tile.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if(editing && app.State.Multi && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)){
                if(!selected.Add(item.Id))selected.Remove(item.Id);
                anchor=item.Id;PaintSelection();e.Handled=true;return;
            }
            dragOrigin = e.GetPosition(this);
            dragCandidate = item.Id;
        };
        tile.Drop += (_, e) =>
        {
            Guid? before = item.Id;
            if (e.GetPosition(tile).X > tile.ActualWidth / 2)
            {
                int next = category.Items.IndexOf(item) + 1;
                before = next < category.Items.Count ? category.Items[next].Id : null;
            }
            DropData(e, category.Id, before);
        };
        var menu = new ContextMenu();
        Ui.Theme(menu, app.State.LightTheme, app.State);
        menu.Opened += (_, _) => openMenu = menu;
        menu.Closed += (_, _) => { if (openMenu == menu) openMenu = null; };
        var run = new MenuItem { Header = I18n.T("起動") };
        run.Click += (_, _) => app.Launch(item);
        var edit = new MenuItem { Header = I18n.T("編集") };
        edit.Click += (_, _) => app.OpenItemEditor(category.Id, item.Id);
        var remove = new MenuItem { Header = I18n.V("\u524a\u9664","Remove","\u79fb\u9664","\u79fb\u9664") };
        remove.Click += (_, _) => app.DeleteItem(category.Id, item.Id, this);
        menu.Items.Add(run);
        menu.Items.Add(edit);
        menu.Items.Add(remove);
        tile.ContextMenu = menu;
        return tile;
    }

    private void ToggleEdit()
    {
        editing = !editing;
        Native.Interactive(this,editing);
        if(editing){ Activate(); Focus(); }
        Refresh();
        app.ResetLeave();
        if (!editing)
            return;
        var menu = new ContextMenu { Placement = PlacementMode.Bottom, PlacementTarget = add };
        Ui.Theme(menu, app.State.LightTheme, app.State);
        var file = new MenuItem { Header = I18n.T("EXE・ショートカット・Pythonを選択…") };
        file.Click += (_, _) => app.SelectFiles(ActiveCategory, this);
        var folder = new MenuItem { Header = I18n.T("フォルダーを選択…") };
        folder.Click += (_, _) => app.SelectFolder(ActiveCategory, this);
        var start = new MenuItem { Header = StartMenuItems.MenuLabel };
        start.Click += (_, _) => app.SelectStartApps(ActiveCategory, this);
        menu.Items.Add(file);
        menu.Items.Add(folder);
        menu.Items.Add(start);
        menu.Closed += (_, _) => { if (openMenu == menu) openMenu = null; };
        openMenu = menu;
        menu.IsOpen = true;
    }

    private void TryReorder(object sender, MouseEventArgs e)
    {
        if (dragCandidate is not Guid id || dragging || e.LeftButton != MouseButtonState.Pressed)
            return;
        var delta = e.GetPosition(this) - dragOrigin;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;
        dragCandidate = null;
        dragging = true;
        try
        {
            if (e.MouseDevice.Captured is not null)
                e.MouseDevice.Capture(null);
            var data = new DataObject(MoveFormat, id.ToString());
            DragDrop.DoDragDrop(this, data, DragDropEffects.Move);
        }
        finally
        {
            dragging = incomingDrag = incomingDragOutside = false;
            app.ResetLeave();
        }
        e.Handled = true;
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        dragGeneration++;
        incomingDragOutside = false;
        e.Effects = e.Data.GetDataPresent(MoveFormat) ? DragDropEffects.Move :
            e.Data.GetDataPresent(DataFormats.FileDrop, false) || StartMenuItems.HasDrop(e.Data) ? DragDropEffects.Copy : DragDropEffects.None;
        incomingDrag = e.Effects != DragDropEffects.None;
        if (incomingDrag)
            app.ResetLeave();
        e.Handled = true;
    }

    private void DropOnPanel(object sender, DragEventArgs e) => DropData(e, ActiveCategory, null);

    private void DropData(DragEventArgs e, Guid category, Guid? before)
    {
        incomingDrag = incomingDragOutside = false;
        app.ResetLeave();
        if (e.Data.GetDataPresent(MoveFormat) && Guid.TryParse(e.Data.GetData(MoveFormat) as string, out var id))
        {
            if(editing && app.State.Multi && selected.Contains(id)){
                var ids=new HashSet<Guid>(selected);
                if(app.Change(s=>SettingsStore.MoveMany(s,ids,category,before))){selected.Clear();anchor=null;PaintSelection();}
            }else app.Change(s => SettingsStore.MoveItem(s, id, category, before));
            e.Effects = DragDropEffects.Move;
        }
        else if (e.Data.GetDataPresent(DataFormats.FileDrop, false) &&
            e.Data.GetData(DataFormats.FileDrop, false) is string[] files && files.Any(ShellItems.IsSupported))
        {
            app.Import(files, category, this);
            e.Effects = DragDropEffects.Copy;
        }
        else if (StartMenuItems.HasDrop(e.Data))
        {
            bool imported = app.ImportStartApps(e.Data, category, this);
            e.Effects = imported ? DragDropEffects.Copy : DragDropEffects.None;
            if (!imported) Dispatcher.BeginInvoke(() => app.ReportUnsupportedStartDrop(this));
        }
        else
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }
        e.Handled = true;
    }

    internal void SetSetupPreview(Native.Monitor screen, int? icon)
    {
        if (icon is null)
        {
            if (setupIcon is null) return;
            Hide();
            setupIcon = null;
            AllowDrop = true;
            IsHitTestVisible = true;
            return;
        }
        setupIcon = icon;
        IsHitTestVisible = false;
        AllowDrop = false;
        OpenPanel(screen);
    }

    internal void OpenPanel(Native.Monitor screen, Native.Point? pointer=null, bool? shakeBottom=null)
    {
        trigger=pointer;
        bool naturalUp = shakeBottom ?? (pointer is Native.Point p && p.Y > screen.Bounds.Top + screen.Bounds.Height / 2);
        upward = EdgePlacement.Upward(app.State.Expansion, naturalUp);
        // Shake stays beside the detection edge even when its visual direction is overridden.
        // Tray/manual opens at the chosen edge; hover remains near its trigger point.
        anchorBottom = shakeBottom ?? (pointer is null ? upward : null);
        DockPanel.SetDock(header, upward ? Dock.Bottom : Dock.Top);
        DockPanel.SetDock(footer, upward ? Dock.Top : Dock.Bottom);
        header.Margin = upward ? new Thickness(0,10,0,0) : new Thickness(0,0,0,10);
        footer.Margin = upward ? new Thickness(0,0,0,8) : new Thickness(0,8,0,0);
        tiles.VerticalAlignment = upward ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        surface.CornerRadius = upward ? new CornerRadius(17,17,0,0) : new CornerRadius(0,0,17,17);
        surface.BorderThickness = upward ? new Thickness(1,1,1,0) : new Thickness(1,0,1,1);
        bool wasVisible = IsVisible && !closing;
        if (!wasVisible)
        {
            clickReadyAt = Environment.TickCount64 + Math.Max(200, app.State.OpenTime);
            openingPointer = Native.GetCursorPos(out var cursor) ? cursor : null;
            initialClickGuard = setupIcon is null;
            openingClickBlocked = false;
        }
        monitor = screen;
        IsHitTestVisible = setupIcon is null;
        appliedPlacement = true;
        Refresh(resetScroll: !IsVisible);
        closing = false;
        nint handle = new WindowInteropHelper(this).EnsureHandle();
        Native.PutWindow(handle, bounds);
        if (!IsVisible)
        {
            slide.BeginAnimation(TranslateTransform.YProperty, null);
            slide.Y = upward?Height:-Height;
            Show();
            Native.PutPanelOnTop(handle, bounds);
        }
        if (!wasVisible)
            Animate(0, app.State.OpenTime, null);
    }

    internal void ClosePanel()
    {
        if (!IsVisible || closing)
            return;
        closing = true;
        IsHitTestVisible = false;
        initialClickGuard = false;
        openingClickBlocked = false;
        clickReadyAt = 0;
        if(editing)Native.Interactive(this,false);
        editing = incomingDrag = incomingDragOutside = false;
        if (openMenu is not null)
            openMenu.IsOpen = false;
        Animate(upward?Height:-Height, app.State.CloseTime, () =>
        {
            Hide();
            closing = false;
        });
    }

    private void Animate(double target, int duration, Action? completed)
    {
        double from = slide.Y;
        slide.BeginAnimation(TranslateTransform.YProperty, null);
        slide.Y = from;
        if (duration == 0)
        {
            slide.Y = target;
            completed?.Invoke();
            return;
        }
        var animation = new DoubleAnimation(from, target, TimeSpan.FromMilliseconds(duration))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        if (completed is not null)
            animation.Completed += (_, _) => { if (closing) completed(); };
        slide.BeginAnimation(TranslateTransform.YProperty, animation, HandoffBehavior.SnapshotAndReplace);
    }
}
