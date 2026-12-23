using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace MarllersShakeNLaunch;

internal sealed class ExclusionRange : StackPanel
{
    private readonly Canvas track = new() { Height = 30, Background = Brushes.Transparent };
    private readonly Border rail = new() { Height = 6, Background = Brushes.White };
    private readonly Border selected = new() { Height = 6, Background = Brushes.LimeGreen };
    private readonly Thumb left = new() { Width = 16, Height = 24 };
    private readonly Thumb right = new() { Width = 16, Height = 24 };
    private readonly TextBlock labels = Ui.Text("");
    private double leftPosition;
    private double rightPosition;
    public int Left { get; private set; }
    public int Right { get; private set; }

    public ExclusionRange(int leftValue, int rightValue)
    {
        Left = leftValue;
        Right = rightValue;
        leftPosition = leftValue;
        rightPosition = rightValue;
        Children.Add(labels);
        Children.Add(track);
        track.Children.Add(rail);
        track.Children.Add(selected);
        track.Children.Add(left);
        track.Children.Add(right);
        track.SizeChanged += (_, _) => Update();
        left.DragDelta += (_, e) => Move(true, e.HorizontalChange);
        right.DragDelta += (_, e) => Move(false, e.HorizontalChange);
        Update();
    }

    private void Move(bool first, double delta)
    {
        if (track.ActualWidth <= 16) return;
        double step = delta * 100 / (track.ActualWidth - 16);
        if (first) { leftPosition = Math.Clamp(leftPosition + step, 0, 99 - Right); Left = (int)Math.Round(leftPosition); }
        else { rightPosition = Math.Clamp(rightPosition - step, 0, 99 - Left); Right = (int)Math.Round(rightPosition); }
        Update();
    }

    private void Update()
    {
        labels.Text = I18n.V($"左の除外範囲 {Left}%　 |　 {Right}% 右の除外範囲", $"Left excluded: {Left}%  |  Right excluded: {Right}%", $"左侧排除：{Left}%  |  右侧排除：{Right}%", $"左側排除：{Left}%  |  右側排除：{Right}%");
        double width = Math.Max(0, track.ActualWidth - 16);
        double a = width * Left / 100;
        double b = width * (100 - Right) / 100;
        Canvas.SetLeft(rail, 8); Canvas.SetTop(rail, 12); rail.Width = width;
        Canvas.SetLeft(selected, a + 8); Canvas.SetTop(selected, 12); selected.Width = b - a;
        Canvas.SetLeft(left, a); Canvas.SetTop(left, 3);
        Canvas.SetLeft(right, b); Canvas.SetTop(right, 3);
    }
}
