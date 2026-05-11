using System.Windows;
using System.Windows.Media;

namespace WinOpt.App.Controls;

/// <summary>
/// Lightweight realtime sparkline. Draws an area chart from a <c>double[]</c> bound via <see cref="Values"/>.
/// Renders directly via <c>OnRender</c> — no nested templated controls, so it's cheap to refresh at 2 Hz.
/// </summary>
public sealed class Sparkline : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(double[]), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnRenderTrigger));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(Sparkline),
        new FrameworkPropertyMetadata(Brushes.SteelBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeThicknessProperty = DependencyProperty.Register(
        nameof(StrokeThickness), typeof(double), typeof(Sparkline),
        new FrameworkPropertyMetadata(1.5, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MinYProperty = DependencyProperty.Register(
        nameof(MinY), typeof(double), typeof(Sparkline),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaxYProperty = DependencyProperty.Register(
        nameof(MaxY), typeof(double), typeof(Sparkline),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender));

    public double[]? Values
    {
        get => (double[]?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public Brush Stroke { get => (Brush)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public double StrokeThickness { get => (double)GetValue(StrokeThicknessProperty); set => SetValue(StrokeThicknessProperty, value); }
    public double MinY { get => (double)GetValue(MinYProperty); set => SetValue(MinYProperty, value); }
    public double MaxY { get => (double)GetValue(MaxYProperty); set => SetValue(MaxYProperty, value); }

    private static void OnRenderTrigger(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((Sparkline)d).InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var values = Values;
        if (values is null || values.Length < 2) return;

        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        // Y range: explicit if MinY/MaxY set, otherwise auto-fit with a 5% top pad.
        double yMin = double.IsNaN(MinY) ? double.PositiveInfinity : MinY;
        double yMax = double.IsNaN(MaxY) ? double.NegativeInfinity : MaxY;
        if (double.IsNaN(MinY) || double.IsNaN(MaxY))
        {
            foreach (var v in values)
            {
                if (v < yMin) yMin = v;
                if (v > yMax) yMax = v;
            }
        }
        if (yMax <= yMin) yMax = yMin + 1; // guard against flat / empty data

        // Pad the top so the peak isn't flush against the card edge.
        double range = yMax - yMin;
        double padded = range * 1.08;

        double stepX = w / (values.Length - 1);
        var pts = new Point[values.Length];
        for (int i = 0; i < values.Length; i++)
        {
            double norm = (values[i] - yMin) / padded;
            double y = h - h * norm;
            // Clamp inside the box so a runaway outlier doesn't paint over the next card.
            if (y < 0) y = 0; else if (y > h) y = h;
            pts[i] = new Point(i * stepX, y);
        }

        // Fill area under curve (if a fill brush is set).
        if (Fill is not null)
        {
            var fig = new PathFigure { StartPoint = new Point(0, h) };
            foreach (var p in pts) fig.Segments.Add(new LineSegment(p, false));
            fig.Segments.Add(new LineSegment(new Point(w, h), false));
            fig.IsClosed = true;
            var geom = new PathGeometry();
            geom.Figures.Add(fig);
            geom.Freeze();
            dc.DrawGeometry(Fill, null, geom);
        }

        // Stroke the polyline.
        var pen = new Pen(Stroke, StrokeThickness) { LineJoin = PenLineJoin.Round };
        pen.Freeze();
        var sFig = new PathFigure { StartPoint = pts[0] };
        for (int i = 1; i < pts.Length; i++) sFig.Segments.Add(new LineSegment(pts[i], true));
        var sGeom = new PathGeometry();
        sGeom.Figures.Add(sFig);
        sGeom.Freeze();
        dc.DrawGeometry(null, pen, sGeom);
    }
}
