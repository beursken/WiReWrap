using System.Windows;
using System.Windows.Controls;

namespace WiReWrap;

/// <summary>
/// As many columns as there is room for, up to three. The children go down the first column and then down the next.
/// Where a column begins depends on their weights and not on their heights, so that nothing changes sides when one is unfolded.
/// </summary>
public sealed class Columns : Panel
{
    private const double Gap = 16;
    private const int Most = 3;

    public static readonly DependencyProperty MinColumnProperty = DependencyProperty.Register(nameof(MinColumn), typeof(double), typeof(Columns), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure));
    /// <summary>There are two columns if both can be as wide as this. A third one comes only once all have their full width.</summary>
    public double MinColumn { get => (double)GetValue(MinColumnProperty); set => SetValue(MinColumnProperty, value); }

    public static readonly DependencyProperty MaxColumnProperty = DependencyProperty.Register(nameof(MaxColumn), typeof(double), typeof(Columns), new FrameworkPropertyMetadata(double.PositiveInfinity, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public double MaxColumn { get => (double)GetValue(MaxColumnProperty); set => SetValue(MaxColumnProperty, value); }

    public static readonly DependencyProperty WeightProperty = DependencyProperty.RegisterAttached("Weight", typeof(int), typeof(Columns), new FrameworkPropertyMetadata(1, FrameworkPropertyMetadataOptions.AffectsParentMeasure));
    public static int GetWeight(DependencyObject o) => (int)o.GetValue(WeightProperty);
    public static void SetWeight(DependencyObject o, int value) => o.SetValue(WeightProperty, value);

    /// <summary>In which column each child stands.</summary>
    private int[] _places = [];

    /// <summary>In which column each one goes, so that the longest is as short as it can be.</summary>
    public static int[] PlacesOf(IReadOnlyList<int> weights, int columns)
    {
        for (var limit = weights.DefaultIfEmpty().Max(); ; limit++)
        {
            // (from the end, so that what comes first has the shorter column)
            var (places, column, filled) = (new int[weights.Count], columns - 1, 0);
            for (var i = weights.Count - 1; i >= 0 && column >= 0; i--)
            {
                if (filled + weights[i] > limit) (column, filled) = (column - 1, 0);
                filled += weights[i];
                places[i] = column;
            }
            if (column >= 0) return [.. places.Select(p => p - column)];
        }
    }

    protected override Size MeasureOverride(Size available)
    {
        var children = InternalChildren.Cast<UIElement>().ToList();
        var all = available.Width;
        var columns = double.IsInfinity(all) || all < 2 * MinColumn + Gap ? 1 : Math.Clamp((int)((all + Gap) / (MaxColumn + Gap)), 2, Most);
        _places = PlacesOf([.. children.Select(GetWeight)], columns);
        var width = WidthOf(all);
        foreach (var c in children) c.Measure(new Size(width, double.PositiveInfinity));
        return new Size(double.IsInfinity(width) ? children.Select(c => c.DesiredSize.Width).DefaultIfEmpty().Max() : Used * (width + Gap) - Gap,
            children.Zip(_places).GroupBy(p => p.Second, p => SpaceFor(p.First)).Select(g => g.Sum()).DefaultIfEmpty().Max());
    }

    // (what is hidden leaves no gap)
    private static double SpaceFor(UIElement c) => c.DesiredSize.Height is > 0 and var height ? height + Gap : 0;

    private double WidthOf(double all) => Math.Min(MaxColumn, (all + Gap) / Used - Gap);
    private int Used => _places is [.., var last] ? last + 1 : 1;

    protected override Size ArrangeOverride(Size final)
    {
        var (width, y) = (WidthOf(final.Width), 0.0);
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            if (i > 0 && _places[i] != _places[i - 1]) y = 0;
            var c = InternalChildren[i];
            c.Arrange(new Rect(_places[i] * (width + Gap), y, width, c.DesiredSize.Height));
            y += SpaceFor(c);
        }
        return final;
    }
}
