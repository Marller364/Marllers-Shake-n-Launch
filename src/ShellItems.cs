using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace MarllersShakeNLaunch;

internal sealed class ShellItems(string baseDirectory)
{
    private readonly Dictionary<(string Path, string Icon, int Index), ImageSource?> icons = new();

    internal string Resolve(string path) => Path.GetFullPath(Environment.ExpandEnvironmentVariables(path), baseDirectory);

    internal static bool IsSupported(string path) => Directory.Exists(path) || File.Exists(path);

    internal static LauncherItem Create(string path) => new()
    {
        Path = Path.GetFullPath(path),
        Name = Directory.Exists(path) ? new DirectoryInfo(path).Name : Path.GetFileNameWithoutExtension(path)
    };

    internal ProcessStartInfo LaunchInfo(LauncherItem item)
    {
        string path = Resolve(item.Path);
        if (!IsSupported(path))
            throw new FileNotFoundException(I18n.T("登録先の EXE・ショートカット・フォルダーが見つかりません。"), path);

        if (Directory.Exists(path))
        {
            string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            var folder = new ProcessStartInfo(explorer) { UseShellExecute = false };
            folder.ArgumentList.Add(path);
            return folder;
        }

        string arguments = item.Arguments;
        string workingDirectory = item.WorkingDirectory;
        bool shortcut = Path.GetExtension(path).Equals(".lnk", StringComparison.OrdinalIgnoreCase);
        var show = ProcessWindowStyle.Normal;
        bool elevate = false;
        if (shortcut)
        {
            var link = ReadShortcut(path);
            bool overrideLaunch = arguments.Length > 0 || workingDirectory.Length > 0;
            bool normalExe = !string.IsNullOrWhiteSpace(link.Target) &&
                Path.GetExtension(link.Target).Equals(".exe", StringComparison.OrdinalIgnoreCase) &&
                File.Exists(Resolve(link.Target));
            elevate = LinkRequestsElevation(path);
            if (!overrideLaunch && (!normalExe || elevate))
                return new ProcessStartInfo(path) { UseShellExecute = true };
            if (!normalExe)
                throw new InvalidDataException(I18n.T("存在する EXE を指すショートカットで引数や作業ディレクトリを指定できます。"));
            path = Resolve(link.Target);
            if (arguments.Length == 0)
                arguments = link.Arguments;
            if (workingDirectory.Length == 0)
                workingDirectory = link.WorkingDirectory;
            show = link.Show;
        }

        string directory = workingDirectory.Length == 0 ? Path.GetDirectoryName(path)! : Resolve(workingDirectory);
        if (!Directory.Exists(directory))
            throw new DirectoryNotFoundException(I18n.T("作業ディレクトリが見つかりません。\n") + directory);
        string extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension is ".py" or ".pyw")
        {
            string python = FindPython(extension == ".pyw" ? "pythonw.exe" : "python.exe");
            return new ProcessStartInfo(python)
            {
                UseShellExecute = false,
                WorkingDirectory = directory,
                Arguments = "\"" + path + "\"" + (arguments.Length > 0 ? " " + arguments : "")
            };
        }
        if (extension != ".exe")
            return new ProcessStartInfo(path) { UseShellExecute = true, Arguments = arguments, WorkingDirectory = directory };
        return new ProcessStartInfo(path)
        {
            UseShellExecute = elevate,
            Verb = elevate ? "runas" : "",
            Arguments = arguments,
            WorkingDirectory = directory,
            WindowStyle = show
        };
    }

    private static string FindPython(string executable)
    {
        foreach (string part in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            if (string.IsNullOrWhiteSpace(part)) continue;
            string candidate = Path.Combine(part.Trim().Trim('"'), executable);
            if (File.Exists(candidate) && !candidate.Contains("WindowsApps", StringComparison.OrdinalIgnoreCase))
                return candidate;
        }
        throw new FileNotFoundException(I18n.T("Python が見つかりません。Python を PATH に追加してください。"), executable);
    }

    internal void Launch(LauncherItem item)
    {
        var info = LaunchInfo(item);
        try { using var process = Process.Start(info); }
        catch (System.ComponentModel.Win32Exception ex) when (!info.UseShellExecute && ex.NativeErrorCode == 740)
        {
            info.UseShellExecute = true;
            using var process = Process.Start(info);
        }
    }

    private static bool LinkRequestsElevation(string path)
    {
        using var file = File.OpenRead(path);
        using var reader = new BinaryReader(file);
        if (file.Length < 0x4C || reader.ReadUInt32() != 0x4C)
            return false;
        file.Position = 0x14;
        return (reader.ReadUInt32() & 0x2000) != 0;
    }

    internal static (string Target,bool HasArguments)? InboxTarget(string path)
    {
        try
        {
            path=Environment.ExpandEnvironmentVariables(path);
            if(!Path.IsPathFullyQualified(path) || !File.Exists(path))return null;
            string target=path;
            bool args=false;
            if(Path.GetExtension(path).Equals(".lnk",StringComparison.OrdinalIgnoreCase))
            {
                var link=ReadShortcut(path);
                target=Environment.ExpandEnvironmentVariables((link.Target??"").Trim().Trim('"'));
                args=!string.IsNullOrWhiteSpace(link.Arguments);
            }
            if(!Path.IsPathFullyQualified(target) ||
               !Path.GetExtension(target).Equals(".exe",StringComparison.OrdinalIgnoreCase) ||
               !File.Exists(target))return null;
            return (Path.GetFullPath(target),args);
        }
        catch(Exception ex) when(Controller.IsHandled(ex)){return null;}
    }

    private static (string Target, string Arguments, string WorkingDirectory, ProcessWindowStyle Show) ReadShortcut(string path)
    {
        object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", throwOnError: true)!)!;
        object? shortcut = null;
        try
        {
            shortcut = ((dynamic)shell).CreateShortcut(path);
            dynamic link = shortcut;
            ProcessWindowStyle show = (int)link.WindowStyle switch
            {
                3 => ProcessWindowStyle.Maximized,
                7 => ProcessWindowStyle.Minimized,
                _ => ProcessWindowStyle.Normal
            };
            return ((string)link.TargetPath, (string)link.Arguments, (string)link.WorkingDirectory, show);
        }
        finally
        {
            if (shortcut is not null)
                Marshal.FinalReleaseComObject(shortcut);
            Marshal.FinalReleaseComObject(shell);
        }
    }

    internal void ClearIcons() => icons.Clear();

    public ImageSource? Icon(LauncherItem item)
    {
        var key = (item.Path, item.IconPath, item.IconIndex);
        if (!icons.TryGetValue(key, out var image))
        {
            image = TryIcon(() => item.IconPath.Length == 0 ? null : CustomIcon(Resolve(item.IconPath), item.IconIndex))
                ?? TryIcon(() => AssociatedIcon(Resolve(item.Path)));
            icons[key] = image;
        }
        return image;
    }

    private static ImageSource? TryIcon(Func<ImageSource?> load)
    {
        try { return load(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException or ExternalException or FileFormatException)
        {
            return null;
        }
    }

    private static ImageSource? CustomIcon(string path, int index)
    {
        if (!File.Exists(path))
            return null;
        if (Path.GetExtension(path).ToLowerInvariant() is ".exe" or ".dll")
        {
            var handles = new nint[1];
            ExtractIconEx(path, index, handles, null, 1);
            return ImageFromHandle(handles[0]);
        }
        using var stream = File.OpenRead(path);
        var frames = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames;
        var best = frames[0];
        foreach (var frame in frames)
            if (frame.PixelWidth > best.PixelWidth)
                best = frame;
        best.Freeze();
        return best;
    }

    private static ImageSource? AssociatedIcon(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path))
            return null;
        if (Path.GetExtension(path).Equals(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            object host = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)!)!;
            object? shortcut = null;
            try
            {
                shortcut = ((dynamic)host).CreateShortcut(path);
                dynamic link = shortcut;
                string location = (string)link.IconLocation;
                int comma = location.LastIndexOf(',');
                string iconPath = comma < 0 ? location : location[..comma];
                int index = comma >= 0 && int.TryParse(location[(comma + 1)..], out int value) ? value : 0;
                if (string.IsNullOrWhiteSpace(iconPath)) iconPath = (string)link.TargetPath;
                iconPath = Environment.ExpandEnvironmentVariables(iconPath.Trim('"'));
                if (File.Exists(iconPath))
                    return CustomIcon(iconPath, index) ?? AssociatedIcon(iconPath);
            }
            finally
            {
                if (shortcut is not null) Marshal.FinalReleaseComObject(shortcut);
                Marshal.FinalReleaseComObject(host);
            }
        }
        SHGetFileInfo(path, 0, out var info, (uint)Marshal.SizeOf<ShellInfo>(), 0x100);
        return ImageFromHandle(info.Icon);
    }

    private static ImageSource? ImageFromHandle(nint icon)
    {
        if (icon == 0)
            return null;
        try
        {
            var bitmap = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            bitmap.Freeze();
            return bitmap;
        }
        finally { Native.DestroyIcon(icon); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShellInfo
    {
        public nint Icon;
        public int Index;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string TypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern nint SHGetFileInfo(string path, uint attributes, out ShellInfo info, uint size, uint flags);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconEx(string path, int index, [Out] nint[] large, nint[]? small, uint count);
}

internal static class LoginStartup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "MarllerShakeNLaunch.PublicPreview";

    internal static string? Command()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(Name) as string;
    }

    internal static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled)
            key.SetValue(Name, "\"" + Environment.ProcessPath + "\"", RegistryValueKind.String);
        else
            key.DeleteValue(Name, throwOnMissingValue: false);
    }

    internal static void MigrateOldPath()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        string? command = key?.GetValue(Name) as string;
        string oldPath = Path.Combine(AppContext.BaseDirectory, "MarllerGestureLauncher.exe");
        string newPath = Path.Combine(AppContext.BaseDirectory, "Marller's Shake'n'Launch.exe");
        string? parent = Directory.GetParent(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar))?.Parent?.FullName;
        string? oldFolderPath = parent is null ? null : Path.Combine(parent, "MarllerGestureLauncher", "publish", "Marller's Shake'n'Launch.exe");
        if (File.Exists(newPath) && command != null &&
            (command.Trim().Trim('"').Equals(oldPath, StringComparison.OrdinalIgnoreCase) ||
             command.Trim().Trim('"').Equals(oldFolderPath, StringComparison.OrdinalIgnoreCase)))
            key!.SetValue(Name, "\"" + newPath + "\"", RegistryValueKind.String);
    }
}
