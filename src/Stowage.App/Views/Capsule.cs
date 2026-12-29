using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Stowage.App.Views;

/// <summary>
/// The capsule from the icon as a progress bar. A backup fills its first half while encrypting and the second half
/// while verifying, a restore fills the whole capsule. The value always belongs to the current half.
/// </summary>
public sealed class Capsule : ProgressBar
{
    public static readonly DependencyProperty HasTwoPartsProperty = Register<bool>(nameof(HasTwoParts));

    public static readonly DependencyProperty IsSecondPartProperty = Register<bool>(nameof(IsSecondPart));

    public static readonly DependencyProperty TrackProperty = Register<Brush>(nameof(Track));

    public static readonly DependencyProperty FirstFillProperty = Register<Brush>(nameof(FirstFill));

    public static readonly DependencyProperty SecondFillProperty = Register<Brush>(nameof(SecondFill));

    public static readonly DependencyProperty OutlineProperty = Register<Brush>(nameof(Outline));

    private const double Gap = 6;
    private const double InnerRadius = 8;
    private const double GlowWidth = 0.35;

    /// <summary>Position of the light that moves through the current part while the progress is not known.</summary>
    private static readonly DependencyProperty GlowProperty = Register<double>("Glow");

    // The capsule draws itself.
    public Capsule() => Template = null;

    public bool HasTwoParts
    {
        get => (bool)GetValue(HasTwoPartsProperty);
        set => SetValue(HasTwoPartsProperty, value);
    }

    public bool IsSecondPart
    {
        get => (bool)GetValue(IsSecondPartProperty);
        set => SetValue(IsSecondPartProperty, value);
    }

    public Brush? Track
    {
        get => (Brush?)GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    public Brush? FirstFill
    {
        get => (Brush?)GetValue(FirstFillProperty);
        set => SetValue(FirstFillProperty, value);
    }

    public Brush? SecondFill
    {
        get => (Brush?)GetValue(SecondFillProperty);
        set => SetValue(SecondFillProperty, value);
    }

    /// <summary>Visible only in high contrast.</summary>
    public Brush? Outline
    {
        get => (Brush?)GetValue(OutlineProperty);
        set => SetValue(OutlineProperty, value);
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == ValueProperty)
        {
            InvalidateVisual();
        }
        else if (e.Property == IsIndeterminateProperty || e.Property == IsVisibleProperty)
        {
            bool isMoving = IsIndeterminate && IsVisible && SystemParameters.ClientAreaAnimation;
            var animation = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(1.6)) { RepeatBehavior = RepeatBehavior.Forever };
            Timeline.SetDesiredFrameRate(animation, 30);
            BeginAnimation(GlowProperty, isMoving ? animation : null);
        }
    }

    protected override void OnRender(DrawingContext drawing)
    {
        double outer = ActualHeight / 2;
        if (!HasTwoParts)
        {
            DrawPart(drawing, new Rect(RenderSize), outer, outer, Value, FirstFill, isCurrent: true);
            return;
        }

        var size = new Size(Math.Max(0, (ActualWidth - Gap) / 2), ActualHeight);
        DrawPart(drawing, new Rect(size), outer, InnerRadius, IsSecondPart ? 1 : Value, FirstFill, isCurrent: !IsSecondPart);
        DrawPart(drawing, new Rect(new Point(size.Width + Gap, 0), size), InnerRadius, outer, IsSecondPart ? Value : 0, SecondFill, isCurrent: IsSecondPart);
    }

    private void DrawPart(DrawingContext drawing, Rect area, double left, double right, double value, Brush? fill, bool isCurrent)
    {
        if (area.Width < left + right)
        {
            return;
        }

        Geometry shape = CreateShape(area, left, right);
        drawing.DrawGeometry(Track, null, shape);
        if (value > 0)
        {
            drawing.DrawGeometry(fill, null, Slice(shape, area, 0, value));
        }

        double glow = (double)GetValue(GlowProperty);
        if (isCurrent && glow > 0)
        {
            double end = glow * (1 + GlowWidth);
            drawing.PushOpacity(0.5);
            drawing.DrawGeometry(fill, null, Slice(shape, area, Math.Max(0, end - GlowWidth), Math.Min(1, end)));
            drawing.Pop();
        }

        drawing.DrawGeometry(null, new Pen(Outline, 1), shape);
    }

    private static Geometry Slice(Geometry shape, Rect area, double from, double to) => Geometry.Combine(
        shape,
        new RectangleGeometry(new Rect(area.X + (area.Width * from), area.Y, area.Width * (to - from), area.Height)),
        GeometryCombineMode.Intersect,
        null);

    private static StreamGeometry CreateShape(Rect area, double left, double right)
    {
        var shape = new StreamGeometry();
        using (StreamGeometryContext context = shape.Open())
        {
            context.BeginFigure(new Point(area.Left + left, area.Top), isFilled: true, isClosed: true);
            context.LineTo(new Point(area.Right - right, area.Top), true, false);
            Turn(context, new Point(area.Right, area.Top + right), right);
            context.LineTo(new Point(area.Right, area.Bottom - right), true, false);
            Turn(context, new Point(area.Right - right, area.Bottom), right);
            context.LineTo(new Point(area.Left + left, area.Bottom), true, false);
            Turn(context, new Point(area.Left, area.Bottom - left), left);
            context.LineTo(new Point(area.Left, area.Top + left), true, false);
            Turn(context, new Point(area.Left + left, area.Top), left);
        }

        shape.Freeze();
        return shape;
    }

    private static void Turn(StreamGeometryContext context, Point end, double radius) =>
        context.ArcTo(end, new Size(radius, radius), 0, false, SweepDirection.Clockwise, true, false);

    private static DependencyProperty Register<T>(string name) => DependencyProperty.Register(
        name,
        typeof(T),
        typeof(Capsule),
        new FrameworkPropertyMetadata(default(T), FrameworkPropertyMetadataOptions.AffectsRender));
}
