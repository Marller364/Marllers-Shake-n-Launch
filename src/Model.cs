using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace MarllersShakeNLaunch;

internal sealed class LauncherItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public string IconPath { get; set; } = "";
    public int IconIndex { get; set; }
    public string Arguments { get; set; } = "";
    public string WorkingDirectory { get; set; } = "";
}

internal sealed class ItemCategory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "未分類";
    public string Color { get; set; } = "";
    public string IconPath { get; set; } = "";
    public Guid? NextCategoryId { get; set; }
    public List<LauncherItem> Items { get; set; } = [];
    public override string ToString() => Name;
}

internal sealed class Settings
{
    public int Version { get; set; } = 1;
    public bool GesturesEnabled { get; set; } = true;
    public bool PrimaryMonitorOnly { get; set; } = true;
    public bool BlockFullscreen { get; set; } = true;
    public int EdgeDepth { get; set; } = 30;
    public ShakeEdges ShakeEdge { get; set; } = ShakeEdges.Top;
    public PanelExpansion Expansion { get; set; } = PanelExpansion.Auto;
    public int Travel { get; set; } = 30;
    public int Reversals { get; set; } = 2;
    public int GestureTime { get; set; } = 1000;
    public int OpenTime { get; set; } = 300;
    public int LeaveTime { get; set; } = 500;
    public int CloseTime { get; set; } = 200;
    public bool LightTheme { get; set; }
    public string Language { get; set; } = "";
    public bool SetupComplete { get; set; }
    public string Palette { get; set; } = "";
    public string CustomBackground { get; set; } = "#181E2A";
    public string CustomAccent { get; set; } = "#8AB5FF";
    public int IconSize { get; set; } = 36;
    public int GridGap { get; set; } = 10;
    public int PanelWidth { get; set; } = 620;
    public int TabPosition { get; set; } = 0;
    public int ButtonPosition { get; set; } = 100;
    public int TabSize { get; set; } = 1;
    public int ButtonSize { get; set; } = 1;
    public int BackgroundOpacity { get; set; } = 100;
    public int ControlsOpacity { get; set; } = 100;
    public int ExcludeLeft { get; set; } = 25;
    public int ExcludeRight { get; set; } = 25;
    public List<ItemCategory> Categories { get; set; } = [new()];

    public Zone Zone { get; set; } = new();
    public InboxOptions Inbox { get; set; } = new();
    public bool Multi { get; set; } = true;
    public void Validate()
    {
        if (Version != 1 || Categories is null || Categories.Count == 0)
            throw new InvalidDataException(I18n.T("対応していない設定形式です。"));
        var ids = new HashSet<Guid>();
        foreach (var category in Categories)
        {
            if (category is null || string.IsNullOrWhiteSpace(category.Name) ||
                category.Id == Guid.Empty || !ids.Add(category.Id) || category.Items is null)
                throw new InvalidDataException(I18n.T("カテゴリのデータが不正です。"));
            foreach (var item in category.Items)
            {
                if (item is null || string.IsNullOrWhiteSpace(item.Name) || string.IsNullOrWhiteSpace(item.Path) ||
                    item.Id == Guid.Empty || !ids.Add(item.Id))
                    throw new InvalidDataException(I18n.T("登録項目のデータが不正です。"));
                item.IconPath ??= "";
                item.Arguments ??= "";
                item.WorkingDirectory ??= "";
            }
        }
        Zone ??= new();
        Inbox ??= new();
        Inbox.Seen ??= [];
        if (Inbox.Target.HasValue && !Categories.Any(c=>c.Id==Inbox.Target)) Inbox.Target=null;
        Zone.Delay=Math.Clamp(Zone.Delay,0,3000);
        Zone.Opacity=Math.Clamp(Zone.Opacity,0,100);
        if(!PublicPalette.IsHex(Zone.Color)) Zone.Color="#58BFFF";
        Language = I18n.Normalize(Language) ?? "";
        if (Palette is not ("ocean" or "sage" or "custom")) Palette = "";
        if (!PublicPalette.IsHex(CustomBackground)) CustomBackground = "#181E2A";
        if (!PublicPalette.IsHex(CustomAccent)) CustomAccent = "#8AB5FF";
        if (!Enum.IsDefined(ShakeEdge)) ShakeEdge = ShakeEdges.Top;
        if (!Enum.IsDefined(Expansion)) Expansion = PanelExpansion.Auto;
        EdgeDepth = Math.Clamp(EdgeDepth, 1, 128);
        Travel = Math.Clamp(Travel, 5, 250);
        Reversals = Math.Clamp(Reversals, 1, 6);
        GestureTime = Math.Clamp(GestureTime, 200, 3000);
        OpenTime = Math.Clamp(OpenTime, 0, 800);
        LeaveTime = Math.Clamp(LeaveTime, 0, 3000);
        CloseTime = Math.Clamp(CloseTime, 0, 800);
        IconSize = Math.Clamp(IconSize, 20, 72);
        GridGap = Math.Clamp(GridGap, 0, 28);
        PanelWidth = Math.Clamp(PanelWidth, 320, 1920);
        TabPosition = Math.Clamp(TabPosition, 0, 100);
        ButtonPosition = Math.Clamp(ButtonPosition, 0, 100);
        TabSize = Math.Clamp(TabSize, 0, 3);
        ButtonSize = Math.Clamp(ButtonSize, 0, 3);
        BackgroundOpacity = Math.Clamp(BackgroundOpacity, 0, 100);
        ControlsOpacity = Math.Clamp(ControlsOpacity, 0, 100);
        ExcludeLeft = Math.Clamp(ExcludeLeft, 0, 99);
        ExcludeRight = Math.Clamp(ExcludeRight, 0, 99 - ExcludeLeft);
    }
}

internal sealed class SettingsStore(string path)
{
    private static readonly JsonSerializerOptions Format = new() { WriteIndented = true };
    public string Path { get; } = path;
    public string Previous => Path + ".previous";

    public static Settings Read(string path)
    {
        using var file = File.OpenRead(path);
        using var document = JsonDocument.Parse(file);
        if (document.RootElement.ValueKind != JsonValueKind.Object ||
            !document.RootElement.TryGetProperty(nameof(Settings.Version), out _) ||
            !document.RootElement.TryGetProperty(nameof(Settings.Categories), out _))
            throw new InvalidDataException(I18n.T("MGL の設定ファイルを選んでください。"));
        var settings = document.RootElement.Deserialize<Settings>(Format)
            ?? throw new InvalidDataException(I18n.T("設定が空です。"));
        if (!document.RootElement.TryGetProperty(nameof(Settings.ExcludeLeft), out _)) settings.ExcludeLeft = 0;
        if (!document.RootElement.TryGetProperty(nameof(Settings.ExcludeRight), out _)) settings.ExcludeRight = 0;
        settings.Validate();
        return settings;
    }

    public static Settings Clone(Settings settings) =>
        JsonSerializer.Deserialize<Settings>(JsonSerializer.SerializeToUtf8Bytes(settings, Format), Format)!;

    public void Write(Settings settings, bool keepPrevious = true) =>
        WriteTo(Path, settings, keepPrevious ? Previous : null);

    public static void WriteTo(string destination, Settings settings, string? previous = null)
    {
        settings.Validate();
        string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, settings, Format);
                file.Flush(flushToDisk: true);
            }
            if (File.Exists(destination))
                File.Replace(temporary, destination, previous, ignoreMetadataErrors: true);
            else
                File.Move(temporary, destination);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    public static void MoveMany(Settings s, HashSet<Guid> ids, Guid destination, Guid? before)
    {
        var target=s.Categories.First(c=>c.Id==destination);
        var moved=s.Categories.SelectMany(c=>c.Items).Where(i=>ids.Contains(i.Id)).ToList();
        if(before is Guid b && ids.Contains(b)) return;
        foreach(var c in s.Categories) c.Items.RemoveAll(i=>ids.Contains(i.Id));
        int index=target.Items.FindIndex(i=>i.Id==before);
        if(index<0) { AddItems(s,destination,moved); return; }
        target.Items.InsertRange(index,moved);
        var excess=target.Items.Skip(36).ToArray();
        if(excess.Length>0) { target.Items.RemoveRange(36,excess.Length); AddItems(s,destination,excess); }
    }

    public static void MoveItem(Settings settings, Guid dragged, Guid categoryId, Guid? before)
    {
        if (dragged == before)
            return;
        var source = settings.Categories.First(c => c.Items.Any(i => i.Id == dragged));
        var target = settings.Categories.First(c => c.Id == categoryId);
        var item = source.Items.First(i => i.Id == dragged);
        source.Items.Remove(item);
        int index = before.HasValue ? target.Items.FindIndex(i => i.Id == before) : -1;
        target.Items.Insert(index < 0 ? target.Items.Count : index, item);
        if (target.Items.Count > 36)
        {
            var overflow = target.Items.Skip(36).ToList();
            target.Items.RemoveRange(36, overflow.Count);
            AddItems(settings, target.Id, overflow);
        }
    }

    public static void AddItems(Settings settings, Guid categoryId, IEnumerable<LauncherItem> items)
    {
        var target = settings.Categories.First(c => c.Id == categoryId);
        string baseName = System.Text.RegularExpressions.Regex.Replace(target.Name, @" \d+$", "");
        var match = System.Text.RegularExpressions.Regex.Match(target.Name, @" (\d+)$");
        int suffix = match.Success && int.TryParse(match.Groups[1].Value, out int number) ? Math.Max(2, number + 1) : 2;
        foreach (var item in items)
        {
            var visited = new HashSet<Guid>();
            while (target.Items.Count >= 36)
            {
                visited.Add(target.Id);
                var next = target.NextCategoryId is Guid nextId
                    ? settings.Categories.FirstOrDefault(c => c.Id == nextId && !visited.Contains(c.Id)) : null;
                if (next is null && target.NextCategoryId is null)
                {
                    int index = settings.Categories.IndexOf(target);
                    string expected = baseName + " " + suffix;
                    if (index + 1 < settings.Categories.Count &&
                        settings.Categories[index + 1].Name.Equals(expected, StringComparison.OrdinalIgnoreCase))
                        next = settings.Categories[index + 1];
                }
                if (next is not null)
                {
                    target.NextCategoryId = next.Id;
                    target = next;
                    suffix++;
                    continue;
                }
                string name;
                do { name = baseName + " " + suffix++; }
                while (settings.Categories.Any(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)));
                next = new ItemCategory { Name = name };
                target.NextCategoryId = next.Id;
                settings.Categories.Insert(settings.Categories.IndexOf(target) + 1, next);
                target = next;
            }
            target.Items.Add(item);
        }
    }
}
