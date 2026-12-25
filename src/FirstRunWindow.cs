using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace MarllersShakeNLaunch;

/// <summary>Two-page, offline first-run setup. No files, registry values, or application settings are changed here.</summary>
internal sealed class FirstRunWindow : Window
{
    public int IconChoice { get; private set; }
    public int GesturePreset { get; private set; }
    public new string Language { get; private set; }
    public Action<int?>? PreviewIconSize { get; set; }

    private readonly bool replay;
    internal bool OptionsRequested {get; private set;}
    private bool tutorial;
    private FrameworkElement? restoreFocus;
    private readonly DockPanel page = new() { Margin = new Thickness(20) };
    private StackPanel body = null!;
    private WrapPanel actions = null!;
    private readonly int previewGap;
    private readonly string[] glyphs = ["\uE8A5", "\uE8B7", "\uE70F"];

    internal FirstRunWindow(Settings source, bool tutorialOnly = false)
    {
        Language = I18n.Code;
        IconChoice = source.IconSize;
        previewGap = source.GridGap;
        GesturePreset = Presets.Match(source);
        replay = tutorial = tutorialOnly;
        Ui.Init(this, source.LightTheme, source);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        MaxWidth = Math.Max(250, SystemParameters.WorkArea.Width - 20);
        MaxHeight = Math.Max(210, SystemParameters.WorkArea.Height - 20);
        Width = Math.Min(640, MaxWidth);
        Height = Math.Min(620, MaxHeight);
        MinWidth = Math.Min(340, MaxWidth);
        MinHeight = Math.Min(260, MaxHeight);
        Content = page;
        Draw();
        Loaded += (_, _) => { if (!tutorial) PreviewIconSize?.Invoke(IconChoice); };
    }

    private string L(string ja, string en, string hans, string hant)
    {
        string tag = Language.ToLowerInvariant();
        if (tag.StartsWith("ja", StringComparison.Ordinal)) return ja;
        if (!tag.StartsWith("zh", StringComparison.Ordinal)) return en;
        return tag.Contains("hant") || tag.EndsWith("-tw") || tag.EndsWith("-hk") || tag.EndsWith("-mo") ? hant : hans;
    }

    private void Draw(string? focus = null)
    {
        restoreFocus = null;
        Title = "Shake’n’Launch · " + (tutorial ? L("使い方","Quick guide","使用指南","使用指南") :
            L("初期設定","First-time setup","初始设置","初始設定"));
        page.Children.Clear();
        actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0,12,0,0) };
        DockPanel.SetDock(actions, Dock.Bottom);
        page.Children.Add(actions);
        body = new StackPanel { Margin = new Thickness(0,0,10,4) };
        page.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = body });
        if (tutorial) Guide(); else Setup(focus);
        restoreFocus?.Focus();
    }

    private TextBlock Text(string s, int size = 14, bool heading = false)
    {
        var t = Ui.Text(s, heading ? "Ink" : "Muted", size);
        t.TextWrapping = TextWrapping.Wrap;
        t.FontWeight = heading ? FontWeights.SemiBold : FontWeights.Normal;
        t.Margin = new Thickness(0, heading ? 9 : 3, 0, 5);
        return t;
    }

    private void Foot(string label, Action action, bool primary = false)
    {
        var b = Ui.Button(label, action, label);
        b.Margin = new Thickness(4,3,0,3);
        b.IsDefault = primary;
        actions.Children.Add(b);
    }

    private void Setup(string? focus)
    {
        body.Children.Add(Text(L("自分に合う操作を選ぶ","Make the launcher yours","选择适合你的操作方式","選擇適合你的操作方式"),22,true));
        body.Children.Add(Text(L("言語","Language","语言","語言"),15,true));
        var langs = Ui.LanguageChoices(Language, code =>
        {
            if (code == Language) return;
            Language = code;
            Draw("language");
        });
        body.Children.Add(langs);
        if (focus == "language")
            foreach (Button b in langs.Children)
                if (Equals(AutomationProperties.GetName(b), I18n.Label(Language))) { restoreFocus = b; break; }

        body.Children.Add(Text(L("アイコンの大きさ","Icon size","图标大小","圖示大小"),15,true));
        var iconOptions = new WrapPanel();
        body.Children.Add(iconOptions);
        int[] sizes = [28,36,48];
        string[] titles = [L("小","Small","小","小"),L("標準","Standard","标准","標準"),L("大","Large","大","大")];
        for (int i=0;i<sizes.Length;i++)
        {
            int n = sizes[i];
            Choice(iconOptions, titles[i], n == IconChoice, "size", "size" + n, focus, () =>
            {
                IconChoice = n;
                PreviewIconSize?.Invoke(n);
                Draw("size" + n);
            });
        }
        if (Array.IndexOf(sizes,IconChoice) < 0)
            body.Children.Add(Text(L("現在：カスタム","Current: Custom","当前：自定义","目前：自訂") + " (" + IconChoice + ")",12));
        body.Children.Add(Text(L("ランチャーのタイル見本","Launcher tile preview","启动器磁贴预览","啟動器方塊預覽"),12));
        TilePreview();

        body.Children.Add(Text(L("振り検知","Shake detection","晃动检测","晃動偵測"),15,true));
        var gestures = new WrapPanel();
        body.Children.Add(gestures);
        string[] names = [L("軽く","Light","轻微","輕微"), L("標準","Standard","标准","標準"), L("しっかり","Deliberate","大幅","大幅")];
        for (int i=0;i<names.Length;i++)
        {
            int index=i;
            Choice(gestures,names[i],GesturePreset == index,"gesture","gesture"+index,focus,
                () => { GesturePreset=index; Draw("gesture"+index); });
        }
        string description = GesturePreset switch
        {
            0 => L("小さく振るだけで開きます。","Opens with a shorter shake.","轻轻晃动即可打开。","輕輕晃動即可開啟。"),
            1 => L("普段使いに向いたバランスです。","Balanced for everyday use.","适合日常使用。","適合日常使用。"),
            2 => L("大きめに振って開くので、誤って開きにくくなります。","Requires a wider shake to avoid opening by accident.","需要更大幅度地晃动，减少误触。","需要較大幅度的晃動，減少誤觸。"),
            _ => L("現在のカスタム値を維持します。","Your existing custom values will be kept.","将保留当前自定义设置。","保留目前的自訂設定。")
        };
        body.Children.Add(Text(description));
        Foot(L("使い方をスキップ","Skip guide","跳过指南","略過指南"),() => DialogResult=true);
        Foot(L("次へ：使い方","Next: quick guide","下一步：使用指南","下一步：使用指南"),() => { tutorial=true; PreviewIconSize?.Invoke(null); Draw(); },true);
    }

    private void Choice(WrapPanel group, string label, bool selected, string name, string token, string? focus, Action set)
    {
        var option = new RadioButton { Content = label, IsChecked = selected, GroupName = name,
            Margin = new Thickness(0,2,16,5), Padding = new Thickness(3), VerticalContentAlignment = VerticalAlignment.Center };
        option.SetResourceReference(Control.ForegroundProperty,"Ink");
        AutomationProperties.SetName(option,label);
        option.Checked += (_, _) => set();
        group.Children.Add(option);
        if (focus == token) restoreFocus = option;
    }

    private void TilePreview()
    {
        // Same tile height, label margin, icon extent and padding as LauncherPanel.MakeTile.
        var row = new WrapPanel { IsHitTestVisible=false, Focusable=false };
        string[] names = [L("メモ","Notes","笔记","筆記"), L("フォルダー","Folder","文件夹","資料夾"), L("作業","Work","工作","工作")];
        for (int i=0;i<names.Length;i++)
            row.Children.Add(LauncherPanel.PreviewTile(names[i], glyphs[i], IconChoice, previewGap));
        body.Children.Add(row);
    }

    private void Guide()
    {
        body.Children.Add(Text(L("使い方は2ステップ","Two steps to get started","两步开始使用","兩步開始使用"),22,true));
        body.Children.Add(Text(L("1. 上端に触れて、左右に振る","1. Touch the top edge, then shake sideways","1. 触碰屏幕上边缘，再左右晃动","1. 碰到螢幕上緣，再左右晃動"),16,true));
        body.Children.Add(Diagram(true));
        body.Children.Add(Text(L("マウスポインターを画面の上端中央に当ててから、上端に沿って左右に振ると開きます。",
            "Move the pointer to the middle of the screen’s top edge, then shake it left and right along that edge.",
            "将鼠标指针移到屏幕上边缘的中间，再沿边缘左右晃动即可打开启动器。",
            "將滑鼠游標移到螢幕上緣中央，再沿著上緣左右晃動即可開啟啟動器。")));
        body.Children.Add(Text(L("オプションで下端や両端に変更できます。", "In Options you can switch to the bottom edge or both edges.", "可在设置中改为底部或两端。", "可在選項中改為下緣或兩端。")));
        body.Children.Add(Text(L("2. ＋で固定してからファイルをドロップ",
            "2. Press + to keep it open, then drop a file",
            "2. 点击 + 固定面板，再拖入文件",
            "2. 按下 + 固定面板，再拖入檔案"),16,true));
        body.Children.Add(Diagram(false));
        body.Children.Add(Text(L("ランチャーの「＋」を押すと追加モードになり、マウスを離しても閉じません。エクスプローラーからファイルやショートカットをドロップし、登録が終わったら「✓」で追加モードを終了します。元のファイルは移動しません。",
            "Press + on the launcher to enter Add mode and keep it open when the pointer leaves. Drop a file or shortcut from File Explorer, then press ✓ to leave Add mode. The original file stays where it is.",
            "点击启动器上的「+」进入添加模式。移开鼠标时，面板不会关闭。从文件资源管理器拖入文件或快捷方式，然后点击「✓」退出添加模式。原文件不会移动。",
            "按下啟動器上的「+」進入新增模式。移開滑鼠時，面板不會關閉。從檔案總管拖入檔案或捷徑，再按「✓」退出新增模式。原始檔案不會移動。")));
        body.Children.Add(Text(L("慣れたら", "Once you’re ready", "熟悉之后", "熟悉之後"),15,true));
        body.Children.Add(Text(L(
            "・タブを増やす：オプションの「登録項目」で「カテゴリを追加」。",
            "• Add a tab: In Options → Items, choose Add category.",
            "• 添加选项卡：打开“选项 → 已添加项目”，选择“添加分类”。",
            "• 新增分頁：開啟「選項 → 已加入的項目」，選擇「新增分類」。")));
        body.Children.Add(Text(L(
            "・タブを切り替える：タブをクリックするか、パネル上でマウスホイールを回す。",
            "• Switch tabs: Click a tab or scroll the mouse wheel over the launcher panel.",
            "• 切换选项卡：点击标签，或在启动器面板上滚动鼠标滚轮。",
            "• 切換分頁：點選分頁，或在啟動器面板上滾動滑鼠滾輪。")));
        body.Children.Add(Text(L("オプションでもっと便利に","More in Options","更多选项","更多選項"),17,true));
        body.Children.Add(Text(L(
          "「領域」でマウスを置くだけの呼び出しを、「新規アプリ」で新しいショートカットの自動登録を有効にできます。「登録項目」で複数選択を設定し、＋で固定して Ctrl＋クリックや Shift＋ドラッグを試しましょう。各設定の「？ 使い方」に図解があります。",
          "Enable hover activation in Area or automatic shortcut collection in New apps. Enable multiple selection in Items, press + and try Ctrl-click or Shift-drag. Open ? Guide on each page for illustrated steps.",
          "在“区域”启用悬停，在“新应用”自动收集新快捷方式。在项目页开启多选，按 + 后用 Ctrl 点击或 Shift 拖动。各页的“？指南”提供图解。",
          "在「區域」啟用停留呼叫，在「新應用」自動收集新捷徑。在項目頁開啟多選，按 + 後用 Ctrl 點選或 Shift 拖曳。各頁的「？指南」提供圖解。")));
        Foot(L("オプションを開く","Open options","打开选项","開啟選項"),()=> { OptionsRequested=true; DialogResult=true; });
        if (!replay) Foot(L("戻る","Back","返回","返回"),() => { tutorial=false; Draw(); PreviewIconSize?.Invoke(IconChoice); });
        Foot(L("閉じて試す","Close and try it","关闭并试用","關閉並試用"),() => DialogResult=true,true);
    }

    private FrameworkElement Diagram(bool edge)
    {
        // Static, text-free vector artwork; no animation, network or image decoding.
        var c=new Canvas { Width=270, Height=68, ClipToBounds=true, Focusable=false, IsHitTestVisible=false };
        void Shape(string data,string color,double width=2,bool fill=false)
        {
            var path=new System.Windows.Shapes.Path { Data=Geometry.Parse(data),StrokeThickness=width,
                StrokeLineJoin=PenLineJoin.Round,StrokeEndLineCap=PenLineCap.Round,StrokeStartLineCap=PenLineCap.Round };
            path.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,color);
            if (fill) path.SetResourceReference(System.Windows.Shapes.Shape.FillProperty,color);
            c.Children.Add(path);
        }
        if (edge)
        {
            Shape("M14,59 L14,8 254,8 254,59","Line",3);
            Shape("M78,8 L192,8","Accent",4);
            Shape("M128,51 L128,18 M122,25 L128,18 134,25","Ink");
            Shape("M76,27 L111,27 M76,27 L84,21 M76,27 L84,33 M147,27 L183,27 M183,27 L175,21 M183,27 L175,33","Accent",3);
            Shape("M129,37 L131,55 136,50 142,53 Z","Ink",1,true);
        }
        else
        {
            Shape("M20,20 L41,20 47,26 70,26 70,55 20,55 Z","Ink");
            Shape("M84,38 L136,38 M127,30 L136,38 127,46","Accent",3);
            Shape("M152,13 L251,13 251,58 152,58 Z","Ink");
            Shape("M160,23 L182,23 182,48 160,48 Z M192,23 L214,23 214,48 192,48 Z","Accent");
            Shape("M227,35 L240,35 M234,28 L234,42","Accent",3);
        }
        return new Viewbox { Child=c, Height=62, MaxWidth=270, HorizontalAlignment=HorizontalAlignment.Left, Stretch=Stretch.Uniform };
    }
}


