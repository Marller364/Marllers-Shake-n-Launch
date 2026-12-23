using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Screen=System.Windows.Forms.Screen;

namespace MarllersShakeNLaunch;

internal sealed class Zone
{
    public bool Enabled {get;set;}
    public bool Visible {get;set;}
    public string Device {get;set;}="";
    public int X {get;set;}
    public int Y {get;set;}
    public int Width {get;set;}=160;
    public int Height {get;set;}=5;
    public int Preset {get;set;}=1;
    public int Delay {get;set;}=300;
    public string Color {get;set;}="#58BFFF";
    public int Opacity {get;set;}=30;
    internal Zone Copy()=>(Zone)MemberwiseClone();
    internal Screen Display=>Screen.AllScreens.FirstOrDefault(s=>s.DeviceName==Device)??Screen.PrimaryScreen!;
    internal Native.Rect Fit(int w,int h)
    {
        Width=Math.Clamp(Width,1,w); Height=Math.Clamp(Height,1,h);
        if(Preset is >=0 and <9 && Preset!=4){
            X=(w-Width)*(Preset%3)/2; Y=(h-Height)*(Preset/3)/2;
        }
        X=Math.Clamp(X,0,w-Width); Y=Math.Clamp(Y,0,h-Height);
        return new(X,Y,X+Width,Y+Height);
    }
    internal Native.Rect Bounds()
    {
        var b=Display.Bounds;
        var r=((Zone)MemberwiseClone()).Fit(b.Width,b.Height);
        return new(b.X+r.Left,b.Y+r.Top,b.X+r.Right,b.Y+r.Bottom);
    }
    internal Window Mark()
    {
        var r=Bounds();
        var w=new Window {WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
          ShowInTaskbar=false,ShowActivated=false,Topmost=true,AllowsTransparency=true,
          Background=(Brush)new BrushConverter().ConvertFromString(Color)!,
          Opacity=Opacity/100d,Width=1,Height=1,Left=r.Left,Top=r.Top};
        w.SourceInitialized+=(_,_)=>Native.Transparent(w);
        w.Show();
        Native.PutWindow(new WindowInteropHelper(w).Handle,r);
        return w;
    }
}
internal sealed class InboxOptions
{
    public bool Enabled {get;set;}
    public bool Menu {get;set;}=true;
    public bool Desktop {get;set;}
    public bool Filter {get;set;}=true;
    public bool Unique {get;set;}=true;
    public bool Badge {get;set;}=true;
    public bool HideEmpty {get;set;}=true;
    public Guid? Target {get;set;}
    public Guid? Dedicated {get;set;}
    public string Baseline {get;set;}="";
    public List<string> Seen {get;set;}=[];
    internal string Key=>$"{Enabled}/{Menu}/{Desktop}";
    internal IEnumerable<string> Roots()
    {
        if(Menu){yield return Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            yield return Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms);}
        if(Desktop){yield return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            yield return Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);}
    }
    internal static string[] Scan(string[] roots)
    {
        var found=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var root in roots)
        {
            try {
                foreach(var f in Directory.EnumerateFiles(root,"*.lnk",new EnumerationOptions{
                    RecurseSubdirectories=true,IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint}))
                    found.Add(f);
            } catch(IOException){} catch(UnauthorizedAccessException){}
        }
        return found.OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).ToArray();
    }
    // Recency is used only while taking the initial snapshot or on explicit request.
    internal static bool Recent(string path,DateTime since)
    {
        try { return File.GetCreationTimeUtc(path)>=since || File.GetLastWriteTimeUtc(path)>=since; }
        catch(IOException){return false;}
        catch(UnauthorizedAccessException){return false;}
    }
    internal static void Collect(Settings s,string[] paths,bool all=false,DateTime? since=null)
    {
        static bool Under(string path,Environment.SpecialFolder folder){
            var root=Environment.GetFolderPath(folder);
            return root.Length>0 && path.StartsWith(Path.TrimEndingDirectorySeparator(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
        }
        var o=s.Inbox;
        var seen=new HashSet<string>(o.Seen,StringComparer.OrdinalIgnoreCase);
        var existing=s.Categories.SelectMany(c=>c.Items).ToArray();
        var known=existing.Select(i=>i.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names=existing.Select(i=>i.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var candidates=new List<(string Path,string Target,bool HasArguments)>();
        foreach(string path in paths)
        {
            bool fresh=seen.Add(path);
            if(!all && !fresh)continue;
            if(!all && o.Baseline!=o.Key){
                // Changing one source must not swallow new links in an already monitored source.
                bool prior=o.Baseline switch {
                    "True/True/False"=>Under(path,Environment.SpecialFolder.Programs) || Under(path,Environment.SpecialFolder.CommonPrograms),
                    "True/False/True"=>Under(path,Environment.SpecialFolder.DesktopDirectory) || Under(path,Environment.SpecialFolder.CommonDesktopDirectory),
                    "True/True/True"=>true,
                    _=>false
                };
                if(!prior && !(since.HasValue && Recent(path,since.Value)))continue;
            }
            var name=Path.GetFileNameWithoutExtension(path);
            if(o.Filter && System.Text.RegularExpressions.Regex.IsMatch(name,
                "unins|remove |readme|help|manual|アンインストール|ヘルプ|説明書|卸载|解除安裝|帮助|說明|说明",System.Text.RegularExpressions.RegexOptions.IgnoreCase))continue;
            if(known.Contains(path) || ShellItems.InboxTarget(path) is not { } link)continue;
            candidates.Add((path,link.Target,link.HasArguments));
        }
        var added=new List<LauncherItem>();
        var executables=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if(o.Unique && candidates.Count>0){
            foreach(var item in existing)
                if(ShellItems.InboxTarget(item.Path) is { } target)executables.Add(target.Target);
        }
        // Prefer a normal launch over a special mode pointing at the same executable.
        foreach(var candidate in candidates.OrderBy(i=>i.HasArguments)){
            string name=Path.GetFileNameWithoutExtension(candidate.Path);
            if(!known.Add(candidate.Path))continue;
            if(o.Unique && (executables.Contains(candidate.Target) || names.Contains(name)))continue;
            names.Add(name);
            executables.Add(candidate.Target);
            added.Add(ShellItems.Create(candidate.Path));
        }
        o.Seen=seen.ToList(); o.Baseline=o.Key;
        if(added.Count==0)return;
        var dest=s.Categories.FirstOrDefault(c=>c.Id==(o.Target??o.Dedicated));
        if(dest==null){
            dest=new ItemCategory{Name="Inbox"};
            for(int n=2;s.Categories.Any(c=>c.Name==dest.Name);n++)dest.Name="Inbox "+n;
            s.Categories.Add(dest); o.Dedicated=dest.Id;
        }
        SettingsStore.AddItems(s,dest.Id,added);
    }
}
internal sealed partial class Controller
{
    private long? entered;
    private bool fired;
    private Native.Rect area;
    private Window? marker;
    private string watchKey="";
    private readonly List<FileSystemWatcher> watchers=[];
    private long due;
    private DateTime snapshotStart;
    private long reconcileAt;
    private readonly Func<InboxOptions,IEnumerable<string>> inboxRoots;
    private string[] RootsFor(InboxOptions o)=>inboxRoots(o).Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    private Task<string[]>? scanning;
    private void Signal()=>Interlocked.Exchange(ref due,Environment.TickCount64+850);
    private void StopFeatures()
    {
        foreach(var w in watchers)w.Dispose();
        watchers.Clear(); scanning=null; Interlocked.Exchange(ref due,0);
        marker?.Close(); marker=null;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged-=DisplayChanged;
    }
    private void DisplayChanged(object? sender,EventArgs e)=>application.Dispatcher.BeginInvoke(new Action(()=>{
        if(!disposed)ConfigureFeatures(true);
    }));
    private string? zoneState;
    private void ConfigureFeatures(bool force=false)
    {
        var z=State.Zone;
        string stamp=System.Text.Json.JsonSerializer.Serialize(z);
        if(force || zoneState!=stamp){
        zoneState=stamp;
        marker?.Close();marker=null;
        entered=null;fired=false;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged-=DisplayChanged;
        if(z.Enabled){
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged+=DisplayChanged;
            area=z.Bounds();
            if(z.Visible && z.Opacity>0)marker=z.Mark();
        }
        }
        var o=State.Inbox;
        if(watchKey==o.Key)return;
        foreach(var w in watchers)w.Dispose();
        watchers.Clear();scanning=null;Interlocked.Exchange(ref due,0);
        watchKey=o.Key;
        if(!o.Enabled)return;
        snapshotStart=DateTime.UtcNow;
        reconcileAt=Environment.TickCount64+120000;
        foreach(var root in RootsFor(o)){
            try{
                var w=new FileSystemWatcher(root){IncludeSubdirectories=true,NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName};
                w.Created+=(_,_)=>Signal(); w.Renamed+=(_,_)=>Signal(); w.Error+=(_,_)=>Signal();
                watchers.Add(w); w.EnableRaisingEvents=true;
            }catch(IOException){Signal();}catch(UnauthorizedAccessException){Signal();}
        }
        Interlocked.Exchange(ref due,1);
        ProcessInbox();
    }
    private void ProcessInbox()
    {
        if(!State.Inbox.Enabled)return;
        if(Environment.TickCount64>=reconcileAt){
            reconcileAt=Environment.TickCount64+120000;
            Interlocked.Exchange(ref due,1);
        }
        if(scanning!=null){
            if(!scanning.IsCompleted)return;
            var t=scanning;scanning=null;
            if(!t.IsCompletedSuccessfully){_=t.Exception;Signal();return;}
            var o=State.Inbox;
            if(o.Baseline!=o.Key || t.Result.Except(o.Seen,StringComparer.OrdinalIgnoreCase).Any())
            {
                int count=State.Categories.Sum(c=>c.Items.Count);
                if(Change(s=>InboxOptions.Collect(s,t.Result,since:snapshotStart))){
                    int added=State.Categories.Sum(c=>c.Items.Count)-count;
                    if(added>0)settingsWindow?.InboxUpdated(added);
                }
            }
        }
        var d=Interlocked.Read(ref due);
        if(d==0 || Environment.TickCount64<d || Interlocked.CompareExchange(ref due,0,d)!=d)return;
        var roots=RootsFor(State.Inbox);
        scanning=Task.Run(()=>InboxOptions.Scan(roots));
    }
    private bool TryHover(Native.Point p,long now)
    {
        if(!area.Contains(p)){entered=null;fired=false;return false;}
        if(fired || Native.MouseDown || (State.BlockFullscreen&&AtFullscreen(now))){entered=null;return false;}
        entered??=now;
        if(now-entered<State.Zone.Delay)return false;
        fired=true; gesture.Reset();leave.Reset();
        panel.OpenPanel(Native.At(p),p);
        return true;
    }
}