using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static MarllersShakeNLaunch.I18n;
namespace MarllersShakeNLaunch;
internal sealed partial class SettingsWindow
{
    internal Button GuideButton(int id,Action? trial=null){
        var b=Ui.Button(V("？ 使い方","? Guide","？指南","？指南"),()=>ShowGuide(id,trial));
        b.HorizontalAlignment=HorizontalAlignment.Right;
        return b;
    }
    internal void ShowGuide(int id,Action? trial){
        var t=V("使い方","Guide","指南","指南");
        var w=new Window{Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,Title=t,Width=535,Height=438,Topmost=true};
        Ui.Init(w,app.State.LightTheme,app.State);
        var p=new StackPanel{Margin=new Thickness(20)};
        w.Content=new ScrollViewer{Content=p,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        void Step(string text){
            var a=Ui.Text(text,size:14);a.TextWrapping=TextWrapping.Wrap;a.Margin=new Thickness(0,7,0,7);p.Children.Add(a);
        }
        void Picture(params string[] parts){
            var line=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,8,0,12)};
            foreach(var part in parts){
                var label=Ui.Text(part,size:18);
                var tile=new Border{CornerRadius=new CornerRadius(7),Margin=new Thickness(3),Padding=new Thickness(10,7,10,7),Child=label};
                if(part!="→")Ui.Color(tile,Border.BackgroundProperty,"Selected");
                line.Children.Add(tile);
            }
            p.Children.Add(line);
        }
        if(id==0){
            Picture("＋","→","Ctrl + ☑ ☑","→","📁");
            Step(V("① 複数選択をオンにし、ランチャーの＋で固定します。右クリックで個別編集できます。","1. Enable multiple selection, pin with +. Right-click to edit one item.","① 启用多选，按 + 固定。右键编辑单项。","① 啟用多選，按 + 固定。右鍵編輯單項。"));
            Step(V("② Ctrl＋クリックで追加・解除。Shift＋クリックで連続選択、Shift＋ドラッグで矩形選択。","2. Ctrl-click toggles items. Shift-click for a range or Shift-drag for a rectangle.","② Ctrl 点击切换，Shift 点击连续选择，Shift 拖动框选。","② Ctrl 點選切換，Shift 點選連續選取，Shift 拖曳框選。"));
            Step(V("③ 選択したアイコンをタブへドラッグ。Ctrl+A で全選択、Esc で解除。Delete は登録だけを削除します。","3. Drag your selection to a tab. Ctrl+A selects all, Esc clears, Delete removes entries only.","③ 拖到选项卡。Ctrl+A 全选，Esc 取消，Delete 仅移除条目。","③ 拖到分頁。Ctrl+A 全選，Esc 取消，Delete 僅移除項目。"));
        }else if(id==5){
            Picture(".lnk","→","Inbox","→","📁");
            Step(V("① 登録先と監視場所を選び、自動登録をオンにします。初回は既存のリンクを記録するだけです。","1. Choose folders and destination, then enable collection. The first scan records existing links only.","① 选择位置和目标，再开启自动添加。首次只记录已有链接。","① 選擇位置和目標，再開啟自動加入。首次只記錄現有捷徑。"));
            Step(V("② 実在する .exe を開くショートカットだけが対象です。専用 Inbox は最初の追加時に作成されます。既存分は検索ボタンから追加できます。","2. Only shortcuts to existing .exe files are collected. Inbox appears on first use. Use Find to include existing shortcuts.","② 只收集指向现有 .exe 的快捷方式。搜索可导入已有快捷方式。","② 僅收集指向現有 .exe 的捷徑。搜尋可匯入現有捷徑。"));
            Step(V("③ ＋で固定して別のタブへドラッグ。削除した登録は同じパスから自動追加されません。","3. Pin with + and drag to another tab. Removed paths are not collected again automatically.","③ 按 + 固定后拖到其他标签。已移除路径不会自动恢复。","③ 按 + 固定後拖到其他分頁。已移除路徑不會自動恢復。"));
        }else if(id==1){
            Picture("↑","→","↔","→","▦");
            Step(V("① 選択した画面端に触れて左右に振ります。上端・下端・両端を選べます。緑の範囲と感度を調整します。","1. Touch the selected edge and shake sideways. Choose top, bottom or both. Adjust the green zone and sensitivity.","① 触碰所选屏幕边缘后左右晃动。可选顶部、底部或两端，调整绿色范围和灵敏度。","① 碰到所選螢幕邊緣後左右晃動。可選上緣、下緣或兩端，調整綠色範圍和靈敏度。"));
            Step(V("展開方向は自動が標準です。下端では上に開き、タブが下に来ます。","Auto is the default: at the bottom edge the panel opens upwards with tabs at the bottom.","默认自动：从底部向上展开，标签位于底部。","預設自動：從下緣向上展開，分頁位於底部。"));
            Step(V("② 振らずに開くには「領域」を有効にします。両方を併用できます。","2. Enable Area to hover instead. Both modes can be used together.","② 启用区域即可悬停打开。两种模式可同时使用。","② 啟用區域即可停留開啟。兩種模式可同時使用。"));
        }else{
            Picture("↖  ↑  ↗","→","▧  ↘","→","Enter");
            Step(V("① モニターを選び、矢印で位置を指定。X・Y は画面左上からの距離です。幅・高さも px で設定できます。","1. Pick a display and an arrow preset. X and Y start at the top left. Enter size in pixels.","① 选择屏幕和箭头预设。X、Y 从左上角计算，尺寸用像素。","① 選擇螢幕和箭頭預設。X、Y 從左上角計算，尺寸用像素。"));
            Step(V("② 画面上でドラッグして選択。内側で移動、辺で伸縮。矢印で1px、Shift併用で10px移動。Enterで決定、Escで取消。","2. Drag to draw. Move inside or resize edges. Arrows move 1 px, Shift moves 10. Enter accepts, Esc cancels.","② 拖动框选，内部移动，边缘缩放。方向键移动 1px，Shift 加速至 10px。Enter 确认，Esc 取消。","② 拖曳框選，內部移動，邊緣縮放。方向鍵移動 1px，Shift 加速至 10px。Enter 確認，Esc 取消。"));
            Step(V("③ 色と不透明度をプレビューして呼び出しをオンにします。常時表示をオフにしても検知できます。","3. Preview color and opacity, then enable hover. Hidden areas still work.","③ 预览颜色和不透明度后启用悬停。隐藏区域仍有效。","③ 預覽顏色和不透明度後啟用停留。隱藏區域仍有效。"));
        }
        var close=Ui.Button(V("閉じる","Close","关闭","關閉"),()=>w.Close());close.IsCancel=true;
        var actions=Row(close);
        if(trial!=null)actions.Children.Add(Ui.Button(V("実際に領域を指定してみる","Try drawing an area","试着框选区域","試著框選區域"),()=>w.DialogResult=true));
        p.Children.Add(actions);
        if(w.ShowDialog()==true)trial?.Invoke();
    }
}