using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace MarllersShakeNLaunch;

internal sealed partial class SettingsWindow : Window
{
    private readonly Controller app;
    private readonly TabControl tabs = new();
    private readonly Button closeButton;
    private readonly TextBlock status = Ui.Text("", "Muted", 12);
    private readonly DispatcherTimer layoutCommit = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private (int Icon, int Gap)? pendingLayout;
    private (int Background, int Controls)? pendingOpacity;
    private Guid? selectedCategory;
    private Guid? selectedItem;

    internal SettingsWindow(Controller app)
    {
        this.app = app;
        Title = "Marller's Shake'n'Launch · " + I18n.T("オプション");
        Width = 790;
        Height = 610;
        MinWidth = 450;
        MinHeight = 380;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Ui.Init(this, app.State.LightTheme, app.State);
        var shell = new DockPanel { Margin = new Thickness(18) };
        var bottom = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var close = closeButton = new Button { Content = I18n.T("閉じる"), IsCancel = true };
        DockPanel.SetDock(close, Dock.Right);
        bottom.Children.Add(close);
        status.VerticalAlignment = VerticalAlignment.Center;
        status.TextWrapping = TextWrapping.Wrap;
        bottom.Children.Add(status);
        DockPanel.SetDock(bottom, Dock.Bottom);
        shell.Children.Add(bottom);
        shell.Children.Add(tabs);
        Content = shell;
        shell.Background = Brushes.Transparent;
        shell.MouseLeftButtonDown += (_, e) =>
        {
            if (!tabs.IsMouseOver && (e.OriginalSource is Panel || e.OriginalSource is TextBlock))
                DragMove();
        };
        layoutCommit.Tick += (_, _) => CommitLayout();
        Closing += OnClosing;
        BuildTabs(0);
        tabs.SelectionChanged+=(_,e)=>{
            if(e.Source==tabs && inboxDirty && tabs.SelectedIndex is 0 or 5)
                BuildTabs(tabs.SelectedIndex);
        };
    }

    private bool inboxDirty;
    private void OnClosing(object? sender, CancelEventArgs e) => CommitLayout();

    internal void InboxUpdated(int count)
    {
        if(tabs.SelectedIndex is 0 or 5) BuildTabs(tabs.SelectedIndex);
        else inboxDirty=true;
        status.Text=I18n.V("新規登録","New shortcuts","新增快捷方式","新增捷徑")+" +"+count;
    }

    private void BuildTabs(int selected)
    {
        Ui.Theme(this, app.State.LightTheme, app.State);
        inboxDirty=false;
        tabs.Items.Clear();
        AddTab(I18n.T("登録項目"), LibraryPage());
        AddTab(I18n.T("ジェスチャー"), GesturePage());
        AddTab(I18n.T("外観"), AppearancePage());
        AddTab(I18n.T("一般"), GeneralPage());
        AddTab(I18n.V("領域","Area","区域","區域"),AreaPage());
        AddTab(I18n.V("新規アプリ","New apps","新应用","新應用"),InboxPage());
        tabs.SelectedIndex = selected;
    }

    private void AddTab(string title, FrameworkElement content)
    {
        int index=tabs.Items.Count;
        if(index==0 || index==1){
            var wrap=new StackPanel();
            wrap.Children.Add(GuideButton(index));
            if(index==0) Toggle(wrap,I18n.V("＋で固定中に複数選択","Multiple selection while pinned (+)","固定时多选 (+)","固定時多選 (+)"),app.State.Multi,(s,v)=>s.Multi=v);
            wrap.Children.Add(content); content=wrap;
        }
        var viewer = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(1, 4, 8, 4),
            Content = content
        };
        viewer.SetResourceReference(Control.BackgroundProperty, "Surface");
        tabs.Items.Add(new TabItem
        {
            Header = title,
            Content = viewer
        });
    }

    private FrameworkElement LibraryPage()
    {
        var page = new StackPanel();
        var categories = new ListBox { Height = 110, DisplayMemberPath = nameof(ItemCategory.Name) };
        var items = new ListBox { Height = 143, DisplayMemberPath = nameof(LauncherItem.Name) };
        AutomationProperties.SetName(categories, I18n.T("カテゴリ一覧"));
        AutomationProperties.SetName(items, I18n.T("登録項目一覧"));
        categories.ItemsSource = app.State.Categories;
        ItemCategory Category() => (ItemCategory)categories.SelectedItem;
        LauncherItem Item() => (LauncherItem)items.SelectedItem;
        Button edit = Ui.Button(I18n.T("編集…"), () =>
        {
            if (app.EditItem(this, Category().Id, Item().Id))
                BuildTabs(0);
        });
        Button remove = Ui.Button(I18n.V("\u524a\u9664","Remove","\u79fb\u9664","\u79fb\u9664"), () =>
        {
            if (app.DeleteItem(Category().Id, Item().Id, this))
                BuildTabs(0);
        });
        items.SelectionChanged += (_, _) =>
        {
            if (items.SelectedItem is LauncherItem item)
                selectedItem = item.Id;
            edit.IsEnabled = remove.IsEnabled = items.SelectedItem is not null;
        };
        categories.SelectionChanged += (_, _) =>
        {
            if (categories.SelectedItem is not ItemCategory category)
                return;
            selectedCategory = category.Id;
            items.ItemsSource = category.Items;
            items.SelectedItem = category.Items.FirstOrDefault(i => i.Id == selectedItem) ?? category.Items.FirstOrDefault();
        };
        categories.SelectedItem = app.State.Categories.FirstOrDefault(c => c.Id == selectedCategory) ?? app.State.Categories[0];
        edit.IsEnabled = remove.IsEnabled = items.SelectedItem is not null;
        items.MouseDoubleClick += (_, _) =>
        {
            if (items.SelectedItem is not null && app.EditItem(this, Category().Id, Item().Id))
                BuildTabs(0);
        };

        page.Children.Add(Section(I18n.T("カテゴリ")));
        page.Children.Add(categories);
        page.Children.Add(Row(
            Ui.Button(I18n.T("追加…"), () => CategoryName(null)),
            Ui.Button(I18n.T("名称変更…"), () => CategoryName(Category())),
            Ui.Button(I18n.T("色とアイコン…"), () =>
            {
                var category = Category();
                var dialog = Ui.Dialog(I18n.T("タブの色とアイコン"), app.State.LightTheme);
                var color = dialog.Field(I18n.T("枠の色（例 #44AA77、空欄は標準）"), category.Color ?? "");
                string? presetValue = PresetIcons.Find(category.IconPath) is null ? null : category.IconPath;
                TextBox iconPath = null!;
                var presetButtons = new List<Button>();
                var presets = new WrapPanel();
                var presetLabel = Ui.Text(I18n.T("プリセットアイコン"), "Muted");
                presetLabel.Margin = new Thickness(0, 8, 0, 4);
                dialog.Fields.Children.Add(presetLabel);
                dialog.Fields.Children.Add(presets);
                void UpdatePresets()
                {
                    for (int i = 0; i < presetButtons.Count; i++)
                    {
                        bool selected = presetValue == PresetIcons.Prefix + PresetIcons.All[i].Id;
                        presetButtons[i].SetResourceReference(Control.BackgroundProperty, selected ? "Selected" : "Surface");
                        presetButtons[i].SetResourceReference(Control.BorderBrushProperty, selected ? "Accent" : "Line");
                        AutomationProperties.SetHelpText(presetButtons[i], selected ? I18n.T("選択中") : "");
                    }
                }
                foreach (var preset in PresetIcons.All)
                {
                    var button = new Button { Content = PresetIcons.Create(preset, 20), Width = 38, Height = 34,
                        Padding = new Thickness(5), Margin = new Thickness(0, 0, 4, 4), ToolTip = I18n.T(preset.Name) };
                    AutomationProperties.SetName(button, I18n.T(preset.Name));
                    button.Click += (_, _) =>
                    {
                        iconPath.Text = "";
                        presetValue = PresetIcons.Prefix + preset.Id;
                        UpdatePresets();
                    };
                    presetButtons.Add(button);
                    presets.Children.Add(button);
                }
                UpdatePresets();
                var browse = Ui.Button(I18n.T("参照…"), () =>
                {
                    var file = new Microsoft.Win32.OpenFileDialog { Filter = I18n.T("画像とアイコン|*.ico;*.png;*.jpg;*.bmp") };
                    if (Controller.ShowFileDialog(file, dialog.Window)) iconPath.Text = file.FileName;
                });
                iconPath = dialog.Field(I18n.T("画像ファイル（プリセットを使う場合は空欄）"), presetValue is null ? category.IconPath ?? "" : "", browse);
                iconPath.TextChanged += (_, _) =>
                {
                    if (!string.IsNullOrWhiteSpace(iconPath.Text)) { presetValue = null; UpdatePresets(); }
                };
                presets.Children.Add(Ui.Button(I18n.T("なし"), () => { iconPath.Text = ""; presetValue = null; UpdatePresets(); }));
                dialog.Accept(I18n.T("保存"), () => true, color);
                if (dialog.Show(this) && app.Change(s =>
                {
                    var selected = s.Categories.First(c => c.Id == category.Id);
                    selected.Color = color.Text.Trim();
                    selected.IconPath = presetValue ?? iconPath.Text.Trim();
                }, this)) BuildTabs(0);
            }),
            Ui.Button(I18n.T("削除…"), () => RemoveCategory(Category())),
            Ui.Button(I18n.T("中身ごと削除…"), () => RemoveCategoryWithItems(Category())),
            Ui.Button("↑", () => MoveCategory(-1), I18n.T("カテゴリを上へ移動")),
            Ui.Button("↓", () => MoveCategory(1), I18n.T("カテゴリを下へ移動"))));

        var info = Ui.Text(I18n.T("ランチャー上でアイコンをドラッグして順序を変更できます。カテゴリのタブへドロップすると移動します。"), "Muted", 12);
        info.TextWrapping = TextWrapping.Wrap;
        var heading = Section(I18n.T("登録項目"));
        heading.Margin = new Thickness(0, 12, 0, 6);
        page.Children.Add(heading);
        page.Children.Add(items);
        page.Children.Add(Row(Ui.Button(I18n.T("ファイル追加…"), () =>
        {
            app.SelectFiles(Category().Id, this);
            BuildTabs(0);
        }), Ui.Button(I18n.T("フォルダー追加…"), () =>
        {
            app.SelectFolder(Category().Id, this);
            BuildTabs(0);
        }), Ui.Button(StartMenuItems.MenuLabel, () =>
        {
            app.SelectStartApps(Category().Id, this);
            BuildTabs(0);
        }), edit, remove));
        page.Children.Add(info);
        return page;

        void MoveCategory(int direction)
        {
            int current = categories.SelectedIndex;
            int destination = current + direction;
            if (destination < 0 || destination >= app.State.Categories.Count)
                return;
            if (app.Change(s =>
            {
                var moved = s.Categories[current];
                s.Categories.RemoveAt(current);
                s.Categories.Insert(destination, moved);
            }, this))
                BuildTabs(0);
        }

        void CategoryName(ItemCategory? category)
        {
            var name = Ui.AskName(this, app.State.LightTheme, category is null ? I18n.T("カテゴリを追加") : I18n.T("カテゴリの名称変更"),
                category?.Name ?? "");
            if (name is null)
                return;
            if (app.State.Categories.Any(c => c.Id != category?.Id && c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                status.Text = I18n.T("同じ名前のカテゴリがあります。");
                return;
            }

            var newCategory = new ItemCategory { Name = name };
            if (app.Change(s =>
            {
                if (category is null)
                    s.Categories.Add(newCategory);
                else
                    s.Categories.First(c => c.Id == category.Id).Name = name;
            }, this))
            {
                selectedCategory = category?.Id ?? newCategory.Id;
                BuildTabs(0);
                status.Text = I18n.T("カテゴリを保存しました。");
            }
        }
    }

    private void RemoveCategory(ItemCategory category)
    {
        if (app.State.Categories.Count == 1)
        {
            status.Text = I18n.T("カテゴリは1つ以上必要です。");
            return;
        }
        var destination = app.State.Categories.First(c => c.Id != category.Id);
        string detail = category.Items.Count > 0 ? I18n.F("\n登録項目は「{0}」へ移動します。", destination.Name) : "";
        if (!Controller.Confirm(this, I18n.F("「{0}」を削除しますか？", category.Name) + detail))
            return;
        if (app.Change(s =>
        {
            var source = s.Categories.First(c => c.Id == category.Id);
            SettingsStore.AddItems(s, destination.Id, source.Items);
            s.Categories.Remove(source);
        }, this))
        {
            selectedCategory = destination.Id;
            BuildTabs(0);
            status.Text = I18n.T("カテゴリを削除しました。");
        }
    }

    private void RemoveCategoryWithItems(ItemCategory category)
    {
        if (app.State.Categories.Count == 1)
        {
            status.Text = I18n.T("カテゴリは1つ以上必要です。");
            return;
        }
        var destination = app.State.Categories.First(c => c.Id != category.Id);
        string message = I18n.F("「{0}」と登録項目 {1} 件を削除しますか？", category.Name, category.Items.Count)
            + I18n.T("\n元のファイルやフォルダーは削除されません。");
        if (!Controller.Confirm(this, message)) return;
        if (app.Change(s => s.Categories.RemoveAll(c => c.Id == category.Id), this))
        {
            selectedCategory = destination.Id;
            selectedItem = null;
            BuildTabs(0);
            status.Text = I18n.T("カテゴリと登録項目を削除しました。");
        }
    }

    private FrameworkElement GesturePage()
    {
        var page = new StackPanel();
        var enabled = Check(I18n.T("ジェスチャー検知を有効にする"), app.State.GesturesEnabled);
        var primary = Check(I18n.T("メインモニターだけで検知する"), app.State.PrimaryMonitorOnly);
        var fullscreen = Check(I18n.T("全画面アプリの使用中は検知を停止する"), app.State.BlockFullscreen);
        page.Children.Add(enabled);
        page.Children.Add(primary);
        page.Children.Add(fullscreen);
        var edge = Choice(I18n.V("シェイク検知位置", "Shake detection edge", "摇动检测位置", "搖動偵測位置"), (int)app.State.ShakeEdge,
            I18n.V("画面上端（標準）", "Top edge (default)", "屏幕顶部（默认）", "螢幕上緣（預設）"),
            I18n.V("画面下端", "Bottom edge", "屏幕底部", "螢幕下緣"),
            I18n.V("上端と下端", "Both edges", "顶部和底部", "上緣和下緣"));
        var expansion = Choice(I18n.V("展開方向", "Expansion direction", "展开方向", "展開方向"), (int)app.State.Expansion,
            I18n.V("自動（標準）", "Auto (default)", "自动（默认）", "自動（預設）"),
            I18n.V("上方向", "Upwards", "向上", "向上"),
            I18n.V("下方向", "Downwards", "向下", "向下"));
        page.Children.Add(Ui.Button(I18n.T("ジェスチャー設定を初期値に戻す"), () =>
        {
            if (app.Change(s =>
            {
                var d = new Settings();
                s.GesturesEnabled = d.GesturesEnabled; s.PrimaryMonitorOnly = d.PrimaryMonitorOnly;
                s.BlockFullscreen = d.BlockFullscreen; s.EdgeDepth = d.EdgeDepth; s.Travel = d.Travel;
                s.ShakeEdge = d.ShakeEdge; s.Expansion = d.Expansion;
                s.Reversals = d.Reversals; s.GestureTime = d.GestureTime; s.OpenTime = d.OpenTime;
                s.LeaveTime = d.LeaveTime; s.CloseTime = d.CloseTime;
                s.ExcludeLeft = d.ExcludeLeft; s.ExcludeRight = d.ExcludeRight;
            }, this)) BuildTabs(1);
        }));
        var sensitivity = new StackPanel { Margin = new Thickness(0, 10, 0, 4) };
        page.Children.Add(sensitivity);
        void UpdateProfile()
        {
            sensitivity.Children.Clear();
            var current = Presets.Match(app.State);
            var names = new[] {
                I18n.V("軽く", "Light", "轻摇", "輕搖"),
                I18n.V("標準", "Standard", "标准", "標準"),
                I18n.V("しっかり", "Deliberate", "明显摇动", "明顯搖動") };
            var descriptions = new[] {
                I18n.V("小さな振りで開く", "Opens with a shorter shake", "小幅摇动即可打开", "小幅搖動即可開啟"),
                I18n.V("普段使い向け", "Balanced for everyday use", "适合日常使用", "適合日常使用"),
                I18n.V("意図せず開きにくい", "Less likely to open accidentally", "不易误触发", "不易誤觸發") };
            sensitivity.Children.Add(Section(I18n.V("振り検知プリセット", "Shake sensitivity", "摇动灵敏度预设", "搖動靈敏度預設")));
            var row = new WrapPanel();
            for (int i = 0; i < names.Length; i++)
            {
                int id = i;
                var b = Ui.Button((current == id ? "✓ " : "") + names[id], () =>
                {
                    if (app.Change(x => Presets.Apply(x, id), this)) BuildTabs(1);
                }, names[id] + " · " + descriptions[id]);
                b.Margin = new Thickness(0, 0, 6, 5);
                b.ToolTip = descriptions[id];
                row.Children.Add(b);
            }
            sensitivity.Children.Add(row);
            var note = Ui.Text(current < 0 ? I18n.V("現在：カスタム", "Current: Custom", "当前：自定义", "目前：自訂") : descriptions[current], "Muted");
            note.TextWrapping = TextWrapping.Wrap;
            sensitivity.Children.Add(note);
        }
        UpdateProfile();
        var range = new ExclusionRange(app.State.ExcludeLeft, app.State.ExcludeRight);
        page.Children.Add(range);
        var fields = new List<(TextBox Box, int Min, int Max, Action<Settings, int> Set)>();
        Numeric(I18n.V("画面端からの検知範囲（px）", "Detection depth from edge (px)", "距屏幕边缘的检测范围（px）", "距螢幕邊緣的偵測範圍（px）"), 1, 128, app.State.EdgeDepth, (s, v) => s.EdgeDepth = v);
        Numeric(I18n.T("各方向への移動距離（px）"), 5, 250, app.State.Travel, (s, v) => s.Travel = v);
        Numeric(I18n.T("方向の反転回数"), 1, 6, app.State.Reversals, (s, v) => s.Reversals = v);
        Numeric(I18n.T("ジェスチャー受付時間（ms）"), 200, 3000, app.State.GestureTime, (s, v) => s.GestureTime = v);
        Numeric(I18n.T("出現アニメーション（ms）"), 0, 800, app.State.OpenTime, (s, v) => s.OpenTime = v);
        Numeric(I18n.T("自動収納までの待機時間（ms）"), 0, 3000, app.State.LeaveTime, (s, v) => s.LeaveTime = v);
        Numeric(I18n.T("収納アニメーション（ms）"), 0, 800, app.State.CloseTime, (s, v) => s.CloseTime = v);
        page.Children.Add(Row(Ui.Button(I18n.T("ジェスチャー設定を保存"), () =>
        {
            if (range.Left + range.Right >= 100)
            {
                status.Text = I18n.T("左右の除外範囲の合計を100%未満にしてください。");
                return;
            }
            var values = new List<int>();
            foreach (var (box, min, max, _) in fields)
            {
                if (!int.TryParse(box.Text, out int value) || value < min || value > max)
                {
                    status.Text = I18n.T("許容範囲内の整数を入力してください。");
                    box.Focus();
                    return;
                }
                values.Add(value);
            }
            if (app.Change(s =>
            {
                s.GesturesEnabled = enabled.IsChecked == true;
                s.PrimaryMonitorOnly = primary.IsChecked == true;
                s.BlockFullscreen = fullscreen.IsChecked == true;
                s.ShakeEdge = (ShakeEdges)edge.SelectedIndex;
                s.Expansion = (PanelExpansion)expansion.SelectedIndex;
                s.ExcludeLeft = range.Left;
                s.ExcludeRight = range.Right;
                for (int i = 0; i < fields.Count; i++)
                    fields[i].Set(s, values[i]);
            }, this))
            {
                UpdateProfile();
                status.Text = I18n.T("ジェスチャー設定を保存しました。");
            }
        })));
        return page;

        ComboBox Choice(string label, int selected, params string[] options)
        {
            var combo = new ComboBox { ItemsSource = options, SelectedIndex = selected, MinWidth = 160 };
            AutomationProperties.SetName(combo, label);
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            DockPanel.SetDock(combo, Dock.Right);
            row.Children.Add(combo);
            var caption = Ui.Text(label); caption.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(caption);
            page.Children.Add(row);
            return combo;
        }

        void Numeric(string label, int min, int max, int value, Action<Settings, int> set)
        {
            var box = new TextBox { Text = value.ToString(), Width = 76 };
            AutomationProperties.SetName(box, label);
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            DockPanel.SetDock(box, Dock.Right);
            row.Children.Add(box);
            var text = Ui.Text(label + "  " + min + "–" + max);
            text.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(text);
            page.Children.Add(row);
            fields.Add((box, min, max, set));
        }
    }

    private FrameworkElement AppearancePage()
    {
        var page = new StackPanel();
        page.Children.Add(ThemeControls());
        page.Children.Add(Ui.Button(I18n.T("外観を初期値に戻す"), () =>
        {
            CommitLayout();
            if (app.Change(s =>
            {
                var d = new Settings();
                s.LightTheme = d.LightTheme; s.Palette = d.Palette; s.CustomBackground = d.CustomBackground; s.CustomAccent = d.CustomAccent; s.IconSize = d.IconSize; s.GridGap = d.GridGap;
                s.PanelWidth = d.PanelWidth; s.TabPosition = d.TabPosition; s.ButtonPosition = d.ButtonPosition;
                s.TabSize = d.TabSize; s.ButtonSize = d.ButtonSize;
                s.BackgroundOpacity = d.BackgroundOpacity; s.ControlsOpacity = d.ControlsOpacity;
            }, this)) BuildTabs(2);
        }));
        var sizes = new WrapPanel { Margin = new Thickness(0, 6, 0, 8) };
        page.Children.Add(sizes);
        SizeControl(I18n.T("タブの大きさ"), app.State.TabSize, (s, v) => s.TabSize = v);
        SizeControl(I18n.T("オプションボタンの大きさ"), app.State.ButtonSize, (s, v) => s.ButtonSize = v);
        var icon = Slider(I18n.T("アイコンサイズ"), 20, 72, app.State.IconSize);
        var gap = Slider(I18n.T("グリッドの間隔"), 0, 28, app.State.GridGap);
        var backgroundOpacity = RangeSlider(page, I18n.T("背景の不透明度"), 0, 100, app.State.BackgroundOpacity, "%");
        var controlsOpacity = RangeSlider(page, I18n.T("アイコン・ボタンの不透明度"), 0, 100, app.State.ControlsOpacity, "%");
        var width = RangeSlider(page, I18n.T("ランチャーの幅"), 320, 1920, app.State.PanelWidth, "px");
        var tabPosition = RangeSlider(page, I18n.T("タブの位置"), 0, 100, app.State.TabPosition, "%");
        var buttonPosition = RangeSlider(page, I18n.T("オプションボタンの位置"), 0, 100, app.State.ButtonPosition, "%");
        width.ValueChanged += (_, _) => app.Change(s => s.PanelWidth = (int)width.Value, this);
        tabPosition.ValueChanged += (_, _) => app.Change(s => s.TabPosition = (int)tabPosition.Value, this);
        buttonPosition.ValueChanged += (_, _) => app.Change(s => s.ButtonPosition = (int)buttonPosition.Value, this);
        icon.ValueChanged += (_, _) => Preview();
        gap.ValueChanged += (_, _) => Preview();
        backgroundOpacity.ValueChanged += (_, _) => PreviewTransparency();
        controlsOpacity.ValueChanged += (_, _) => PreviewTransparency();
        return page;

        Slider Slider(string label, int min, int max, int defaultValue)
        {
            var slider = new Slider
            {
                Minimum = min, Maximum = max, Value = defaultValue, TickFrequency = 1, IsSnapToTickEnabled = true,
                Margin = new Thickness(0, 6, 0, 16)
            };
            AutomationProperties.SetName(slider, label);
            var value = Section(label + I18n.T(" ・ ") + defaultValue);
            slider.ValueChanged += (_, _) => value.Text = label + I18n.T(" ・ ") + (int)slider.Value;
            page.Children.Add(value);
            page.Children.Add(slider);
            return slider;
        }

        void Preview()
        {
            pendingLayout = ((int)icon.Value, (int)gap.Value);
            app.PreviewLayout(pendingLayout);
            layoutCommit.Stop();
            layoutCommit.Start();
        }

        void PreviewTransparency()
        {
            pendingOpacity = ((int)backgroundOpacity.Value, (int)controlsOpacity.Value);
            app.PreviewOpacity(pendingOpacity.Value.Background, pendingOpacity.Value.Controls);
            layoutCommit.Stop();
            layoutCommit.Start();
        }

        void SizeControl(string title, int current, Action<Settings, int> change)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 10, 2) };
            var label = Ui.Text(title);
            label.VerticalAlignment = VerticalAlignment.Center;
            label.Margin = new Thickness(0, 0, 4, 0);
            row.Children.Add(label);
            var buttons = new List<Button>();
            var names = new[] { I18n.T("小"), I18n.T("中"), I18n.T("大"), I18n.T("特大") };
            for (var i = 0; i < names.Length; i++)
            {
                int choice = i;
                var button = new Button { Content = names[i], Padding = new Thickness(5, 3, 5, 3), Margin = new Thickness(1, 0, 1, 0) };
                AutomationProperties.SetName(button, title + "：" + names[i]);
                button.Click += (_, _) =>
                {
                    if (app.Change(s => change(s, choice), this))
                    {
                        current = choice;
                        UpdateSelection();
                    }
                };
                buttons.Add(button);
                row.Children.Add(button);
            }
            sizes.Children.Add(row);
            UpdateSelection();

            void UpdateSelection()
            {
                for (int i = 0; i < buttons.Count; i++)
                {
                    buttons[i].SetResourceReference(Control.BackgroundProperty, i == current ? "Selected" : "Surface");
                    buttons[i].SetResourceReference(Control.BorderBrushProperty, i == current ? "Accent" : "Line");
                    AutomationProperties.SetHelpText(buttons[i], i == current ? I18n.T("選択中") : "");
                }
            }
        }
    }

    private FrameworkElement ThemeControls()
    {
        var group = new StackPanel { Margin = new Thickness(0, 2, 0, 10) };
        group.Children.Add(Section(I18n.V("テーマ", "Theme", "主题", "主題")));
        var names = new[] {
            I18n.V("ダーク", "Dark", "深色", "深色"),
            I18n.V("ライト", "Light", "浅色", "淺色"),
            I18n.V("深い青", "Deep blue", "深蓝", "深藍"),
            I18n.V("セージ", "Sage", "鼠尾草绿", "鼠尾草綠"),
            I18n.V("カスタム", "Custom", "自定义", "自訂") };
        var modes = new[] {"dark", "light", "ocean", "sage", "custom"};
        string mode = app.State.Palette.Length == 0 ? (app.State.LightTheme ? "light" : "dark") : app.State.Palette;
        var choices = new WrapPanel();
        for (int i = 0; i < modes.Length; i++)
        {
            var id = modes[i];
            var b = Ui.Button((id == mode ? "✓ " : "") + names[i], () =>
            {
                CommitLayout();
                if (app.Change(x =>
                {
                    if (id is "dark" or "light") { x.LightTheme = id == "light"; x.Palette = ""; }
                    else x.Palette = id;
                }, this)) BuildTabs(2);
            }, names[i]);
            b.Margin = new Thickness(0, 0, 6, 5);
            choices.Children.Add(b);
        }
        group.Children.Add(choices);

        var sample = new Border { Padding = new Thickness(10), CornerRadius = new CornerRadius(7), Margin = new Thickness(0, 3, 0, 6) };
        sample.SetResourceReference(Border.BackgroundProperty, "Panel");
        var example = new WrapPanel();
        var tab = Ui.Button("▔ " + I18n.V("選択中のタブ", "Selected tab", "当前选项卡", "目前分頁"), () => {});
        Ui.Color(tab, Control.BackgroundProperty, "Selected");
        tab.IsHitTestVisible = false; tab.Focusable = false;
        example.Children.Add(tab);
        var tile = Ui.Button("▣ " + I18n.V("タイル見本", "Sample tile", "磁贴预览", "磚塊預覽"), () => {});
        tile.Margin = new Thickness(6, 0, 0, 0); tile.IsHitTestVisible = false; tile.Focusable = false;
        example.Children.Add(tile);
        sample.Child = example;
        group.Children.Add(sample);

        if (mode == "custom")
        {
            var editor = new WrapPanel();
            var bg = new TextBox { Text = app.State.CustomBackground, Width = 90, Margin = new Thickness(0, 0, 8, 4) };
            var ac = new TextBox { Text = app.State.CustomAccent, Width = 90, Margin = new Thickness(0, 0, 8, 4) };
            AddColor(bg, I18n.V("背景色", "Background", "背景色", "背景色"));
            AddColor(ac, I18n.V("アクセント色", "Accent", "强调色", "強調色"));
            group.Children.Add(editor);
            group.Children.Add(Ui.Button(I18n.T("保存"), () =>
            {
                var b = bg.Text.Trim();
                var a = ac.Text.Trim();
                if (!PublicPalette.IsHex(b) || !PublicPalette.IsHex(a))
                {
                    status.Text = I18n.V("#RRGGBB形式で入力してください。", "Enter colors as #RRGGBB.", "请输入 #RRGGBB 格式的颜色。", "請輸入 #RRGGBB 格式的色碼。");
                    return;
                }
                CommitLayout();
                if (app.Change(x => { x.CustomBackground = b; x.CustomAccent = a; }, this)) BuildTabs(2);
            }));
            void AddColor(TextBox box, string label)
            {
                var column = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
                column.Children.Add(Ui.Text(label));
                AutomationProperties.SetName(box, label);
                var input = new WrapPanel();
                input.Children.Add(box);
                input.Children.Add(Ui.Button(I18n.V("色を選ぶ", "Pick color", "选择颜色", "選擇顏色"), () =>
                {
                    using var picker = new System.Windows.Forms.ColorDialog { FullOpen = true };
                    if (PublicPalette.IsHex(box.Text.Trim()))
                        picker.Color = System.Drawing.ColorTranslator.FromHtml(box.Text.Trim());
                    if (picker.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                        box.Text = $"#{picker.Color.R:X2}{picker.Color.G:X2}{picker.Color.B:X2}";
                }, label));
                column.Children.Add(input);
                editor.Children.Add(column);
            }
        }
        return group;
    }

    private static Slider RangeSlider(Panel page, string label, int min, int max, int value, string suffix)
    {
        var heading = Section(label + I18n.T(" ・ ") + value + suffix);
        var slider = new Slider { Minimum = min, Maximum = max, Value = value,
            TickFrequency = 1, IsSnapToTickEnabled = true, Margin = new Thickness(0, 6, 0, 16) };
        AutomationProperties.SetName(slider, label);
        slider.ValueChanged += (_, _) => heading.Text = label + I18n.T(" ・ ") + (int)slider.Value + suffix;
        page.Children.Add(heading);
        page.Children.Add(slider);
        return slider;
    }

    private void CommitLayout()
    {
        layoutCommit.Stop();
        var size = pendingLayout;
        var opacity = pendingOpacity;
        pendingLayout = null;
        pendingOpacity = null;
        if (size is null && opacity is null) return;
        app.Change(s =>
        {
            if (size is { } layout) { s.IconSize = layout.Icon; s.GridGap = layout.Gap; }
            if (opacity is { } alpha) { s.BackgroundOpacity = alpha.Background; s.ControlsOpacity = alpha.Controls; }
        }, this, refreshPanel: false);
        app.PreviewLayout(null);
        app.PreviewOpacity(app.State.BackgroundOpacity, app.State.ControlsOpacity);
    }

    private FrameworkElement GeneralPage()
    {
        var page = new StackPanel();
        var startup = Check(I18n.T("Windows へのサインイン時に起動する"), false);
        try { startup.IsChecked = LoginStartup.Command() is not null; }
        catch (Exception ex) when (Controller.IsHandled(ex))
        {
            startup.IsEnabled = false;
            startup.ToolTip = ex.Message;
        }
        startup.Click += (_, _) =>
        {
            bool enabled = startup.IsChecked == true;
            try
            {
                LoginStartup.Set(enabled);
                status.Text = I18n.T("自動起動の設定を保存しました。");
            }
            catch (Exception ex) when (Controller.IsHandled(ex))
            {
                startup.IsChecked = !enabled;
                Ui.Error(this, I18n.T("自動起動を変更できませんでした。"), ex);
            }
        };
        page.Children.Add(startup);
        page.Children.Add(Section(I18n.V("表示言語", "Display language", "显示语言", "顯示語言")));
        page.Children.Add(Ui.LanguageChoices(I18n.Code, code =>
        {
            if (code == I18n.Code) return;
            CommitLayout();
            if (app.Change(x => x.Language = code, this))
            {
                Title = "Marller's Shake'n'Launch · " + I18n.T("オプション");
                closeButton.Content = I18n.T("閉じる");
                status.Text = "";
            }
            BuildTabs(3);
            if (tabs.SelectedContent is ScrollViewer viewer && viewer.Content is StackPanel general)
                foreach (var child in general.Children)
                    if (child is WrapPanel languages)
                        foreach (var control in languages.Children)
                            if (control is Button b && Equals(AutomationProperties.GetName(b), I18n.Label(I18n.Code)))
                            { b.Focus(); return; }
        }));
        page.Children.Add(Section(I18n.T("登録項目と設定")));
        page.Children.Add(Row(Ui.Button(I18n.T("バックアップ…"), () =>
        {
            CommitLayout();
            if (app.Backup(this))
                status.Text = I18n.T("設定をバックアップしました。");
        }), Ui.Button(I18n.T("復元…"), () =>
        {
            CommitLayout();
            if (app.Restore(this))
            {
                BuildTabs(3);
                status.Text = I18n.T("設定を復元しました。");
            }
        })));
        return page;
    }

    private static CheckBox Check(string label, bool state) => new() { Content = label, IsChecked = state };

    private static TextBlock Section(string label)
    {
        var text = Ui.Text(label, "Ink", 14);
        text.FontWeight = FontWeights.SemiBold;
        text.Margin = new Thickness(0, 6, 0, 6);
        return text;
    }

    private static WrapPanel Row(params Button[] buttons)
    {
        var row = new WrapPanel { Margin = new Thickness(0, 8, 0, 5) };
        foreach (var button in buttons)
        {
            button.Margin = new Thickness(0, 0, 6, 4);
            row.Children.Add(button);
        }
        return row;
    }
}
