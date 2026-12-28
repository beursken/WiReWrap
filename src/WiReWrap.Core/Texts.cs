using System.ComponentModel;
using System.Globalization;
using System.Text.Json;

namespace WiReWrap.Core;

public sealed record Language(string Code, string Name);

/// <summary>
/// The texts of the program. The English text stands in the code and is the key; Lang/xx.json holds the translations.
/// Where one is missing, the English text is shown.
/// </summary>
public sealed class Texts : INotifyPropertyChanged
{
    /// <summary>To add a language: put its file into Lang and a line here (see CONTRIBUTING.md).</summary>
    public static IReadOnlyList<Language> Languages { get; } =
        [new("de", "Deutsch"), new("en", "English"), new("es", "Español"), new("fr", "Français")];

    public static Texts Current { get; } = new();

    private IReadOnlyDictionary<string, string> _texts = new Dictionary<string, string>();

    /// <summary>Changes with the language; bindings listen to it.</summary>
    public string Code { get; private set; } = "en";
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Takes the given language, or that of Windows, or English.</summary>
    public void Use(string? code)
    {
        code = Pick(code, CultureInfo.CurrentUICulture);
        _texts = Load(code);
        Code = code;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Code)));
    }

    internal static string Pick(string? chosen, CultureInfo windows) =>
        (chosen ?? windows.TwoLetterISOLanguageName) is var code && Languages.Any(l => l.Code == code) ? code : "en";

    internal static IReadOnlyDictionary<string, string> Load(string code)
    {
        if (code == "en") return new Dictionary<string, string>();
        using var s = typeof(Texts).Assembly.GetManifestResourceStream($"Lang.{code}.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, string>>(s)!;
    }

    public static string T(string english) => Current._texts.GetValueOrDefault(english, english);
    public static string F(string english, params object?[] values) => string.Format(CultureInfo.CurrentCulture, T(english), values);
    /// <summary>One or several: {0} is the number.</summary>
    public static string N(int n, string one, string many, params object?[] more) => F(n == 1 ? one : many, [n, .. more]);
    /// <summary>Marks a text that is translated only where it is shown.</summary>
    public static string Mark(string english) => english;
}
