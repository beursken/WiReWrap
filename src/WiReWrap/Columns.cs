using System.Windows;
using System.Windows.Controls;

namespace WiReWrap;

/// <summary>
/// Two columns where there is room for them, else one. The children go down the first column and then down the second.
/// Where the second begins depends on their weights and not on their heights, so that nothing changes sides when one is unfolded.
/// </summary>
public sealed class Columns : Panel
{
    private const double Gap = 16;

    public static readonly DependencyProperty MinColumnProperty = DependencyProperty.Register(nameof(MinColumn), typeof(double), typeof(Columns), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure));
    /// <summary>There are two columns if both can be as wide as this.</summary>
    public double MinColumn { get => (double)GetValue(MinColumnProperty); set => SetValue(MinColumnProperty, value); }

    public static readonly DependencyProperty MaxColumnProperty = DependencyProperty.Register(nameof(MaxColumn), typeof(double), typeof(Columns), new FrameworkPropertyMetadata(double.PositiveInfinity, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public double MaxColumn { get => (double)GetValue(MaxColumnProperty); set => SetValue(MaxColumnProperty, value); }

    public static readonly DependencyProperty WeightProperty = DependencyProperty.RegisterAttached("Weight", typeof(int), typeof(Columns), new FrameworkPropertyMetadata(1, FrameworkPropertyMetadataOptions.AffectsParentMeasure));
    public static int GetWeight(DependencyObject o) => (int)o.GetValue(WeightProperty);
    public static void SetWeight(DependencyObject o, int value) => o.SetValue(WeightProperty, value);

    private int _split;

    /// <summary>How many go into the first column, so that the longer one is as short as it can be.</summary>
    public static int SplitOf(IReadOnlyList<int> weights)
    {
        var (split, least, first, all) = (weights.Count, int.MaxValue, 0, weights.Sum());
        for (var i = 1; i < weights.Count; i++)
        {
            first += weights[i - 1];
            if (Math.Max(first, all - first) is var longer && longer < least) (split, least) = (i, longer);
        }
        return split;
    }

    protected override Size MeasureOverride(Size available)
    {
        var children = InternalChildren.Cast<UIElement>().ToList();
        var isWide = !double.IsInfinity(available.Width) && available.Width >= 2 * MinColumn + Gap;
        _split = isWide ? SplitOf([.. children.Select(GetWeight)]) : children.Count;
        var width = WidthOf(available.Width);
        foreach (var c in children) c.Measure(new Size(width, double.PositiveInfinity));
        double Height(IEnumerable<UIElement> column) => column.Sum(SpaceFor);
        return new Size(double.IsInfinity(width) ? children.Select(c => c.DesiredSize.Width).DefaultIfEmpty().Max() : _split < children.Count ? 2 * width + Gap : width,
            Math.Max(Height(children.Take(_split)), Height(children.Skip(_split))));
    }

    // (what is hidden leaves no gap)
    private static double SpaceFor(UIElement c) => c.DesiredSize.Height is > 0 and var height ? height + Gap : 0;

    private double WidthOf(double all) => Math.Min(MaxColumn, _split < InternalChildren.Count ? (all - Gap) / 2 : all);

    protected override Size ArrangeOverride(Size final)
    {
        var (width, y) = (WidthOf(final.Width), 0.0);
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            if (i == _split) y = 0;
            var c = InternalChildren[i];
            c.Arrange(new Rect(i < _split ? 0 : width + Gap, y, width, c.DesiredSize.Height));
            y += SpaceFor(c);
        }
        return final;
    }
}
