// SPDX-License-Identifier: GPL-3.0-or-later
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace DonO.App.Infrastructure;

public enum MascotActivity { Idle, Scan, Search, Clean }

/// <summary>H1. The animation illustrates processing, never a measure of files deleted.</summary>
public sealed class DriveMascot : FrameworkElement
{
    private static readonly Brush Teal = ColorBrush(0, 78, 70);
    private static readonly Brush Orange = ColorBrush(255, 137, 0);
    private static readonly Geometry Drive = MakeDrive();
    private readonly Stopwatch _clock = new();
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background)
    {
        Interval = TimeSpan.FromMilliseconds(50)
    };

    public static readonly DependencyProperty ActivityProperty = DependencyProperty.Register(
        nameof(Activity), typeof(MascotActivity), typeof(DriveMascot),
        new FrameworkPropertyMetadata(MascotActivity.Idle, FrameworkPropertyMetadataOptions.AffectsRender,
            (owner, _) => ((DriveMascot)owner).UpdatePlayback()));

    public MascotActivity Activity
    {
        get => (MascotActivity)GetValue(ActivityProperty);
        set => SetValue(ActivityProperty, value);
    }

    public DriveMascot()
    {
        _timer.Tick += (_, _) => InvalidateVisual();
        Loaded += (_, _) => UpdatePlayback();
        Unloaded += (_, _) => Stop();
        IsVisibleChanged += (_, _) => UpdatePlayback();
    }

    private void UpdatePlayback()
    {
        if (Activity != MascotActivity.Idle && IsLoaded && IsVisible && SystemParameters.ClientAreaAnimation)
        {
            _clock.Restart();
            _timer.Start();
        }
        else Stop();
    }

    private void Stop()
    {
        _timer.Stop();
        _clock.Reset();
        InvalidateVisual();
    }

    private static Brush ColorBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private static Geometry MakeDrive()
    {
        var shape = Geometry.Parse("M22,152 Q22,141 26,131 L49,80 Q55,62 76,62 H180 Q201,62 207,80 L230,131 Q234,141 234,152 V211 Q234,232 213,232 H43 Q22,232 22,211 Z");
        shape.Freeze();
        return shape;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double scale = Math.Min(ActualWidth, ActualHeight) / 256;
        dc.PushTransform(new ScaleTransform(scale, scale));
        Paint(dc, _timer.IsEnabled ? Activity : MascotActivity.Idle, _clock.Elapsed.TotalSeconds);
        dc.Pop();
    }

    internal static void Paint(DrawingContext dc, MascotActivity activity, double seconds)
    {
        dc.DrawRoundedRectangle(Teal, null, new Rect(0, 0, 256, 256), 54, 54);
        dc.DrawGeometry(Brushes.White, null, Drive);
        dc.DrawRoundedRectangle(Teal, null, new Rect(40, 207, 110, 15), 8, 8);
        dc.DrawEllipse(Teal, null, new Point(207, 214), 10, 10);

        bool thinking = activity == MascotActivity.Search;
        bool scanning = activity == MascotActivity.Scan;
        bool eating = activity == MascotActivity.Clean;
        double time = seconds % 2;
        double cycle = (seconds % 2.5) * 1.6;
        double bite = eating ? Math.Pow(Math.Sin(Math.PI * cycle), 4) : 0;
        double tilt = thinking ? -12 * Math.Sin(Math.PI * time / 2) : 0;
        dc.PushTransform(new RotateTransform(tilt, 113, 134));
        dc.PushTransform(new TranslateTransform(6 * bite, 0));
        double gap = .65 - .59 * bite;
        Sector(dc, Orange, gap, 2 * Math.PI - gap, 66);
        Sector(dc, Brushes.White, 3.77, 4.76, 67);
        Sector(dc, Teal, 3.86, 4.67, 66, 9);
        double blink = thinking ? Math.Min(1, Math.Abs(time - .8) * 9) : 1;
        dc.DrawEllipse(Teal, null, new Point(136, 96), 7.5, 1 + 6.5 * blink);
        dc.Pop();
        dc.Pop();

        if (thinking)
        {
            for (int i = 0; i < 3; i++)
                dc.DrawEllipse(Brushes.White, null, new Point(147 + 22 * i, 37 - 8 *
                    Math.Max(0, Math.Sin(2 * Math.PI * (time - .16 * i)))), 6, 6);
        }
        if (eating)
        {
            for (int i = 0; i < 4; i++)
            {
                double x = 118 + 26 * ((i + 4.5 - cycle) % 4);
                double size = 14 * Math.Clamp(Math.Min(x - 118, 222 - x) / 14, 0, 1);
                Block(dc, x, 134, size);
            }
        }
        else
        {
            Block(dc, 162, 134, 14);
            Block(dc, 184, 118, 13);
            Block(dc, 199, 140, 21);
            Block(dc, 177, 161, 14);
        }
        if (scanning)
        {
            double x = 155 + 43 * Math.Pow(Math.Sin(Math.PI * time / 2), 2);
            dc.DrawRoundedRectangle(Orange, null, new Rect(x, 103, 5, 74), 2, 2);
        }
    }

    private static void Block(DrawingContext dc, double x, double y, double size) =>
        dc.DrawRoundedRectangle(Teal, null, new Rect(x - size / 2, y - size / 2, size, size), 1, 1);

    private static void Sector(DrawingContext dc, Brush brush, double from, double to, double radius, double inset = 0)
    {
        Point At(double angle, double r) => new(113 + r * Math.Cos(angle), 134 + r * Math.Sin(angle));
        var shape = new StreamGeometry();
        using (var path = shape.Open())
        {
            path.BeginFigure(At((from + to) / 2, inset), true, true);
            path.LineTo(At(from, radius), true, false);
            path.ArcTo(At(to, radius), new Size(radius, radius), 0, to - from > Math.PI,
                SweepDirection.Clockwise, true, false);
        }
        shape.Freeze();
        dc.DrawGeometry(brush, null, shape);
    }
}
