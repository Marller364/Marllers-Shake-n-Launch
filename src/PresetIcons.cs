using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MarllersShakeNLaunch;

internal static class PresetIcons
{
    internal const string Prefix = "preset:";
    internal record Definition(string Id, string Name, string Path);
    internal static readonly IReadOnlyList<Definition> All = new[]
    {
        new Definition("tools", "工具", "M 14,3 A 5,5 0 0 0 10,10 L 3,17 L 7,21 L 14,14 A 5,5 0 0 0 21,8 L 17,11 L 14,8 L 17,4 Z"),
        new Definition("game", "ゲーム", "M 7,8 L 17,8 Q 20,8 21,12 L 22,17 Q 22,21 19,20 L 16,17 L 8,17 L 5,20 Q 2,21 2,17 L 3,12 Q 4,8 7,8 M 7,11 L 7,15 M 5,13 L 9,13 M 16,12 L 16,12.1 M 19,14 L 19,14.1"),
        new Definition("computer", "パソコン", "M 3,4 L 21,4 L 21,16 L 3,16 Z M 12,16 L 12,20 M 8,20 L 16,20"),
        new Definition("folder", "フォルダー", "M 3,5 L 9,5 L 11,8 L 21,8 L 21,19 L 3,19 Z"),
        new Definition("code", "プログラム", "M 8,6 L 3,12 L 8,18 M 16,6 L 21,12 L 16,18 M 14,4 L 10,20"),
        new Definition("image", "画像", "M 3,4 L 21,4 L 21,20 L 3,20 Z M 4,17 L 9,12 L 12,15 L 15,12 L 20,17 M 16,8 L 16,8.1"),
        new Definition("music", "音楽", "M 10,17 L 10,5 L 19,3 L 19,15 M 10,17 C 10,20 5,21 5,18 C 5,16 8,15 10,16 M 19,15 C 19,18 14,19 14,16 C 14,14 17,13 19,14"),
        new Definition("video", "動画", "M 3,5 L 21,5 L 21,19 L 3,19 Z M 10,9 L 16,12 L 10,15 Z"),
        new Definition("web", "インターネット", "M 12,2 A 10,10 0 1 0 12,22 A 10,10 0 1 0 12,2 M 2,12 L 22,12 M 12,2 C 6,7 6,17 12,22 M 12,2 C 18,7 18,17 12,22"),
        new Definition("chip", "電子工作", "M 6,6 L 18,6 L 18,18 L 6,18 Z M 9,9 L 15,9 L 15,15 L 9,15 Z M 9,3 L 9,6 M 15,3 L 15,6 M 9,18 L 9,21 M 15,18 L 15,21 M 3,9 L 6,9 M 3,15 L 6,15 M 18,9 L 21,9 M 18,15 L 21,15")
    };

    internal static Definition? Find(string? value) => value is not null && value.StartsWith(Prefix, StringComparison.Ordinal)
        ? All.FirstOrDefault(x => x.Id == value.Substring(Prefix.Length)) : null;

    internal static FrameworkElement Create(Definition definition, double size, Brush? color = null)
    {
        var path = new Path
        {
            Data = Geometry.Parse(definition.Path), Width = size, Height = size, Stretch = Stretch.Uniform,
            StrokeThickness = 1.8, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Center
        };
        if (color is null) path.SetResourceReference(Shape.StrokeProperty, "Ink");
        else path.Stroke = color;
        return path;
    }
}
