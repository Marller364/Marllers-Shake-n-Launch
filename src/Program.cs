using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Security;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace MarllersShakeNLaunch;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args is ["--portable-check"])
        {
            try
            {
                var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "runtime")) + Path.DirectorySeparatorChar;
                var loaded = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory();
                if (!loaded.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                { Environment.ExitCode = 2; return; }
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                using var iconStream = Application.GetResourceStream(new Uri(
                    "pack://application:,,,/MarllersShakeNLaunch;component/Mgl.ico"))!.Stream;
                using var iconCheck = new System.Drawing.Icon(iconStream, 16, 16);
                Environment.ExitCode = iconCheck.Width == 16 ? 0 : 3;
            }
            catch { Environment.ExitCode = 4; }
            return;
        }
        using var mutex = new Mutex(true, @"Local\MarllerShakeNLaunch.PublicPreview.1", out bool first);
        if (!first)
            return;

        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        using var controller = new Controller(application, AppContext.BaseDirectory);
        application.Dispatcher.BeginInvoke(() => controller.Start());
        application.Run();
    }
}

internal sealed partial class Controller : IDisposable
{
    private readonly Application application;
    private readonly SettingsStore store;
    private readonly Gesture gesture = new();
    private readonly LeaveTimer leave = new();
    private readonly DispatcherTimer timer;
    private readonly LauncherPanel panel;
    private System.Drawing.Icon? icon;
    private Forms.NotifyIcon? tray;
    private Forms.ToolStripMenuItem? enabledMenu;
    private string? recoveryMessage;
    private bool recovered;
    private readonly bool isNewProfile;
    private Forms.ToolStripMenuItem? openMenu;
    private Forms.ToolStripMenuItem? optionsMenu;
    private Forms.ToolStripMenuItem? helpMenu;
    private Forms.ToolStripMenuItem? quitMenu;
    private int dialogs;
    private SettingsWindow? settingsWindow;
    private bool? full;
    private long nextFullscreenCheck;
    private nint foreground;
    private bool disposed;
    private bool launching;

    internal ShellItems Shell { get; }
    internal Settings State { get; private set; }
    internal bool Modal => dialogs > 0;
    internal (int Icon, int Gap)? LayoutPreview { get; private set; }

    internal Controller(Application application, string baseDirectory, Func<InboxOptions,System.Collections.Generic.IEnumerable<string>>? roots=null)
    {
        this.application = application;
        inboxRoots=roots ?? (options=>options.Roots());
        Shell = new ShellItems(baseDirectory);
        string settingsPath = Path.Combine(baseDirectory, "ShakeNLaunch.settings.json");
        string oldSettingsPath = Path.Combine(baseDirectory, "MGL.settings.json");
        if (!File.Exists(settingsPath) && File.Exists(oldSettingsPath))
        {
            File.Copy(oldSettingsPath, settingsPath);
            if (File.Exists(oldSettingsPath + ".previous") && !File.Exists(settingsPath + ".previous"))
                File.Copy(oldSettingsPath + ".previous", settingsPath + ".previous");
        }
        store = new SettingsStore(settingsPath);
        isNewProfile = !File.Exists(settingsPath);
        State = LoadSettings();
        I18n.Set(State.Language);
        panel = new LauncherPanel(this);
        timer = new DispatcherTimer(DispatcherPriority.Normal);
        timer.Tick += (_, _) => Tick();
    }

    private Settings LoadSettings()
    {
        if (!File.Exists(store.Path))
            return new Settings();

        try { return SettingsStore.Read(store.Path); }
        catch (Exception ex) when (IsHandled(ex))
        {
            recovered = true;
            try
            {
                var prior = SettingsStore.Read(store.Previous);
                recoveryMessage = I18n.T("設定ファイルの読み込みに失敗したため、直前に保存した設定で起動しました。");
                return prior;
            }
            catch (Exception previousError) when (IsHandled(previousError))
            {
                recoveryMessage = I18n.T("設定ファイルを読み込めなかったため、初期設定で起動しました。オプションからバックアップを復元できます。");
                return new Settings();
            }
        }
    }

    internal void Start()
    {
        using var stream = Application.GetResourceStream(
            new Uri("pack://application:,,,/MarllersShakeNLaunch;component/Mgl.ico"))!.Stream;
        using var resourceIcon = new System.Drawing.Icon(stream);
        icon = (System.Drawing.Icon)resourceIcon.Clone();
        var menu = new Forms.ContextMenuStrip();
        openMenu = new Forms.ToolStripMenuItem(I18n.T("ランチャーを表示"), null, (_, _) => ShowPanel());
        optionsMenu = new Forms.ToolStripMenuItem(I18n.T("オプション…"), null, (_, _) => OpenSettings());
        helpMenu = new Forms.ToolStripMenuItem(I18n.V("使い方", "How to use", "使用说明", "使用說明"), null, (_, _) => OpenSetup(tutorialOnly: true));
        menu.Items.Add(openMenu);
        menu.Items.Add(optionsMenu);
        menu.Items.Add(helpMenu);
        enabledMenu = new Forms.ToolStripMenuItem(I18n.T("ジェスチャー検知"), null,
            (_, _) => Change(s => s.GesturesEnabled = !s.GesturesEnabled, settingsWindow))
        { Checked = State.GesturesEnabled };
        menu.Items.Add(enabledMenu);
        menu.Items.Add(new Forms.ToolStripSeparator());
        quitMenu = new Forms.ToolStripMenuItem(I18n.T("終了"), null, (_, _) =>
        {
            if (!Modal) application.Shutdown();
        });
        menu.Items.Add(quitMenu);

        tray = new Forms.NotifyIcon { Icon = icon, Text = "Marller's Shake'n'Launch", ContextMenuStrip = menu };
        tray.DoubleClick += (_, _) => ShowPanel();
        tray.Visible = true;
        if (recoveryMessage is not null)
            tray.ShowBalloonTip(5000, "Marller's Shake'n'Launch", recoveryMessage, Forms.ToolTipIcon.Warning);

        SetInterval(55);
        timer.Start();
        ConfigureFeatures();
        if (isNewProfile && !State.SetupComplete)
            application.Dispatcher.BeginInvoke(() => OpenSetup(tutorialOnly: false));
    }

    internal void OpenSetup(bool tutorialOnly)
    {
        if (Modal) return;
        DuringDialog(() =>
        {
            var wizard = new FirstRunWindow(State, tutorialOnly);
            var monitor = Native.At(default, primary: true);
            var work = SystemParameters.WorkArea;
            // Reserve room above the wizard. On smaller displays the same tile renderer is embedded in the wizard.
            if (!tutorialOnly && monitor.Handle != 0 && work.Height - wizard.Height >= 290)
            {
                wizard.WindowStartupLocation = WindowStartupLocation.Manual;
                wizard.Left = work.Left + (work.Width - wizard.Width) / 2;
                wizard.Top = work.Bottom - wizard.Height - 10;
                wizard.PreviewIconSize = size => panel.SetSetupPreview(monitor, size);
            }
            bool completed;
            try { completed = wizard.ShowDialog() == true; }
            finally { panel.SetSetupPreview(monitor, null); }
            if(completed && wizard.OptionsRequested) application.Dispatcher.BeginInvoke(new Action(OpenSettings));
            if (!completed || tutorialOnly) return;
            Change(s =>
            {
                s.Language = wizard.Language;
                s.IconSize = wizard.IconChoice;
                Presets.Apply(s, wizard.GesturePreset);
                s.SetupComplete = true;
                if (s.Categories.Count == 1 && s.Categories[0].Items.Count == 0 && s.Categories[0].Name == "未分類")
                    s.Categories[0].Name = I18n.VFor(wizard.Language, "未分類", "Uncategorized", "未分类", "未分類");
            });
        });
    }

    private void SetInterval(int ms)
    {
        if (timer.Interval.TotalMilliseconds != ms)
            timer.Interval = TimeSpan.FromMilliseconds(ms);
    }

    internal void Tick()
    {
        if (State.Inbox.Enabled && !panel.BusyWithItems && (dialogs==0 || (dialogs==1 && settingsWindow!=null)))
            ProcessInbox();
        if (Modal || !Native.GetCursorPos(out var point))
        {
            entered=null;
            gesture.Reset();
            leave.Reset();
            SetInterval(120);
            return;
        }

        long now = Environment.TickCount64;
        if (panel.IsVisible)
        {
            SetInterval(24);
            if (!panel.ClosingAnimation && leave.Update(panel.Bounds.Contains(point), panel.Held || launching, now, State.LeaveTime))
                panel.ClosePanel();
            return;
        }

        if (State.Zone.Enabled && TryHover(point,now)) return;
        if (!State.GesturesEnabled)
        {
            gesture.Reset();
            SetInterval(State.Zone.Enabled ? 48 : 350);
            return;
        }
        var monitor = Native.At(point);
        int depth = point.Y - monitor.Bounds.Top;
        double relativeX = (point.X - monitor.Bounds.Left) * 100.0 / monitor.Bounds.Width;
        bool eligible = (!State.PrimaryMonitorOnly || monitor.Primary) && depth >= 0 &&
            depth < State.EdgeDepth && !Native.MouseDown &&
            relativeX >= State.ExcludeLeft && relativeX < 100 - State.ExcludeRight;
        bool allowed = eligible && (!State.BlockFullscreen || !AtFullscreen(now));
        if (gesture.Sample(point.X, depth, monitor.Handle, allowed, now, State))
        {
            // Recheck immediately before showing in case the foreground window just changed modes.
            if (!State.BlockFullscreen || !Native.ForegroundIsFullscreen())
                ShowPanel(monitor);
        }
        SetInterval(gesture.Tracking ? 12 : 48);
    }

    private bool AtFullscreen(long now)
    {
        var current = Native.GetForegroundWindow();
        if (full is null || now >= nextFullscreenCheck || current != foreground)
        {
            foreground = current;
            full = Native.ForegroundIsFullscreen();
            nextFullscreenCheck = now + 200;
        }
        return full.Value;
    }

    internal void ShowPanel()
    {
        Native.GetCursorPos(out var point);
        ShowPanel(Native.At(point, State.PrimaryMonitorOnly));
    }

    private void ShowPanel(Native.Monitor monitor)
    {
        if (Modal)
            return;
        gesture.Reset();
        leave.Reset();
        panel.OpenPanel(monitor);
    }

    internal void ResetLeave() => leave.Reset();

    internal void OpenSettings()
    {
        if (Modal)
            return;
        DuringDialog(() =>
        {
            settingsWindow = new SettingsWindow(this);
            try { settingsWindow.ShowDialog(); }
            finally { settingsWindow = null; }
        });
    }

    internal void DuringDialog(Action action)
    {
        dialogs++;
        try { action(); }
        finally
        {
            dialogs--;
            leave.Reset();
        }
    }

    internal bool Change(Action<Settings> change, Window? owner = null, bool refreshPanel = true)
    {
        try
        {
            var next = SettingsStore.Clone(State);
            change(next);
            Apply(next, refreshPanel);
            return true;
        }
        catch (Exception ex) when (IsHandled(ex))
        {
            DuringDialog(() => Ui.Error(owner, I18n.T("変更を保存できませんでした。"), ex));
            return false;
        }
    }

    private void Apply(Settings next, bool refreshPanel = true)
    {
        store.Write(next, keepPrevious: !recovered);
        recovered = false;
        State = next;
        ConfigureFeatures();
        I18n.Set(State.Language);
        if (openMenu is not null) openMenu.Text = I18n.T("ランチャーを表示");
        if (optionsMenu is not null) optionsMenu.Text = I18n.T("オプション…");
        if (helpMenu is not null) helpMenu.Text = I18n.V("使い方", "How to use", "使用说明", "使用說明");
        if (quitMenu is not null) quitMenu.Text = I18n.T("終了");
        if (enabledMenu is not null) enabledMenu.Text = I18n.T("ジェスチャー検知");
        full = null;
        if (enabledMenu is not null)
            enabledMenu.Checked = State.GesturesEnabled;
        if (refreshPanel && panel.IsVisible)
            panel.Refresh();
    }

    internal void PreviewLayout((int Icon, int Gap)? size)
    {
        LayoutPreview = size;
        if (panel.IsVisible)
            panel.Refresh();
    }

    internal void PreviewOpacity(int background, int controls)
    {
        if (panel.IsVisible)
            panel.SetOpacity(background, controls);
    }

    internal void SelectFiles(Guid category, Window owner) =>
        DuringDialog(() =>
        {
            var select = new OpenFileDialog
            {
                Title = I18n.T("起動するファイルを選択"), Filter = I18n.T("すべてのファイル|*.*"), Multiselect = true
            };
            if (ShowFileDialog(select, owner))
                Import(select.FileNames, category, owner);
        });

    internal void SelectFolder(Guid category, Window owner) =>
        DuringDialog(() =>
        {
            var select = new OpenFolderDialog { Title = I18n.T("起動するフォルダーを選択") };
            if (ShowFileDialog(select, owner))
                Import([select.FolderName], category, owner);
        });

    internal static bool ShowFileDialog(CommonDialog dialog, Window owner) =>
        (owner.ShowActivated ? dialog.ShowDialog(owner) : dialog.ShowDialog()) == true;

    internal void Import(string[] paths, Guid category, Window owner)
    {
        var items = paths.Where(ShellItems.IsSupported).Select(ShellItems.Create).ToList();
        if (items.Count == 0)
        {
            DuringDialog(() => Ui.Error(owner, I18n.T("登録できる項目がありません。"),
                new InvalidDataException(I18n.T("EXE、LNK、PY、PYW、フォルダーを選択してください。"))));
            return;
        }
        Change(s => SettingsStore.AddItems(s, category, items), owner);
    }

    internal void OpenItemEditor(Guid category, Guid itemId) =>
        EditItem(panel, category, itemId);

    internal bool EditItem(Window owner, Guid category, Guid itemId)
    {
        bool saved = false;
        DuringDialog(() =>
        {
            var item = State.Categories.First(c => c.Id == category).Items.First(i => i.Id == itemId);
            var dialog = Ui.Dialog(I18n.T("登録項目を編集"), State.LightTheme, 570);
            var name = dialog.Field(I18n.T("表示名称"), item.Name);
            var target = dialog.Field(I18n.T("起動先"), item.Path);
            TextBox customIcon = null!;
            var iconButton = Ui.Button(I18n.T("参照…"), () =>
            {
                var select = new OpenFileDialog
                {
                    Title = I18n.T("アイコンを選択"), Filter = I18n.T("アイコン・画像|*.ico;*.exe;*.dll;*.png;*.jpg;*.jpeg;*.bmp;*.gif")
                };
                if (ShowFileDialog(select, dialog.Window))
                    customIcon.Text = select.FileName;
            });
            customIcon = dialog.Field(I18n.T("カスタムアイコン（空欄で自動取得）"), item.IconPath, iconButton);
            var index = dialog.Field(I18n.T("EXE・DLL のアイコン番号"), item.IconIndex.ToString());
            var arguments = dialog.Field(I18n.T("起動引数"), item.Arguments);
            var directory = dialog.Field(I18n.T("作業ディレクトリ（空欄で自動設定）"), item.WorkingDirectory);
            var list = new ComboBox
            {
                ItemsSource = State.Categories, SelectedItem = State.Categories.First(c => c.Id == category), Padding = new Thickness(5)
            };
            dialog.Add(I18n.T("カテゴリ"), list);
            int indexValue = 0;
            dialog.Accept(I18n.T("保存"), () =>
            {
                if (!string.IsNullOrWhiteSpace(name.Text) && !string.IsNullOrWhiteSpace(target.Text) &&
                    int.TryParse(index.Text, out indexValue))
                    return true;
                Ui.Error(dialog.Window, I18n.T("表示名称・起動先・アイコン番号を確認してください。"),
                    new InvalidDataException(I18n.T("アイコン番号には整数を入力してください。")));
                return false;
            }, name);

            if (!dialog.Show(owner))
                return;
            var destination = (ItemCategory)list.SelectedItem;
            Shell.ClearIcons();
            saved = Change(s =>
            {
                var edited = s.Categories.First(c => c.Id == category).Items.First(i => i.Id == itemId);
                edited.Name = name.Text.Trim();
                edited.Path = target.Text.Trim();
                edited.IconPath = customIcon.Text.Trim();
                edited.IconIndex = indexValue;
                edited.Arguments = arguments.Text;
                edited.WorkingDirectory = directory.Text.Trim();
                if (destination.Id != category)
                    SettingsStore.MoveItem(s, itemId, destination.Id, null);
            }, owner);
        });
        return saved;
    }

    internal bool DeleteItem(Guid category, Guid itemId, Window owner)
    {
        bool deleted = false;
        DuringDialog(() =>
        {
            var name = State.Categories.First(c => c.Id == category).Items.First(i => i.Id == itemId).Name;
            if (Confirm(owner, I18n.V("「" + name + "」の登録を削除しますか？", "Remove “" + name + "” from the launcher?", "要移除“" + name + "”的注册项吗？", "要移除「" + name + "」的捷徑嗎？")))
                deleted = Change(s => s.Categories.First(c => c.Id == category).Items.RemoveAll(i => i.Id == itemId), owner);
        });
        return deleted;
    }

    internal static bool Confirm(Window owner, string message) =>
        (owner.ShowActivated
            ? MessageBox.Show(owner, message, "Marller's Shake'n'Launch", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
            : MessageBox.Show(message, "Marller's Shake'n'Launch", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No))
        == MessageBoxResult.Yes;

    internal bool Backup(Window owner) => WithSettingsFile(owner, new SaveFileDialog
    {
        Title = I18n.T("設定をバックアップ"), Filter = I18n.T("MGL 設定バックアップ (*.json)|*.json"),
        FileName = "MGL.backup.json", DefaultExt = ".json", AddExtension = true
    }, path =>
    {
        if (IsCurrentFile(path))
            throw new InvalidDataException(I18n.T("バックアップには別のファイル名を指定してください。"));
        SettingsStore.WriteTo(path, SettingsStore.Clone(State));
    }, I18n.T("バックアップを作成できませんでした。"));

    internal bool Restore(Window owner) => WithSettingsFile(owner, new OpenFileDialog
    {
        Title = I18n.T("設定を復元"), Filter = I18n.T("MGL 設定バックアップ (*.json)|*.json")
    }, path =>
    {
        var candidate = SettingsStore.Read(path);
        if (!Confirm(owner, I18n.T("現在の登録項目と設定を、バックアップの内容で置き換えますか？")))
            throw new OperationCanceledException();
        Shell.ClearIcons();
        Apply(candidate);
    }, I18n.T("設定を復元できませんでした。"));

    private bool IsCurrentFile(string path) =>
        path.Equals(store.Path, StringComparison.OrdinalIgnoreCase) || path.Equals(store.Previous, StringComparison.OrdinalIgnoreCase);

    private static bool WithSettingsFile(Window owner, FileDialog dialog, Action<string> perform, string error)
    {
        if (!ShowFileDialog(dialog, owner))
            return false;
        try { perform(dialog.FileName); return true; }
        catch (OperationCanceledException) { return false; }
        catch (Exception ex) when (IsHandled(ex)) { Ui.Error(owner, error, ex); return false; }
    }

    internal async void Launch(LauncherItem item)
    {
        if (launching)
            return;
        launching = true;
        try
        {
            await Task.Run(() => Shell.Launch(item));
            panel.ClosePanel();
        }
        catch (Exception ex) when (IsHandled(ex))
        {
            DuringDialog(() => Ui.Error(panel, I18n.V("「" + item.Name + "」を起動できませんでした。", "Could not launch “" + item.Name + "”.", "无法启动“" + item.Name + "”。", "無法啟動「" + item.Name + "」。"), ex));
        }
        finally
        {
            launching = false;
            leave.Reset();
        }
    }

    internal static bool IsHandled(Exception ex) => ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException
        or InvalidOperationException or Win32Exception or JsonException or NotSupportedException or SecurityException
        or System.Runtime.InteropServices.ExternalException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException;

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        timer.Stop();
        StopFeatures();
        if (tray is not null)
        {
            tray.Visible = false;
            tray.ContextMenuStrip?.Dispose();
            tray.Dispose();
        }
        icon?.Dispose();
    }
}

