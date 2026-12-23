using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Linq;
using System.Collections.Generic;
namespace MarllersShakeNLaunch;

internal sealed partial class LauncherPanel
{
    private Native.Point? trigger;
    private bool upward;
    private Guid selectionTab;
    private Guid? anchor;
    private readonly HashSet<Guid> selected=[];
    private List<ItemCategory> VisibleTabs {
        get{
            var s=app.State;
            return s.Inbox.HideEmpty && s.Categories.Count>1 && !editing
                ? s.Categories.Where(c=>c.Id!=s.Inbox.Dedicated || c.Items.Count!=0).ToList()
                : s.Categories;
        }
    }
    private void PaintSelection(){
        if(!editing || !app.State.Multi)return;
        foreach(var b in tiles.Children.OfType<Button>()){
            if(b.Tag is not Guid id)continue;
            bool on=selected.Contains(id);
            Ui.Color(b,Control.BackgroundProperty,on?"Selected":"Surface");
            b.BorderThickness=new Thickness(on?2:1);
            if(on)b.BorderBrush=Brushes.DeepSkyBlue;
            else b.ClearValue(Control.BorderBrushProperty);
        }
        footer.Text=$"{selected.Count}   ·   Ctrl + "+I18n.V("クリック","click","点击","點選")+"   /   Shift + "+
            I18n.V("ドラッグ","drag","拖动","拖曳")+"   ·   Ctrl+A    Delete    Esc    ✓";
    }
    private void InstallSelection(Grid viewport){
        var box=new Border{IsHitTestVisible=false,Visibility=Visibility.Collapsed,
            HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,
            Background=new SolidColorBrush(Color.FromArgb(45,60,180,255)),BorderBrush=Brushes.DeepSkyBlue,BorderThickness=new Thickness(1)};
        viewport.Children.Add(box);
        Point? start=null;
        PreviewMouseLeftButtonDown+=(_,e)=>{
            if(!editing || !app.State.Multi || !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) || !itemScroll.IsMouseOver)return;
            start=e.GetPosition(viewport); dragCandidate=null; CaptureMouse();e.Handled=true;
        };
        PreviewMouseMove+=(_,e)=>{
            if(start is not Point a)return;
            Rect r=new(a,e.GetPosition(viewport));
            if(r.Width<4 && r.Height<4)return;
            box.Margin=new Thickness(r.X,r.Y,0,0);box.Width=r.Width;box.Height=r.Height;
            box.Visibility=Visibility.Visible;
            selected.Clear();
            foreach(var b in tiles.Children.OfType<Button>())
                if(b.Tag is Guid id && new Rect(b.TranslatePoint(default,viewport),b.RenderSize).IntersectsWith(r))selected.Add(id);
            PaintSelection(); e.Handled=true;
        };
        LostMouseCapture+=(_,_)=>{start=null;box.Visibility=Visibility.Collapsed;};
        PreviewMouseLeftButtonUp+=(_,e)=>{
            if(start==null)return;
            if(box.Visibility!=Visibility.Visible){
                var items=Current.Items;
                int j=items.FindIndex(i=>i.Id==anchor);
                int k=tiles.Children.OfType<Button>().ToList().FindIndex(b=>new Rect(b.TranslatePoint(default,viewport),b.RenderSize).Contains(e.GetPosition(viewport)));
                if(k>=0 && k<items.Count){
                    if(j<0){j=k;anchor=items[k].Id;}
                    selected.Clear();
                    for(int a=Math.Min(j,k);a<=Math.Max(j,k);a++)selected.Add(items[a].Id);
                }
            }
            ReleaseMouseCapture();PaintSelection();e.Handled=true;
        };
        PreviewKeyDown+=(_,e)=>{
            if(app.Modal)return;
            if(e.Key==Key.Escape){
                if(start!=null)ReleaseMouseCapture();
                if(selected.Count>0){selected.Clear();PaintSelection();}else ClosePanel();
                e.Handled=true;return;
            }
            if(!editing || !app.State.Multi)return;
            if(e.Key==Key.A && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)){
                selected.UnionWith(Current.Items.Select(i=>i.Id));PaintSelection();e.Handled=true;
            }
            if(e.Key==Key.Delete && selected.Count>0){
                e.Handled=true;
                var ids=selected.ToHashSet();
                app.DuringDialog(()=>{
                    if(MessageBox.Show(this,I18n.V("選択した登録を解除しますか？元ファイルは残ります。","Remove selected entries? Original files stay intact.","移除所选项目？保留原文件。","移除所選項目？保留原始檔案。"),
                        $"Shake’n’Launch · {ids.Count}",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)
                        app.Change(s=>s.Categories.ForEach(c=>c.Items.RemoveAll(i=>ids.Contains(i.Id))));
                });
            }
        };
    }
}