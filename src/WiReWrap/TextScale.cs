using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;
using Microsoft.Win32;

namespace WiReWrap;

/// <summary>
/// "Text size" from the accessibility settings of Windows, 100 to 225 %. WPF does not follow it by itself. As in
/// Windows' own programs, small text grows by more than large text.
/// </summary>
public sealed class TextScale : INotifyPropertyChanged
{
    public static TextScale Current { get; } = new();
    public event PropertyChangedEventHandler? PropertyChanged;

    public double Factor { get; private set; } = Read();

    /// <summary>Takes over what is set in Windows by now, or the value given.</summary>
    public void Refresh(double? factor = null)
    {
        var now = Math.Clamp(factor ?? Read(), 1, 2.25);
        if (now == Factor) return;
        Factor = now;
        PropertyChanged?.Invoke(this, new(nameof(Factor)));
    }

    /// <summary>The size of a text, or the height of its line.</summary>
    public double Font(double size) => size + Math.Max(18 - Math.E * Math.Log(size), 0) * (Factor - 1);

    /// <summary>The size of something that has to have room for text.</summary>
    public double Fit(double size) => Math.Round(size * Font(14) / 14);

    private static double Read()
    {
        try { return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Accessibility", "TextScaleFactor", 100) is int percent ? Math.Clamp(percent / 100.0, 1, 2.25) : 1; }
        catch (Exception e) when (e is System.IO.IOException or System.Security.SecurityException) { return 1; }
    }
}

/// <summary>In XAML, l:Font with a number: the size of a text or its line, scaled as set in Windows.</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class FontExtension(double size) : SizeExtension(size, TextScale.Current.Font);

/// <summary>In XAML, l:Fit with a number: a width or height that grows with the text in it.</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class FitExtension(double size) : SizeExtension(size, TextScale.Current.Fit);

public abstract class SizeExtension(double size, Func<double, double> scale) : MarkupExtension
{
    [ConstructorArgument("size")]
    public double Size { get; set; } = size;

    public override object ProvideValue(IServiceProvider services) =>
        new Binding(nameof(TextScale.Factor)) { Source = TextScale.Current, Mode = BindingMode.OneWay, Converter = new Converter(Size, scale) }.ProvideValue(services);

    private sealed class Converter(double size, Func<double, double> scale) : IValueConverter
    {
        public object Convert(object value, Type type, object parameter, CultureInfo culture) => type == typeof(GridLength) ? new GridLength(scale(size)) : scale(size);
        public object ConvertBack(object value, Type type, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
