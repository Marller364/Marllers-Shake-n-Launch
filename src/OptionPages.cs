using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Threading.Tasks;
using Forms=System.Windows.Forms;
using static MarllersShakeNLaunch.I18n;

namespace MarllersShakeNLaunch;
internal sealed partial class SettingsWindow
{
    private void Toggle(Panel page,string text,bool initial,Action<Settings,bool> change){
        var check=Check(text,initial);
        check.Margin=new Thickness(0,5,0,5);
        page.Children.Add(check);
        check.Click+=(_,_)=>{
            bool v=check.IsChecked==true;
            if(!app.Change(s=>change(s,v),this))check.IsChecked=!v;
        };
    }
    private FrameworkElement AreaPage(){
        var page=new StackPanel();
        var z=SettingsStore.Clone(app.State).Zone;
        void Save()=>app.Change(s=>s.Zone=z.Copy(),this);

        Toggle(page,V("マウスを置いて表示","Open on hover","悬停呼出","停留呼叫"),z.Enabled,(s,v)=>s.Zone.Enabled=z.Enabled=v);
        var hint=Ui.Text(V("モニターを選んで矢印で配置。中央の✥は自由配置。","Pick a monitor and an arrow. Use ✥ for custom placement.","选择屏幕和箭头。✥ 为自定义位置。","選擇螢幕和箭頭。✥ 為自訂位置。"),"Muted");
        hint.TextWrapping=TextWrapping.Wrap;
        var delay=RangeSlider(page,V("待機時間","Hover delay","等待时间","等待時間"),0,3000,z.Delay," ms");
        delay.ValueChanged+=(_,_)=>z.Delay=(int)delay.Value;
        delay.PreviewMouseLeftButtonUp+=(_,_)=>Save();delay.KeyUp+=(_,_)=>Save();
        var screens=Forms.Screen.AllScreens;
        var list=new ComboBox{ItemsSource=screens.Select(s=>$"{s.DeviceName}  ·  {s.Bounds.Width} × {s.Bounds.Height}").ToArray(),
            SelectedIndex=Array.FindIndex(screens,s=>s.DeviceName==z.Display.DeviceName)};
        page.Children.Add(hint); page.Children.Add(list);
        var layout=new WrapPanel{Margin=new Thickness(0,10,0,8)};
        var presets=new UniformGrid{Columns=3,Rows=3,Width=225,Height=110,Margin=new Thickness(0,0,18,0)};
        var fields=new UniformGrid{Columns=2,Width=340};
        layout.Children.Add(presets);layout.Children.Add(fields);
        page.Children.Add(layout);
        var boxes=new TextBox[4];
        var labels=new[]{"X","Y",V("幅","Width","宽","寬"),V("高さ","Height","高","高")};
        for(int k=0;k<4;k++){
            int i=k;
            var g=new StackPanel{Margin=new Thickness(3)};
            g.Children.Add(Ui.Text(labels[i]+" (px)","Muted"));
            var box=boxes[i]=new TextBox{MinWidth=70};
            var input=new DockPanel();
            var spin=new StackPanel{Width=24};
            foreach(int direction in new[]{1,-1}){
                var button=Ui.Button(direction==1?"▴":"▾",()=>Commit(i,direction));
                button.Padding=new Thickness(0);button.Height=15;button.Focusable=false;
                spin.Children.Add(button);
            }
            DockPanel.SetDock(spin,Dock.Right);input.Children.Add(spin);input.Children.Add(box);
            g.Children.Add(input);fields.Children.Add(g);
            box.LostKeyboardFocus+=(_,_)=>Commit(i);
            box.PreviewMouseWheel+=(_,e)=>{if(box.IsKeyboardFocusWithin){Commit(i,Math.Sign(e.Delta));e.Handled=true;}};
            box.PreviewKeyDown+=(_,e)=>{
                if(e.Key is Key.Enter or Key.Up or Key.Down){
                    Commit(i,e.Key==Key.Up?1:e.Key==Key.Down?-1:0);e.Handled=true;
                }
            };
        }
        void Commit(int i,int step=0){
            if(!int.TryParse(boxes[i].Text,out int n)){Sync();return;}
            n=Math.Clamp(n,0,99999)+step;
            if(n==new[]{z.X,z.Y,z.Width,z.Height}[i]){Sync();return;}
            if(i<2)z.Preset=4;
            switch(i){case 0:z.X=n;break;case 1:z.Y=n;break;case 2:z.Width=n;break;case 3:z.Height=n;break;}
            Sync();Save();
        }
        foreach(char arrow in "↖↑↗←✥→↙↓↘"){
            int i=presets.Children.Count;
            var b=Ui.Button(arrow.ToString(),()=>{z.Preset=i;Sync();Save();});
            b.FontSize=17;b.Padding=new Thickness(2);b.Margin=new Thickness(2);
            b.ToolTip=i==4?V("カスタム","Custom","自定义","自訂"):arrow.ToString();
            presets.Children.Add(b);
        }
        void Sync(){
            var b=z.Display.Bounds;z.Fit(b.Width,b.Height);
            int j=0;
            foreach(Button button in presets.Children)Ui.Color(button,Control.BackgroundProperty,j++==z.Preset?"Selected":"Surface");
            j=0;foreach(int v in new[]{z.X,z.Y,z.Width,z.Height})boxes[j++].Text=v.ToString();
        }
        list.SelectionChanged+=(_,_)=>{if(list.SelectedIndex>=0){z.Device=screens[list.SelectedIndex].DeviceName;Sync();Save();}};
        Sync();
        page.Children.Insert(0,GuideButton(4,Pick));
        void Pick(){
            using var p=new Picker(z);
            Opacity=0;Topmost=false;
            try{if(p.ShowDialog()==Forms.DialogResult.OK){Sync();Save();}}
            finally{Opacity=1;Topmost=true;Activate();}
        }
        async void Preview(){
            var w=z.Mark();try{await Task.Delay(2400);}finally{w.Close();}
        }
        page.Children.Add(Row(Ui.Button(V("画面上で領域を指定","Draw on screen","在屏幕上框选","在螢幕上框選"),Pick),
          Ui.Button(V("プレビュー","Preview","预览","預覽"),Preview),
          Ui.Button(V("初期値に戻す","Reset area","重置区域","重設區域"),()=>{app.Change(s=>s.Zone=new(),this);BuildTabs(4);})));
        Toggle(page,V("有効時に領域を常に表示（クリック透過）","Show area when enabled (click-through)","启用时显示区域（点击穿透）","啟用時顯示區域（點擊穿透）"),z.Visible,(s,v)=>s.Zone.Visible=z.Visible=v);
        var opacity=RangeSlider(page,V("領域の不透明度","Area opacity","区域不透明度","區域不透明度"),0,100,z.Opacity,"%");
        opacity.ValueChanged+=(_,_)=>z.Opacity=(int)opacity.Value;
        opacity.PreviewMouseLeftButtonUp+=(_,_)=>Save();opacity.KeyUp+=(_,_)=>Save();
        page.Children.Add(Row(Ui.Button(V("領域の色","Area color","区域颜色","區域顏色")+"  "+z.Color,()=>{
            using var picker=new Forms.ColorDialog{FullOpen=true,Color=System.Drawing.ColorTranslator.FromHtml(z.Color)};
            if(picker.ShowDialog()==Forms.DialogResult.OK){z.Color=$"#{picker.Color.R:X2}{picker.Color.G:X2}{picker.Color.B:X2}";Save();BuildTabs(4);}
        })));
        return page;
    }
    private FrameworkElement InboxPage(){
        var page=new StackPanel();
        var o=app.State.Inbox;
        page.Children.Add(GuideButton(5));
        Toggle(page,V("新しいショートカットを自動登録","Collect new shortcuts","自动添加新快捷方式","自動加入新捷徑"),o.Enabled,(s,v)=>{
            s.Inbox.Enabled=v;if(!v)s.Inbox.Baseline="";
        });
        page.Children.Add(Section(V("登録先","Destination","目标","目標")));
        var names=app.State.Categories.Select(c=>c.Name).Prepend(V("専用 Inbox","Dedicated Inbox","专用 Inbox","專用 Inbox")).ToArray();
        var dest=new ComboBox{ItemsSource=names,SelectedIndex=1+app.State.Categories.FindIndex(c=>c.Id==o.Target)};
        dest.SelectionChanged+=(_,_)=>{int i=dest.SelectedIndex;if(i>=0)app.Change(s=>s.Inbox.Target=i==0?null:s.Categories[i-1].Id,this);};
        page.Children.Add(dest);
        page.Children.Add(Section(V("検出場所（.exe を開くショートカットのみ）","Watch folders (shortcuts to .exe only)","监视文件夹（仅指向 .exe 的快捷方式）","監視資料夾（僅指向 .exe 的捷徑）")));
        Toggle(page,V("スタートメニュー","Start menu","开始菜单","開始功能表"),o.Menu,(s,v)=>s.Inbox.Menu=v);
        Toggle(page,V("デスクトップ","Desktop","桌面","桌面"),o.Desktop,(s,v)=>s.Inbox.Desktop=v);
        Toggle(page,V("同じEXE・同じ名前の重複登録を防ぐ","Skip duplicate executables and names","跳过相同程序或名称","略過相同程式或名稱"),o.Unique,(s,v)=>s.Inbox.Unique=v);
        Toggle(page,V("アンインストーラー・ヘルプなどを名前で除外","Filter uninstallers and help by name","按名称排除卸载及帮助","依名稱排除解除安裝及說明"),o.Filter,(s,v)=>s.Inbox.Filter=v);
        Toggle(page,V("空の専用 Inbox を隠す","Hide empty Inbox","隐藏空 Inbox","隱藏空 Inbox"),o.HideEmpty,(s,v)=>s.Inbox.HideEmpty=v);
        Toggle(page,V("登録先の件数を表示","Show destination count","显示目标数量","顯示目標數量"),o.Badge,(s,v)=>s.Inbox.Badge=v);
        var note=Ui.Text(V("初回は既存のリンクを記録します。監視を始める前にインストールしたアプリは「直近1時間のリンクを確認」で個別に追加できます。","The first scan records existing links. Use Review last hour to pick apps installed just before monitoring started.","首次只记录现有链接。如需导入，请使用下方按钮。","首次只記錄現有捷徑。如需匯入，請使用下方按鈕。"),"Muted");
        note.TextWrapping=TextWrapping.Wrap;page.Children.Add(note);
        var scan=Ui.Button(V("既存のショートカットを検索","Find existing shortcuts","查找已有快捷方式","搜尋現有捷徑"),()=>{});
        scan.Click+=async (_,_)=>{
            scan.IsEnabled=false;
            var roots=app.State.Inbox.Roots().Where(Directory.Exists).ToArray();
            var paths=await Task.Run(()=>InboxOptions.Scan(roots));
            scan.IsEnabled=true;if(!IsVisible)return;
            var copy=SettingsStore.Clone(app.State);
            int Count(Settings s)=>s.Categories.Sum(c=>c.Items.Count);
            InboxOptions.Collect(copy,paths,true);
            var count=Count(copy)-Count(app.State);
            if(count==0){MessageBox.Show(this,V("追加候補はありません","No new matches","没有新项目","沒有新項目"));return;}
            if(MessageBox.Show(this,V("登録しますか？","Add shortcuts?","添加快捷方式？","加入捷徑？")+$" ({count})",
              "Inbox",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes){
                app.Change(s=>InboxOptions.Collect(s,paths,true),this);BuildTabs(5);
            }
        };
        var recent=Ui.Button(V("直近1時間のリンクを確認","Review last hour","查看近一小时","查看近一小時"),()=>{});
        var results=new StackPanel();
        recent.Click+=async (_,_)=>{
            recent.IsEnabled=false;
            results.Children.Clear();
            var roots=app.State.Inbox.Roots().Where(Directory.Exists).ToArray();
            var since=DateTime.UtcNow.AddHours(-1);
            var paths=await Task.Run(()=>InboxOptions.Scan(roots).Where(path=>InboxOptions.Recent(path,since) && ShellItems.InboxTarget(path)!=null).ToArray());
            recent.IsEnabled=true;
            if(!IsVisible)return;
            var known=app.State.Categories.SelectMany(c=>c.Items).Select(i=>i.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach(var path in paths.Where(p=>!known.Contains(p))){
                var add=Ui.Button("＋  "+Path.GetFileNameWithoutExtension(path),()=>{
                    if(!File.Exists(path))return;
                    if(app.Change(s=>{
                        var unique=s.Inbox.Unique;var filter=s.Inbox.Filter;
                        var baseline=s.Inbox.Baseline;
                        s.Inbox.Unique=s.Inbox.Filter=false;
                        InboxOptions.Collect(s,[path],true);
                        s.Inbox.Unique=unique;s.Inbox.Filter=filter;s.Inbox.Baseline=baseline;
                    },this))BuildTabs(5);
                });
                add.ToolTip=path;
                results.Children.Add(Row(add));
            }
            if(results.Children.Count==0)results.Children.Add(Ui.Text(V("追加候補はありません","No new matches","没有新项目","沒有新項目")));
        };
        page.Children.Add(Row(recent,scan));page.Children.Add(results);return page;
    }
}