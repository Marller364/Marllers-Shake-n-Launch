using System;
using System.Drawing;
using System.Windows.Forms;
namespace MarllersShakeNLaunch;

internal sealed class Picker : Form
{
    private Rectangle r,original;
    private Point? down;
    private int mode;
    private readonly Zone zone;
    private readonly string hint=I18n.V("ドラッグで範囲指定・辺で調整・内部で移動","Drag to draw · resize edges · drag inside to move","拖动框选，拖边调整，内部移动","拖曳框選，拖邊調整，內部移動");
    internal Picker(Zone z){
        zone=z; FormBorderStyle=FormBorderStyle.None; StartPosition=FormStartPosition.Manual;
        AutoScaleMode=AutoScaleMode.None; Bounds=z.Display.Bounds;
        ShowInTaskbar=false; TopMost=true; DoubleBuffered=true; BackColor=Color.Black;Opacity=.62;
        var b=z.Fit(Width,Height);
        r=new(b.Left,b.Top,b.Width,b.Height);
        Shown+=(_,_)=>{Bounds=z.Display.Bounds;Activate();};
    }
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        g.FillRectangle(Brushes.SteelBlue,r);
        g.DrawRectangle(Pens.White,r);
        foreach(int x in new[]{r.Left,r.Right})
            foreach(int y in new[]{r.Top,r.Bottom})g.FillRectangle(Brushes.White,x-3,y-3,7,7);
        string line=$"{hint}    |    Enter ✓    Esc ×    |    X {r.X}    Y {r.Y}    {r.Width} × {r.Height} px";
        var size=g.MeasureString(line,Font);
        float tx=Math.Max(2,(Width-size.Width)/2),ty=r.Top<Height/2?Height-size.Height-32:22;
        g.FillRectangle(Brushes.MidnightBlue,tx-8,ty-6,size.Width+16,size.Height+12);
        g.DrawString(line,Font,Brushes.White,tx,ty);
    }
    private int Hit(Point p){
        if(!Rectangle.Inflate(r,5,5).Contains(p))return 0;
        if(r.Contains(p) && (r.Width<12 || r.Height<12))return 16;
        int m=(Math.Abs(p.X-r.Left)<5?1:Math.Abs(p.X-r.Right)<5?2:0) |
              (Math.Abs(p.Y-r.Top)<5?4:Math.Abs(p.Y-r.Bottom)<5?8:0);
        return m==0?16:m;
    }
    protected override void OnMouseDown(MouseEventArgs e){
        if(e.Button!=MouseButtons.Left)return;
        if(e.Clicks==2){Accept();return;}
        down=e.Location;original=r;mode=Hit(e.Location);Capture=true;
    }
    protected override void OnMouseUp(MouseEventArgs e){down=null;Capture=false;}
    private void MoveBy(int dx,int dy){
        r.X=Math.Clamp(original.X+dx,0,Width-r.Width);r.Y=Math.Clamp(original.Y+dy,0,Height-r.Height);
        if(down!=null && r.Left<5)r.X=0;else if(down!=null && Width-r.Right<5)r.X=Width-r.Width;
        if(down!=null && r.Top<5)r.Y=0;else if(down!=null && Height-r.Bottom<5)r.Y=Height-r.Height;
        Invalidate();
    }
    protected override void OnMouseMove(MouseEventArgs e){
        if(down is not Point a){
            Cursor=Hit(e.Location) switch{16=>Cursors.SizeAll,1 or 2=>Cursors.SizeWE,4 or 8=>Cursors.SizeNS,5 or 10=>Cursors.SizeNWSE,6 or 9=>Cursors.SizeNESW,_=>Cursors.Cross};return;
        }
        if(mode==16){MoveBy(e.X-a.X,e.Y-a.Y);return;}
        int x=Math.Clamp(e.X,0,Width),y=Math.Clamp(e.Y,0,Height);
        int l=mode==0?a.X:(mode&1)!=0?x:original.Left;
        int t=mode==0?a.Y:(mode&4)!=0?y:original.Top;
        int u=mode==0 || (mode&2)!=0?x:original.Right;
        int v=mode==0 || (mode&8)!=0?y:original.Bottom;
        r=new(Math.Min(Width-1,Math.Min(l,u)),Math.Min(Height-1,Math.Min(t,v)),Math.Max(1,Math.Abs(u-l)),Math.Max(1,Math.Abs(v-t)));
        Invalidate();
    }
    private void Accept(){
        zone.X=r.X;zone.Y=r.Y;zone.Width=r.Width;zone.Height=r.Height;zone.Preset=4;
        DialogResult=DialogResult.OK;
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys key){
        int step=(key&Keys.Shift)!=0?10:1;
        original=r;
        switch(key&Keys.KeyCode){
            case Keys.Enter:Accept();break;
            case Keys.Escape:DialogResult=DialogResult.Cancel;break;
            case Keys.Left:MoveBy(-step,0);break;
            case Keys.Right:MoveBy(step,0);break;
            case Keys.Up:MoveBy(0,-step);break;
            case Keys.Down:MoveBy(0,step);break;
            default:return base.ProcessCmdKey(ref msg,key);
        }
        return true;
    }
}