using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;

namespace MarllersShakeNLaunch;

// App identities are never used as arbitrary shell commands. Every launch or
// PIDL lookup starts from a current entry in the Windows AppsFolder namespace.
internal static class StartMenuItems
{
    internal const string Prefix = "startapp:";
    internal const string DropFormat = "Shell IDList Array";
    private const string Namespace = "shell:::{4234d49b-0245-4df3-b780-3893943456e1}";
    private const int MaxDropBytes = 1024 * 1024;
    private const int MaxDropItems = 64;
    private const int MaxPidlBytes = 16384;

    internal sealed record Entry(string Name, string Id)
    {
        internal LauncherItem ToItem() => new() { Name = Name, Path = Prefix + Id };
    }

    internal static bool IsTarget(string path) => path.StartsWith(Prefix, StringComparison.Ordinal);
    private static bool IsId(string id) => id.Length > 0 && id.Length <= 512 &&
        !id.Any(char.IsControl) && !string.IsNullOrWhiteSpace(id);

    private static void Release(object? value)
    {
        if (value is not null && Marshal.IsComObject(value))
            Marshal.ReleaseComObject(value);
    }

    // The visitor can return true to stop; the live FolderItem is valid only
    // during the callback and is released on every iteration.
    private static void Visit(Func<Entry, object, bool> visitor)
    {
        object? shell = null, folder = null, items = null;
        try
        {
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", true)!)!;
            folder = ((dynamic)shell).NameSpace(Namespace);
            if (folder is null) return;
            items = ((dynamic)folder).Items();
            if (items is null) return;
            int count = Math.Min((int)((dynamic)items).Count, 20000);
            for (int i = 0; i < count; i++)
            {
                object? raw = null;
                try
                {
                    raw = ((dynamic)items).Item(i);
                    if (raw is null) continue;
                    string name, id;
                    try
                    {
                        dynamic item = raw;
                        if ((bool)item.IsFolder) continue;
                        name = item.Name as string ?? "";
                        id = item.Path as string ?? "";
                    }
                    catch (Exception ex) when (Controller.IsHandled(ex)) { continue; }
                    if (string.IsNullOrWhiteSpace(name) || !IsId(id)) continue;
                    if (visitor(new Entry(name, id), raw)) return;
                }
                finally { Release(raw); }
            }
        }
        finally { Release(items); Release(folder); Release(shell); }
    }

    internal static List<Entry> List()
    {
        var result = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        Visit((entry, _) => { result.TryAdd(entry.Id, entry); return false; });
        return result.Values.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(e => e.Id, StringComparer.OrdinalIgnoreCase).ToList();
    }

    internal static void Launch(LauncherItem item)
    {
        if (!IsTarget(item.Path) || !IsId(item.Path[Prefix.Length..]))
            throw new InvalidDataException("Invalid Start menu application identity.");
        if (item.Arguments.Length != 0 || item.WorkingDirectory.Length != 0)
            throw new InvalidDataException(I18n.V("スタートメニューアプリに引数と作業フォルダーは設定できません。", "Start menu apps cannot use custom arguments or a working folder.",
                "开始菜单应用不能设置自定义参数或工作目录。", "開始功能表應用程式不能設定自訂參數或工作目錄。"));
        string id = item.Path[Prefix.Length..];
        bool found = false;
        Visit((entry, raw) =>
        {
            if (!string.Equals(entry.Id, id, StringComparison.OrdinalIgnoreCase)) return false;
            ((dynamic)raw).InvokeVerb();
            found = true;
            return true;
        });
        if (!found)
            throw new FileNotFoundException(I18n.V("アプリが見つかりません。", "Installed app not found.", "找不到已安装的应用。", "找不到已安裝的應用程式。"));
    }

    // These PIDLs are parsed from Windows' current catalog, never directly
    // from incoming data. A malformed/unknown drag is rejected by byte matching.
    private static nint GetTrustedPidl(Entry entry)
    {
        int hr = SHParseDisplayName(Namespace + "\\" + entry.Id, 0, out nint pidl, 0, out _);
        if (hr >= 0) return pidl;
        if (pidl != 0) Marshal.FreeCoTaskMem(pidl);
        return 0;
    }

    private static byte[]? PidlBytes(Entry entry)
    {
        nint pidl = GetTrustedPidl(entry);
        if (pidl == 0) return null;
        try
        {
            uint size = ILGetSize(pidl);
            if (size < 2 || size > MaxPidlBytes) return null;
            var result = new byte[(int)size];
            Marshal.Copy(pidl, result, 0, result.Length);
            return result;
        }
        finally { Marshal.FreeCoTaskMem(pidl); }
    }

    internal static ImageSource? Icon(LauncherItem item)
    {
        if (!IsTarget(item.Path)) return null;
        string id = item.Path[Prefix.Length..];
        if (!IsId(id)) return null;
        ImageSource? result = null;
        Visit((entry, _) =>
        {
            if (!string.Equals(entry.Id, id, StringComparison.OrdinalIgnoreCase)) return false;
            nint pidl = GetTrustedPidl(entry);
            if (pidl == 0) return true;
            nint icon = 0;
            try
            {
                _ = SHGetFileInfo(pidl, 0, out var info, (uint)Marshal.SizeOf<ShellInfo>(), 0x108);
                icon = info.Icon;
                if (icon != 0)
                {
                    var bitmap = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    bitmap.Freeze();
                    result = bitmap;
                }
            }
            finally
            {
                if (icon != 0) Native.DestroyIcon(icon);
                Marshal.FreeCoTaskMem(pidl);
            }
            return true;
        });
        return result;
    }

    internal static bool HasDrop(System.Windows.IDataObject data)
    {
        try { return data.GetDataPresent(DropFormat, false); }
        catch (Exception ex) when (Controller.IsHandled(ex)) { return false; }
    }

    // Don't request WPF's auto-deserialized object formats. Read only the
    // standard Shell IDList Array as a bounded HGLOBAL using OLE IDataObject.
    private static byte[]? ReadDrop(System.Windows.IDataObject data)
    {
        if (data is not System.Runtime.InteropServices.ComTypes.IDataObject ole) return null;
        uint formatId = RegisterClipboardFormat(DropFormat);
        if (formatId == 0 || formatId > ushort.MaxValue) return null;
        var format = new FORMATETC
        {
            cfFormat = unchecked((short)formatId),
            dwAspect = DVASPECT.DVASPECT_CONTENT,
            lindex = -1,
            ptd = 0,
            tymed = TYMED.TYMED_HGLOBAL
        };
        if (ole.QueryGetData(ref format) != 0) return null;
        STGMEDIUM medium = default;
        try
        {
            ole.GetData(ref format, out medium);
            if (medium.tymed != TYMED.TYMED_HGLOBAL || medium.unionmember == 0) return null;
            nuint size = GlobalSize(medium.unionmember);
            if (size < 16 || size > MaxDropBytes) return null;
            nint pointer = GlobalLock(medium.unionmember);
            if (pointer == 0) return null;
            try
            {
                var bytes = new byte[(int)size];
                Marshal.Copy(pointer, bytes, 0, bytes.Length);
                return bytes;
            }
            finally { GlobalUnlock(medium.unionmember); }
        }
        finally { if (medium.tymed != TYMED.TYMED_NULL) ReleaseStgMedium(ref medium); }
    }

    // CIDA: uint count, count+1 uint offsets, parent PIDL, child PIDLs.
    // Parse and range-check each SHITEMID.cb and terminator, disallow offsets
    // in the header or alias/overlap. No incoming bytes go to native Shell APIs.
    internal static List<byte[]>? ParseCida(byte[] bytes)
    {
        if (bytes.Length < 16 || bytes.Length > MaxDropBytes) return null;
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        if (count == 0 || count > MaxDropItems) return null;
        int n = (int)count + 1, header = 4 + n * 4;
        if (header > bytes.Length - 2) return null;
        var offsets = new int[n];
        for (int i = 0; i < n; i++)
        {
            uint offset = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4 + i * 4, 4));
            if (offset < header || offset > bytes.Length - 2) return null;
            offsets[i] = (int)offset;
        }
        var sorted = offsets.OrderBy(x => x).ToArray();
        if (sorted.Distinct().Count() != n) return null;
        var pidls = new byte[n][];
        for (int i = 0; i < n; i++)
        {
            int start = offsets[i], end = Array.BinarySearch(sorted, start);
            int limit = end + 1 < n ? sorted[end + 1] : bytes.Length;
            int p = start;
            while (true)
            {
                if (p > limit - 2 || p - start > MaxPidlBytes - 2) return null;
                int cb = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(p, 2));
                if (cb == 0) { p += 2; break; }
                if (cb < 2 || cb > limit - p || cb > MaxPidlBytes - (p - start)) return null;
                p += cb;
            }
            if (i != 0 && p == start + 2) return null;
            pidls[i] = bytes.AsSpan(start, p - start).ToArray();
        }
        var absolute = new List<byte[]>();
        for (int i = 1; i < n; i++)
        {
            int parentSize = pidls[0].Length - 2;
            if (parentSize + pidls[i].Length > MaxPidlBytes) return null;
            var full = new byte[parentSize + pidls[i].Length];
            pidls[0].AsSpan(0, parentSize).CopyTo(full);
            pidls[i].CopyTo(full, parentSize);
            absolute.Add(full);
        }
        return absolute;
    }

    internal static List<LauncherItem> ReadApps(System.Windows.IDataObject data)
    {
        try
        {
            byte[]? bytes = ReadDrop(data);
            var ids = bytes is null ? null : ParseCida(bytes);
            if (ids is null) return [];
            var remaining = ids.Select(Convert.ToBase64String).ToHashSet(StringComparer.Ordinal);
            var matched = new Dictionary<string, Entry>(StringComparer.Ordinal);
            Visit((entry, _) =>
            {
                byte[]? pidl = PidlBytes(entry);
                if (pidl is null) return false;
                string key = Convert.ToBase64String(pidl);
                if (remaining.Remove(key)) matched[key] = entry;
                return remaining.Count == 0;
            });
            // Never partially register a malformed/unsupported mixed drop.
            if (remaining.Count != 0) return [];
            return ids.Select(Convert.ToBase64String).Distinct(StringComparer.Ordinal)
                .Select(key => matched[key].ToItem()).ToList();
        }
        catch (Exception ex) when (Controller.IsHandled(ex) || ex is InvalidCastException) { return []; }
    }

    internal static string MenuLabel => I18n.V("スタートメニューから選ぶ…", "Choose from Start menu…",
        "从开始菜单中选择…", "從開始功能表選擇…");

    internal static List<LauncherItem> Pick(Window owner, bool light)
    {
        var catalog = List();
        var dialog = Ui.Dialog(MenuLabel, light, 480);
        dialog.Window.Topmost = owner.Topmost;
        var search = dialog.Field(I18n.V("検索", "Search", "搜索", "搜尋"), "");
        var list = new ListBox
        {
            Height = Math.Min(360, SystemParameters.WorkArea.Height / 2),
            SelectionMode = SelectionMode.Extended,
            DisplayMemberPath = nameof(Entry.Name),
            ItemsSource = catalog
        };
        dialog.Add(I18n.V("アプリ", "Apps", "应用", "應用程式"), list);
        search.TextChanged += (_, _) =>
        {
            string query = search.Text.Trim();
            list.ItemsSource = catalog.Where(e => e.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToList();
        };
        dialog.Accept(I18n.V("追加", "Add", "添加", "新增"), () => list.SelectedItems.Count > 0, search);
        if (!dialog.Show(owner)) return [];
        return list.SelectedItems.Cast<Entry>().Select(e => e.ToItem()).ToList();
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

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHParseDisplayName(string name, nint context, out nint pidl, uint mask, out uint attributes);
    [DllImport("shell32.dll")]
    private static extern uint ILGetSize(nint pidl);
    [DllImport("shell32.dll", EntryPoint = "SHGetFileInfoW", CharSet = CharSet.Unicode)]
    private static extern nint SHGetFileInfo(nint pidl, uint attributes, out ShellInfo info, uint size, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterClipboardFormat(string name);
    [DllImport("kernel32.dll")]
    private static extern nuint GlobalSize(nint handle);
    [DllImport("kernel32.dll")]
    private static extern nint GlobalLock(nint handle);
    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalUnlock(nint handle);
    [DllImport("ole32.dll")]
    private static extern void ReleaseStgMedium(ref STGMEDIUM medium);
}
