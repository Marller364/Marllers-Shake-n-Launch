using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using MarllersShakeNLaunch;

internal static class Program
{
    private static int failed;
    private static int skipped;
    private static int passed;
    private static readonly Settings defaults = new() { EdgeDepth = 5, GestureTime = 800 };

    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--write-marker", var marker])
        {
            File.WriteAllText(marker, Environment.CurrentDirectory);
            return 0;
        }

        string root = Path.Combine(Path.GetTempPath(), "mgl-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        Console.WriteLine("Runtime: " + Environment.Version);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        I18n.Set("ja");
        try
        {
            Test("Quick guide opens options in all four languages",()=>{
                foreach(var c in I18n.Codes){
                    I18n.Set(c);
                    var guide=new FirstRunWindow(new Settings(),true);
                    bool clicked=false;
                    guide.Loaded+=(_,_)=>guide.Dispatcher.BeginInvoke(new Action(()=>{
                        var label=I18n.V("オプションを開く","Open options","打开选项","開啟選項");
                        var b=Find<Button>((DependencyObject)guide.Content).FirstOrDefault(x=>x.Content as string==label);
                        if(b==null){guide.Close();return;}
                        clicked=true;b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }));
                    Assert(guide.ShowDialog()==true && clicked && guide.OptionsRequested,c);
                }
                I18n.Set("ja");
            });
            Test("Area presets and manual clamp, 1px, display sizes, delay",()=>{
                var z=new Zone{Width=200,Height=10,Preset=8};
                Assert(z.Fit(1920,1080)==new Native.Rect(1720,1070,1920,1080));
                z.Preset=4;z.X=-1;z.Y=10000;z.Height=1;
                Assert(z.Fit(800,600)==new Native.Rect(0,599,200,600));
                var s=new Settings();s.Zone.Delay=-4;s.Validate();Assert(s.Zone.Delay==0);
                var mark=z.Mark();Pump(30);Assert(mark.IsVisible && !mark.ShowActivated);mark.Close();
            });
            string MakeLink(string path,string? target=null,string args=""){
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                dynamic host=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
                dynamic link=host.CreateShortcut(path);
                link.TargetPath=target??Environment.ProcessPath!;link.Arguments=args;link.Save();
                return path;
            }
            Test("Inbox EXE only, prefer main shortcut, ignore broken links and allow manual documents",()=>{
                var s=new Settings();s.Inbox.Enabled=true;s.Inbox.Baseline=s.Inbox.Key;
                string L(string n)=>Path.Combine(root,"targets",n+".lnk");
                var txt=Path.Combine(root,"About.txt");File.WriteAllText(txt,"Test");
                var exe=Path.Combine(root,"Viewer.EXE");File.Copy(Environment.ProcessPath!,exe);
                var broken=L("Invalid");Directory.CreateDirectory(Path.GetDirectoryName(broken)!);File.WriteAllText(broken,"broken");
                string[] paths=[MakeLink(L("About"),txt),MakeLink(L("Languages"),txt),MakeLink(L("Plugins"),txt),
                    MakeLink(L("Options"),txt),MakeLink(L("Thumbnails"),exe,"/thumbs"),MakeLink(L("Viewer 4.76"),exe),
                    MakeLink(L("News"),txt),MakeLink(L("Viewer"),exe),broken,MakeLink(L("Gone"),exe+".exe")];
                InboxOptions.Collect(s,paths);
                Assert(s.Categories.Last().Items.Single().Name=="Viewer 4.76");
                InboxOptions.Collect(s,[MakeLink(L("Alias"),exe)]);
                Assert(s.Categories.Last().Items.Count==1);
                var all=new Settings();all.Inbox.Unique=false;
                InboxOptions.Collect(all,paths,true);
                Assert(all.Categories.Last().Items.Count==3);
                Assert(ShellItems.IsSupported(txt) && ShellItems.IsSupported(paths[0]));
            });
            Test("Inbox initial scan keeps shortcuts created after activation",()=>{
                var s=new Settings();s.Inbox.Enabled=true;
                var path=Path.Combine(root,"initial.lnk");
                MakeLink(path);
                InboxOptions.Collect(s,[path],since:DateTime.UtcNow.AddSeconds(-5));
                Assert(s.Categories.Last().Items.Single().Path==path);
            });
            Test("Inbox updates inside open Options without waiting for close",()=>{
                var folder=Directory.CreateDirectory(Path.Combine(root,"watch-options")).FullName;
                var profile=Directory.CreateDirectory(Path.Combine(root,"profile-options")).FullName;
                using var c=new Controller(app,profile,_=>[folder]);
                c.Change(s=>s.Inbox.Enabled=true);
                bool done=false;Exception? failure=null;
                app.Dispatcher.BeginInvoke(new Action(()=>{
                    var dialog=app.Windows.OfType<SettingsWindow>().Single();
                    try{
                        dialog.UpdateLayout();var tabs=Find<TabControl>((DependencyObject)dialog.Content).Single();
                        tabs.SelectedIndex=5;
                        var timer=Stopwatch.StartNew();
                        while(c.State.Inbox.Baseline=="" && timer.ElapsedMilliseconds<4000){Pump(40);c.Tick();}
                        Assert(c.State.Inbox.Baseline!="");
                        var path=Path.Combine(folder,"Visible.lnk");
                        MakeLink(path);
                        timer.Restart();while(c.State.Categories.Count<2 && timer.ElapsedMilliseconds<12000){Pump(40);c.Tick();}
                        Assert(c.State.Categories.Count==2,"No Inbox after 12s");Assert(tabs.SelectedIndex==5 && c.State.Categories.Last().Items.Single().Path==path);
                        done=true;
                    }catch(Exception ex){failure=ex;}
                    finally{dialog.Close();}
                }));
                c.OpenSettings();
                if(failure!=null)System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
                Assert(done);
            });
            Test("Inbox watcher detects new nested .lnk while launcher stays open and after restart",()=>{
                string folder=Directory.CreateDirectory(Path.Combine(root,"watched")).FullName;
                string profile=Directory.CreateDirectory(Path.Combine(root,"watch-profile")).FullName;
                string original=Path.Combine(folder,"existing.lnk");
                File.WriteAllText(original,"existing");
                File.SetCreationTimeUtc(original,DateTime.UtcNow.AddDays(-1));
                File.SetLastWriteTimeUtc(original,DateTime.UtcNow.AddDays(-1));
                void Until(Controller c,Func<bool> ready){
                    var timer=Stopwatch.StartNew();
                    while(!ready() && timer.ElapsedMilliseconds<6000){Pump(40);c.Tick();}
                    Assert(ready(),"Timed out waiting for watcher");
                }
                using(var c=new Controller(app,profile,_=>[folder])){
                    c.Change(s=>s.Inbox.Enabled=true);
                    Until(c,()=>c.State.Inbox.Seen.Contains(original));
                    Assert(c.State.Categories.Count==1);
                    c.ShowPanel();
                    var sub=Directory.CreateDirectory(Path.Combine(folder,"new")).FullName;
                    var link=Path.Combine(sub,"SumatraPDF.lnk");
                    var shell=Type.GetTypeFromProgID("WScript.Shell")!;
                    dynamic w=Activator.CreateInstance(shell)!;
                    dynamic l=w.CreateShortcut(link);l.TargetPath=Environment.ProcessPath!;l.Save();
                    Until(c,()=>c.State.Categories.Any(cat=>cat.Name=="Inbox" && cat.Items.Any(i=>i.Path==link)));
                    Assert(c.State.Categories.Last().Items.Count==1);
                }
                var offline=Path.Combine(root,"offline.exe");File.Copy(Environment.ProcessPath!,offline);
                MakeLink(Path.Combine(folder,"offline.lnk"),offline);
                using var restart=new Controller(app,profile,_=>[folder]);
                restart.Change(s=>s.Inbox.Enabled=true);
                Until(restart,()=>restart.State.Categories.Last().Items.Count==2);
            });
            Test("Inbox baseline, filter, duplicate, removed entry, restart and destination",()=>{
                var s=new Settings();s.Inbox.Enabled=true;
                string P(string n){
                    var path=Path.Combine(root,n+".lnk");
                    if(File.Exists(path))return path;
                    var exe=Path.Combine(root,n.Replace("/","_")+".exe");
                    File.Copy(Environment.ProcessPath!,exe,true);
                    return MakeLink(path,exe);
                }
                InboxOptions.Collect(s,[P("A")]);
                Assert(s.Categories.Count==1);
                InboxOptions.Collect(s,[P("A"),P("B"),P("Help"),P("Tools/B")]);
                Assert(s.Categories.Count==2 && s.Categories.Last().Items.Single().Name=="B");
                s.Categories.Last().Items.Clear();
                s=SettingsStore.Clone(s);s.Inbox.Target=s.Categories[0].Id;
                InboxOptions.Collect(s,[P("A"),P("B"),P("C")]);
                Assert(s.Categories[0].Items.Single().Name=="C" && s.Categories.Last().Items.Count==0);
            });
            Test("Multi move preserves order and reuses overflow without repacking",()=>{
                var s=new Settings();var a=s.Categories[0];var b=new ItemCategory{Name="Tools"};s.Categories.Add(b);
                LauncherItem Make(int i)=>new(){Name=i.ToString(),Path="sample"};
                a.Items.AddRange(Enumerable.Range(0,5).Select(Make));
                SettingsStore.AddItems(s,b.Id,Enumerable.Range(10,38).Select(Make));
                var tail=s.Categories.Last();b.Items.RemoveAt(0);
                SettingsStore.MoveMany(s,[a.Items[3].Id,a.Items[1].Id],b.Id,null);
                Assert(b.Items.Last().Name=="1" && tail.Items.Last().Name=="3" && s.Categories.Count==3);
                Assert(string.Join(",",a.Items.Select(i=>i.Name))=="0,2,4");
            });
            Test("the embedded notification-area icon is the new multi-size cursor", () =>
            {
                using var resource = Application.GetResourceStream(new Uri(
                    "pack://application:,,,/MarllersShakeNLaunch;component/Mgl.ico"))!.Stream;
                using var cache = new MemoryStream();
                resource.CopyTo(cache);
                var bytes = cache.ToArray();
                Assert(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)) ==
                    "A0CA60EB08EB94F677EB758A7D778F12A4038F94CB1454A4EA365B103D2804E2");
                Assert(BitConverter.ToUInt16(bytes, 4) == 8 && bytes[6] == 16);
                using var input = new MemoryStream(bytes);
                using var icon = new System.Drawing.Icon(input,16,16);
                using var bitmap = icon.ToBitmap();
                Assert(bitmap.Width == 16 && bitmap.Height == 16);
                Assert(bitmap.GetPixel(0,0).A == 0);
            });
            Test("public preview language detection, complete translation and persisted choices", () =>
            {
                Assert(I18n.Normalize("zh-TW") == "zh-Hant" && I18n.Normalize("zh-HK") == "zh-Hant");
                Assert(I18n.Normalize("zh-CN") == "zh-Hans" && I18n.Normalize("ko-KR") is null);
                Assert(I18n.Normalize("ja-JP") == "ja" && I18n.Normalize("en-US") == "en");
                try
                {
                    var translated = new HashSet<string>();
                    foreach (var c in I18n.Codes)
                    {
                        I18n.Set(c);
                        translated.Add(I18n.T("オプション"));
                        var state = new Settings { Language = c, SetupComplete = true, Palette = "sage" };
                        state.Categories[0].Name = "ユーザーの名前";
                        var p = Path.Combine(root, c + ".json");
                        SettingsStore.WriteTo(p, state);
                        var read = SettingsStore.Read(p);
                        Assert(read.Language == c && read.SetupComplete && read.Palette == "sage");
                        Assert(read.Categories[0].Name == "ユーザーの名前");
                        var wizard = new FirstRunWindow(read);
                        Assert(wizard.Language == c && wizard.IconChoice == 36 && wizard.GesturePreset == 1);
                        var guide = new FirstRunWindow(read, tutorialOnly: true);
                        Assert(guide.Title != wizard.Title && guide.Language == c);
                    }
                    Assert(translated.Count == 4);
                    Assert(I18n.Catalog.Count >= 146);
                }
                finally { I18n.Set("ja"); }
            });
            Test("first run switches locale and live tile size, guides and commits without changing global locale", () =>
            {
                using var controller = new Controller(app, root);
                I18n.Set("ja");
                var wizard = new FirstRunWindow(controller.State);
                Exception? failure = null;
                int? observedSize = null;
                wizard.PreviewIconSize = size => { if (size is not null) observedSize = size; };
                wizard.Loaded += (_, _) => wizard.Dispatcher.BeginInvoke(() =>
                {
                    try
                    {
                        var content = (DependencyObject)wizard.Content;
                        wizard.UpdateLayout();
                        Find<Button>(content).Single(b => System.Windows.Automation.AutomationProperties.GetName(b) == "简体中文")
                            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        wizard.UpdateLayout();
                        Assert(wizard.Language == "zh-Hans" && I18n.Code == "ja");
                        Find<RadioButton>(content).First(b => Equals(b.Content, "大")).IsChecked = true;
                        wizard.UpdateLayout();
                        Assert(wizard.IconChoice == 48 && observedSize == 48);
                        Find<Button>(content).First(b => Equals(b.Content, "下一步：使用指南")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        wizard.UpdateLayout();
                        Assert(wizard.Title.EndsWith("使用指南", StringComparison.Ordinal));
                        Assert(Find<TextBlock>(content).Any(t => t.Text.Contains("点击 + 固定面板", StringComparison.Ordinal)));
                        Assert(Find<TextBlock>(content).Any(t => t.Text.Contains("添加选项卡", StringComparison.Ordinal)));
                        Assert(Find<TextBlock>(content).Any(t => t.Text.Contains("鼠标滚轮", StringComparison.Ordinal)));
                        Find<Button>(content).First(b => Equals(b.Content, "关闭并试用")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }
                    catch (Exception ex) { failure = ex; wizard.Close(); }
                });
                var result = wizard.ShowDialog();
                if (failure is not null) throw failure;
                Assert(result == true && controller.State.IconSize == 36 && I18n.Code == "ja");
            });
            Test("shake presets only update sensitivity and custom remains distinct", () =>
            {
                var cfg = new Settings { EdgeDepth = 12, Travel = 91 };
                Assert(Presets.Match(cfg) < 0);
                Presets.Apply(cfg, -1);
                Assert(cfg.Travel == 91);
                for (int i=0;i<3;i++)
                {
                    Presets.Apply(cfg,i);
                    Assert(Presets.Match(cfg) == i && cfg.EdgeDepth == 12);
                }
            });
            Test("custom colors remain legible over all opaque theme surfaces", () =>
            {
                Assert(PublicPalette.Create("dark",null,null) is null);
                Assert(PublicPalette.Create("ocean",null,null) is not null && PublicPalette.Create("sage",null,null) is not null);
                Assert(!PublicPalette.IsHex("#12345G") && PublicPalette.IsHex("#012ABC"));
                foreach (string b in new [] { "#000000","#FFFFFF","#777777","#7A23E8","#242424","#35D0AD" })
                foreach (string a in new [] { "#000000","#FFFFFF",b,"#777777","#FF3939" })
                {
                    var colors = PublicPalette.Create("custom",b,a)!;
                    foreach (var fg in new[] {"Ink","Muted","Accent"})
                    foreach (var bg in new[] {"Panel","Surface","Hover","Selected"})
                    {
                        double x=Lum(colors[fg]), y=Lum(colors[bg]);
                        Assert((Math.Max(x,y)+.05)/(Math.Min(x,y)+.05) >= 4.499999, fg + "/" + bg);
                    }
                }
                static double Lum(Color c)
                {
                    static double Lin(byte b) { double v=b/255.0; return v<=.04045 ? v/12.92 : Math.Pow((v+.055)/1.055,2.4); }
                    return .2126*Lin(c.R)+.7152*Lin(c.G)+.0722*Lin(c.B);
                }
            });
            Test("preset pictograms load and identify all choices", () =>
            {
                Assert(PresetIcons.All.Count == 10);
                foreach (var preset in PresetIcons.All)
                {
                    Assert(PresetIcons.Find(PresetIcons.Prefix + preset.Id) == preset);
                    var element = PresetIcons.Create(preset, 20);
                    element.Measure(new Size(20, 20));
                    Assert(element.DesiredSize.Width > 0 && element.DesiredSize.Height > 0);
                }
                Assert(PresetIcons.Find("C:\\icons\\custom.png") is null);
            });
            Test("default gesture: 30 px x 3 legs and 2 reversals", () =>
            {
                var gesture = new Gesture();
                Assert(!S(gesture, 100, 0, 0));
                Assert(!S(gesture, 129, 1, 100));
                Assert(!S(gesture, 130, 1, 120));
                Assert(!S(gesture, 101, 3, 200));
                Assert(!S(gesture, 100, 4, 220));
                Assert(S(gesture, 130, 4, 300));
                Assert(!S(gesture, 160, 4, 400));
            });
            Test("edge movement, jitter, button held and no first-pixel touch do not trigger", () =>
            {
                var oneWay = new Gesture();
                for (var step = 0; step <= 10; step++)
                    Assert(!S(oneWay, 100 + step * 12, 0, step * 40));
                var jitter = new Gesture();
                Assert(!S(jitter, 100, 0, 0));
                for (var step = 1; step <= 10; step++)
                    Assert(!S(jitter, step % 2 == 0 ? 105 : 90, 0, step * 40));
                foreach (var (depth, allowed) in new[] { (1, true), (0, false) })
                {
                    var gesture = new Gesture();
                    Assert(!S(gesture, 100, depth, 0, allowed));
                    Assert(!S(gesture, 140, depth, 20, allowed));
                    Assert(!S(gesture, 100, depth, 40, allowed));
                    Assert(!S(gesture, 140, depth, 60, allowed));
                    if (!allowed)
                        Assert(!S(gesture, 100, depth, 70));
                    Assert(!gesture.Tracking);
                }
                var drag = new Gesture();
                Assert(!S(drag, 100, 0, 0));
                Assert(!S(drag, 130, 0, 50));
                Assert(!S(drag, 100, 0, 100, allowed: false));
                Assert(!S(drag, 130, 0, 150));
            });
            Test("gesture timeout, band exit and monitor transitions cancel old movement", () =>
            {
                var gesture = new Gesture();
                Assert(!S(gesture, 100, 0, 0));
                Assert(!S(gesture, 140, 0, 100));
                Assert(!S(gesture, 100, 0, 801));
                Assert(!S(gesture, 140, 0, 820));
                Assert(!S(gesture, 100, 5, 830));
                Assert(!S(gesture, 100, 0, 850));
                Assert(!S(gesture, 140, 1, 890));
                Assert(!S(gesture, 100, 5, 900));
                Assert(!S(gesture, 140, 4, 940));
                Assert(!S(gesture, 100, 0, 960));
                Assert(!S(gesture, 140, 1, 970));
                Assert(!S(gesture, -1000, 0, 980, monitor: 2));
                Assert(!S(gesture, -970, 1, 990, monitor: 2));
                Assert(!S(gesture, -1000, 1, 1000, monitor: 2));
                Assert(S(gesture, -970, 1, 1010, monitor: 2));
            });
            Test("custom threshold, reversal count and receipt time", () =>
            {
                var gesture = new Gesture();
                var custom = new Settings { Travel = 12, Reversals = 1, GestureTime = 200, EdgeDepth = 9 };
                Assert(!gesture.Sample(0, 0, 1, true, 0, custom));
                Assert(!gesture.Sample(12, 8, 1, true, 100, custom));
                Assert(gesture.Sample(0, 8, 1, true, 200, custom));
            });
            Test("leave delay, re-entry, and settings/drag hold", () =>
            {
                var leave = new LeaveTimer();
                Assert(!leave.Update(false, false, 0, 500));
                Assert(!leave.Update(false, false, 499, 500));
                Assert(leave.Update(false, false, 500, 500));
                leave.Reset();
                Assert(!leave.Update(false, false, 1000, 500));
                Assert(!leave.Update(true, false, 1499, 500));
                Assert(!leave.Update(false, false, 1500, 500));
                Assert(!leave.Update(false, true, 2000, 500));
                Assert(!leave.Update(false, false, 2600, 500));
                Assert(leave.Update(false, false, 3100, 500));
            });
            Test("JSON round-trip, previous version, valid backup and invalid restore", () =>
            {
                var source = new Settings { LightTheme = true, IconSize = 64 };
                var item = new LauncherItem { Name = "開発ツール", Path = @"D:\開発\tool.exe", Arguments = "-test",
                    WorkingDirectory = @"D:\開発", IconPath = @"D:\icon.ico", IconIndex = -12 };
                source.Categories[0].Items.Add(item);
                var store = new SettingsStore(Path.Combine(root, "config.json"));
                store.Write(source);
                source.IconSize = 40;
                store.Write(source);
                var saved = SettingsStore.Read(store.Path);
                Assert(saved.LightTheme && saved.IconSize == 40);
                var restoredItem = saved.Categories[0].Items.Single();
                Assert(restoredItem.Name == item.Name && restoredItem.Path == item.Path && restoredItem.Arguments == "-test" &&
                    restoredItem.WorkingDirectory == item.WorkingDirectory && restoredItem.IconPath == item.IconPath && restoredItem.IconIndex == -12);
                Assert(SettingsStore.Read(store.Previous).IconSize == 64);
                var backup = Path.Combine(root, "backup.json");
                SettingsStore.WriteTo(backup, SettingsStore.Read(store.Previous));
                store.Write(SettingsStore.Read(backup));
                Assert(SettingsStore.Read(store.Path).IconSize == 64);
                File.WriteAllText(backup, "{\"AnotherProduct\":true}");
                try { SettingsStore.Read(backup); throw new Exception("Invalid JSON accepted"); }
                catch (InvalidDataException) { }
                Assert(SettingsStore.Read(store.Path).IconSize == 64);
                Assert(!Directory.EnumerateFiles(root, "*.tmp").Any());
            });
            Test("category and item reordering across and within categories", () =>
            {
                var state = new Settings();
                var a = new LauncherItem { Name = "A", Path = "a.exe" };
                var b = new LauncherItem { Name = "B", Path = "b.exe" };
                var c = new LauncherItem { Name = "C", Path = "c.exe" };
                var original = state.Categories[0];
                original.Items.AddRange([a, b, c]);
                var tools = new ItemCategory { Name = "Tools" };
                state.Categories.Add(tools);
                SettingsStore.MoveItem(state, c.Id, original.Id, a.Id);
                Assert(original.Items.SequenceEqual([c, a, b]));
                SettingsStore.MoveItem(state, a.Id, original.Id, null);
                Assert(original.Items.SequenceEqual([c, b, a]));
                SettingsStore.MoveItem(state, b.Id, tools.Id, null);
                Assert(original.Items.SequenceEqual([c, a]) && tools.Items.SequenceEqual([b]));
                state.Validate();
            });
            Test("bulk imports and moves create continuation categories", () =>
            {
                var state = new Settings();
                var category = state.Categories[0];
                SettingsStore.AddItems(state, category.Id, Enumerable.Range(0, 73)
                    .Select(i => new LauncherItem { Name = i.ToString(), Path = i + ".exe" }));
                Assert(state.Categories.Count == 3);
                Assert(state.Categories[0].Items.Count == 36 && state.Categories[1].Items.Count == 36 &&
                    state.Categories[2].Items.Count == 1);
                var moved = state.Categories[2].Items[0];
                SettingsStore.MoveItem(state, moved.Id, category.Id, null);
                Assert(state.Categories.All(c => c.Items.Count <= 36));
                Assert(state.Categories.SelectMany(c => c.Items).Count() == 73);
            });
            Test("overflow reuses continuation tabs and preserves gaps", () =>
            {
                var state = new Settings();
                var first = state.Categories[0];
                first.Name = "Misc";
                var items = Enumerable.Range(0, 37).Select(i => new LauncherItem { Name = "Item " + i, Path = i + ".exe" }).ToArray();
                SettingsStore.AddItems(state, first.Id, items);
                var second = state.Categories[1];
                SettingsStore.AddItems(state, first.Id, [new LauncherItem { Name = "next", Path = "next.exe" }]);
                Assert(state.Categories.Count == 2 && second.Items.Count == 2);
                SettingsStore.AddItems(state, first.Id, Enumerable.Range(0, 35).Select(i => new LauncherItem { Name = "extra " + i, Path = "extra" + i }));
                Assert(state.Categories.Count == 3 && second.Items.Count == 36 && state.Categories[2].Items.Count == 1);
                first.Items.RemoveAt(0);
                Assert(first.Items.Count == 35 && second.Items.Count == 36);
                SettingsStore.AddItems(state, first.Id, [new LauncherItem { Name = "gap", Path = "gap" }]);
                Assert(first.Items.Count == 36 && second.Items.Count == 36);
                var legacy = new Settings();
                legacy.Categories[0].Name = "Legacy";
                legacy.Categories[0].Items.AddRange(Enumerable.Range(0, 36).Select(i => new LauncherItem { Name = "L" + i, Path = "L" + i }));
                var existing = new ItemCategory { Name = "Legacy 2" };
                legacy.Categories.Add(existing);
                SettingsStore.AddItems(legacy, legacy.Categories[0].Id, [new LauncherItem { Name = "new", Path = "new" }]);
                Assert(legacy.Categories.Count == 2 && existing.Items.Count == 1);
            });
            Test("new settings preserve old JSON and validate ranges", () =>
            {
                var path = Path.Combine(root, "legacy.json");
                File.WriteAllText(path, "{\"Version\":1,\"Categories\":[{\"Id\":\"11111111-1111-1111-1111-111111111111\",\"Name\":\"Legacy\",\"Items\":[]}]}");
                var settings = SettingsStore.Read(path);
                Assert(settings.PanelWidth == 620 && settings.ExcludeLeft == 0 && settings.ExcludeRight == 0);
                Assert(settings.BackgroundOpacity == 100 && settings.ControlsOpacity == 100);
                settings.BackgroundOpacity = 70;
                settings.ControlsOpacity = 85;
                settings.ExcludeLeft = 25;
                settings.ExcludeRight = 25;
                settings.PanelWidth = 1920;
                SettingsStore.WriteTo(path, settings);
                var restored = SettingsStore.Read(path);
                Assert(restored.PanelWidth == 1920 && restored.ExcludeLeft == 25 && restored.ExcludeRight == 25);
                Assert(restored.BackgroundOpacity == 70 && restored.ControlsOpacity == 85);
                restored.BackgroundOpacity = -1; restored.ControlsOpacity = 101;
                restored.Validate();
                Assert(restored.BackgroundOpacity == 0 && restored.ControlsOpacity == 100);
            });
            Test("Python script registration and launch configuration", () =>
            {
                var py = Path.Combine(root, "script.py");
                var pyw = Path.Combine(root, "script.pyw");
                string marker = Path.Combine(root, "python marker.txt");
                File.WriteAllText(py, "import pathlib,sys\npathlib.Path(sys.argv[1]).write_text('ok')");
                File.WriteAllText(pyw, "print('ok')");
                Assert(ShellItems.IsSupported(py) && ShellItems.IsSupported(pyw));
                var pythonDirectory = Path.GetDirectoryName(Environment.GetEnvironmentVariable("MGL_TEST_PYTHON") ?? "");
                if (string.IsNullOrEmpty(pythonDirectory)) throw new SkipException("MGL_TEST_PYTHON is unavailable.");
                string? original = Environment.GetEnvironmentVariable("PATH");
                try
                {
                    Environment.SetEnvironmentVariable("PATH", pythonDirectory + Path.PathSeparator + original);
                    var shell = new ShellItems(root);
                    var item = ShellItems.Create(py);
                    item.Arguments = "--test";
                    var start = shell.LaunchInfo(item);
                    Assert(Path.GetFileName(start.FileName).Equals("python.exe", StringComparison.OrdinalIgnoreCase));
                    Assert(start.Arguments.Contains("\"" + py + "\"") && start.Arguments.EndsWith("--test"));
                    Assert(start.WorkingDirectory == root);
                    Assert(Path.GetFileName(shell.LaunchInfo(ShellItems.Create(pyw)).FileName).Equals("pythonw.exe", StringComparison.OrdinalIgnoreCase));
                    item.Arguments = "\"" + marker + "\"";
                    shell.Launch(item);
                    Assert(SpinWait.SpinUntil(() => File.Exists(marker), 5000) && File.ReadAllText(marker) == "ok");
                }
                finally { Environment.SetEnvironmentVariable("PATH", original); }
            });
            Test("negative monitor origin, DPI at 100/125/150/200%, clamping and fullscreen bounds", () =>
            {
                var monitor = new Native.Monitor(4, new Native.Rect(-2560, -400, -640, 680),
                    new Native.Rect(-2560, -400, -640, 640), false);
                foreach (double scale in new[] { 1.0, 1.25, 1.5, 2.0 })
                {
                    var rect = Native.PanelRect(monitor, scale, 620, 160);
                    Assert(rect.Width == (int)(620 * scale) && rect.Height == (int)(160 * scale));
                    Assert(rect.Top == monitor.Bounds.Top && Math.Abs(rect.Left + rect.Width / 2d + 1600) <= .5);
                    Assert(monitor.Bounds.Contains(new Native.Point(rect.Right - 1, rect.Bottom - 1)));
                }
                Assert(Native.PanelRect(monitor, 2, 2000, 2000) == monitor.Bounds);
                Assert(Native.CoversMonitor(monitor.Bounds, monitor.Bounds));
                Assert(!Native.CoversMonitor(monitor.Work, monitor.Bounds));
            });
            Test("EXE, .lnk and folder registration; actual EXE/.lnk launch, arguments and working directory", () =>
                Registration(app, root));
            Test("WPF panel animations, native placement, no activation, grid, theme and settings window", () =>
                WindowSmoke(app, root));
            Test("foreground borderless window blocks; maximized normal window allowed", () =>
            {
                if (Environment.GetEnvironmentVariable("SHAKENLAUNCH_INTERACTIVE_TEST") != "1")
                    throw new SkipException("Interactive desktop test not enabled");
                FullscreenSmoke();
            });
        }
        finally
        {
            app.Shutdown();
            Directory.Delete(root, recursive: true);
        }

        Console.WriteLine($"SUMMARY: {passed} passed / {failed} failed / {skipped} skipped");
        return failed == 0 ? 0 : 1;
    }

    private static bool S(Gesture gesture, int x, int depth, long time, bool allowed = true, nint monitor = 1) =>
        gesture.Sample(x, depth, monitor, allowed, time, defaults);

    private static void Registration(Application app, string root)
    {
        string exe = Environment.ProcessPath!;
        string lnk = Path.Combine(root, "launch fixture.lnk");
        string markerA = Path.Combine(root, "test A.txt");
        string markerB = Path.Combine(root, "test B.txt");
        string markerC = Path.Combine(root, "test C.txt");
        string portable = Path.Combine(root, "Portable App");
        Directory.CreateDirectory(portable);
        foreach (string file in Directory.GetFiles(AppContext.BaseDirectory, "Mgl.FunctionalTests*"))
            File.Copy(file, Path.Combine(portable, Path.GetFileName(file)));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "MarllersShakeNLaunch.dll"),
            Path.Combine(portable, "MarllersShakeNLaunch.dll"));
        string portableExe = Path.Combine(portable, Path.GetFileName(exe));

        Console.WriteLine("  Registering three shell items");
        CreateShortcut(lnk, exe, markerB, root);
        using (var controller = new Controller(app, root))
        {
            Guid category = controller.State.Categories.Single().Id;
            controller.Import([portableExe, lnk, portable], category, new Window());
            var items = controller.State.Categories.Single().Items;
            Assert(items.Count == 3);
            using (var restarted = new Controller(app, root))
                Assert(restarted.State.Categories.Single().Items.Count == 3);

            var shell = controller.Shell;
            var executable = items[0];
            executable.Arguments = MarkerArgs(markerA);
            Console.WriteLine("  Launching the portable EXE");
            Run(shell.LaunchInfo(executable), markerA, portable);
            var shortcut = items[1];
            Console.WriteLine("  Launching the original LNK");
            Run(shell.LaunchInfo(shortcut), markerB, root);
            shortcut.Arguments = MarkerArgs(markerC);
            shortcut.WorkingDirectory = portable;
            Console.WriteLine("  Launching the LNK with overrides");
            Run(shell.LaunchInfo(shortcut), markerC, portable);
            var launchFolder = shell.LaunchInfo(items[2]);
            Assert(Path.GetFileName(launchFolder.FileName).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase)
                && !launchFolder.UseShellExecute && launchFolder.ArgumentList.Single() == portable);
            Assert(shell.Icon(executable) is System.Windows.Media.Imaging.BitmapSource);
        }
    }

    private static string MarkerArgs(string marker) => "--write-marker \"" + marker + "\"";

    private static void Run(ProcessStartInfo info, string marker, string workingDirectory)
    {
        using var process = Process.Start(info);
        if (process is not null)
            Assert(process.WaitForExit(8000) && process.ExitCode == 0, "Child exit failed");
        Assert(SpinWait.SpinUntil(() => File.Exists(marker), 3000), "The launched app did not write a marker.");
        Assert(File.ReadAllText(marker).Equals(workingDirectory, StringComparison.OrdinalIgnoreCase));
    }

    private static void CreateShortcut(string location, string target, string marker, string work)
    {
        object host = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)!)!;
        object? link = null;
        try
        {
            link = ((dynamic)host).CreateShortcut(location);
            dynamic shortcut = link;
            shortcut.TargetPath = target;
            shortcut.Arguments = MarkerArgs(marker);
            shortcut.WorkingDirectory = work;
            shortcut.Save();
        }
        finally
        {
            if (link is not null)
                Marshal.FinalReleaseComObject(link);
            Marshal.FinalReleaseComObject(host);
        }
    }

    private static void WindowSmoke(Application app, string root)
    {
        using var controller = new Controller(app, root);
        var monitor = Native.At(default, primary: true);
        if (monitor.Handle == 0)
            throw new SkipException("No physical window monitor.");
        var panel = new LauncherPanel(controller);
        nint foreground = Native.GetForegroundWindow();
        panel.OpenPanel(monitor);
        try
        {
            var border = Find<Border>((DependencyObject)panel.Content).First();
            var slide = (TranslateTransform)border.RenderTransform;
            Assert(panel.IsVisible && slide.Y < 0, $"Opening starts at Y={slide.Y}, visible={panel.IsVisible}.");
            Assert(!panel.ShowActivated && !panel.ShowInTaskbar && panel.Topmost);
            Pump(350);
            Assert(Math.Abs(slide.Y) < .1);
            Assert(!panel.IsActive, "The launcher became active.");
            if (foreground != 0)
                Assert(Native.GetForegroundWindow() == foreground, "The foreground app changed.");
            var expected = panel.Bounds;
            var actual = panel.PointToScreen(new Point(0, 0));
            Assert(Math.Abs(actual.X - expected.Left) <= 1 && Math.Abs(actual.Y - expected.Top) <= 1,
                $"Native location {actual} expected {expected}");
            var grid = Find<UniformGrid>(border).Single();
            Assert(grid.Children.Count == controller.State.Categories[0].Items.Count);
            panel.SetOpacity(70, 85);
            Assert(Math.Abs(border.Background.Opacity - .70) < .001);
            Assert(Math.Abs(((DockPanel)border.Child).Opacity - .85) < .001);
            panel.SetOpacity(100, 100);
            Assert(controller.Change(s => s.LightTheme = true));
            var dark = border.Background;
            panel.Refresh();
            Assert(!Equals(dark, border.Background));

            Assert(controller.Change(s =>
            {
                s.Categories[0].Items.AddRange(Enumerable.Range(0, 20).Select(i =>
                    new LauncherItem { Name = "Height " + i, Path = "height" + i + ".exe" }));
                s.Categories.Add(new ItemCategory { Name = "Short" });
            }));
            panel.Refresh();
            var fullHeight = panel.Height;
            var shortTab = Find<Button>(border).First(b => System.Windows.Automation.AutomationProperties.GetName(b) == "Short");
            shortTab.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(Math.Abs(panel.Height - fullHeight) < .001, "Height changed when selecting a shorter tab.");

            var dialog = new SettingsWindow(controller);
            Assert(dialog.Topmost && !dialog.ShowInTaskbar);
            dialog.Show();
            try
            {
                Pump(50);
                dialog.UpdateLayout();var tabs=Find<TabControl>((DependencyObject)dialog.Content).Single();
                Assert(tabs.Items.Count == 6);
                foreach(int i in new[]{0,1,4,5}){
                    tabs.SelectedIndex=i;Pump(45);dialog.UpdateLayout();
                    if(i==4){
                        var arrow=Find<Button>((DependencyObject)dialog.Content).First(x=>x.Content as string=="↘");
                        arrow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Assert(controller.State.Zone.Preset==8);
                        Assert(controller.State.Zone.Bounds().Right==controller.State.Zone.Display.Bounds.Right);
                    }
                    bool opened=false;
                    dialog.Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
                        foreach(Window w in dialog.OwnedWindows.Cast<Window>().ToList()){
                            opened=w.IsVisible && w.Content is ScrollViewer;
                            w.Close();
                        }
                    }));
                    dialog.ShowGuide(i,null);
                    Assert(opened,"Guide "+i);
                }
            }
            finally { dialog.Close(); }

            panel.ClosePanel();
            Assert(panel.ClosingAnimation && panel.IsVisible);
            Pump(350);
            Assert(!panel.IsVisible && !panel.ClosingAnimation);
            var bottom=new Native.Point(monitor.Bounds.Right-1,monitor.Bounds.Bottom-1);
            panel.OpenPanel(monitor,bottom);Pump(350);
            Assert(panel.Bounds.Contains(bottom) && panel.Bounds.Bottom==monitor.Bounds.Bottom);
            panel.ClosePanel();Pump(350);
        }
        finally { panel.Close(); }
    }

    private static void FullscreenSmoke()
    {
        if (!Native.GetCursorPos(out var point))
            throw new SkipException("No input desktop.");
        var monitor = Native.At(point);
        var full = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false, Topmost = true };
        var normal = new Window { ShowInTaskbar = false, WindowState = WindowState.Maximized, Topmost = true };
        try
        {
            full.Show();
            nint handle = new WindowInteropHelper(full).Handle;
            Native.PutWindow(handle, monitor.Bounds);
            full.Activate();
            Pump(200);
            if (Native.GetForegroundWindow() != handle)
                throw new SkipException("The test session could not activate a foreground window.");
            Native.GetWindowRect(handle, out var actual);
            Assert(Native.ForegroundIsFullscreen(), $"Foreground bounds {actual}, expected {monitor.Bounds}.");
            full.Hide();
            normal.Show();
            normal.Activate();
            Pump(200);
            if (Native.GetForegroundWindow() != new WindowInteropHelper(normal).Handle)
                throw new SkipException("The test session could not activate the maximized window.");
            Assert(!Native.ForegroundIsFullscreen());
        }
        finally { normal.Close(); full.Close(); }
    }

    private static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T match)
            yield return match;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var found in Find<T>(child))
                yield return found;
    }

    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static void Assert(bool condition, string? message = null)
    {
        if (!condition)
            throw new Exception(message ?? "Assertion failed.", new Exception(Environment.StackTrace));
    }

    private static void Test(string name, Action test)
    {
        try { test(); passed++; Console.WriteLine("PASS " + name); }
        catch (SkipException ex) { skipped++; Console.WriteLine($"SKIP {name} | {ex.Message}"); }
        catch (Exception ex) { failed++; Console.WriteLine($"FAIL {name} | {ex}"); }
    }

    private sealed class SkipException(string message) : Exception(message);
}
