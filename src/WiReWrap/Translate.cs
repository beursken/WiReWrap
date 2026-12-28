using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;
using WiReWrap.Core;

namespace WiReWrap;

/// <summary>In XAML, l:T with an English text in quotes: the text in the current language, also after that has changed.</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TExtension(string text) : MarkupExtension
{
    private static readonly Converter Translate = new();

    [ConstructorArgument("text")]
    public string Text { get; set; } = text;

    public override object ProvideValue(IServiceProvider services) =>
        new Binding(nameof(Texts.Code)) { Source = Texts.Current, Mode = BindingMode.OneWay, Converter = Translate, ConverterParameter = Text }.ProvideValue(services);

    private sealed class Converter : IValueConverter
    {
        public object Convert(object value, Type type, object parameter, CultureInfo culture) => Texts.T((string)parameter);
        public object ConvertBack(object value, Type type, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
