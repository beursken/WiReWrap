using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using WiReWrap.Core;
using Xunit;

namespace WiReWrap.Tests;

public partial class TextTests
{
    /// <summary>Names and terms that stay as they are in every language.</summary>
    private static readonly HashSet<string> Neutral =
        ["EAX", "HRTF", "UHJ", "TSME", "CMSS-3D", "Aureal A3D 2.0", "Mono", "Dither", "Spline", "Crossfeed", "FIR 256", "3D7.1", "BSinc 12", "BSinc 24", "BSinc 48", "WAV", "CAF", "AL_SOFT_buffer_sub_data",
         "GeForce 9800 GT", "GeForce FX 5700 Ultra", "GeForce4 Ti 4800", "ATI Radeon 8500", "Matrox Parhelia-512", "Direct3D 11", "Glide (3dfx)",
         "Voodoo Graphics", "Voodoo Rush", "Voodoo2", "Voodoo Banshee",
         "Windows 95", "Windows 98", "Windows Me", "Windows 2000", "Windows XP", "Windows Vista", "Windows 7", "Windows NT 4", "2x", "4x", "8x", "16x"];

    public static TheoryData<string> Translated => [.. Texts.Languages.Select(l => l.Code).Where(c => c != "en")];

    private static string Source([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(here, @"..\..\..\src"));

    private static HashSet<string> Used()
    {
        var used = new HashSet<string>();
        foreach (var file in Directory.EnumerateFiles(Source(), "*.*", SearchOption.AllDirectories).Where(f => f.EndsWith(".cs") || f.EndsWith(".xaml")))
        {
            var s = File.ReadAllText(file);
            foreach (Match m in InXaml().Matches(s)) used.Add(WebUtility.HtmlDecode(m.Groups[1].Value));
            foreach (Match m in InCode().Matches(s))
                foreach (Match text in Literal().Matches(m.Value)) used.Add(Regex.Unescape(text.Groups[1].Value));
        }
        foreach (var o in Enum.GetValues<ComponentKind>().SelectMany(OptionFile.OptionsOf))
        {
            used.UnionWith([o.Group, o.Title, o.Help, .. o.Choices.Where(c => c.Label != c.Value).Select(c => c.Label)]);
            if (o.Type == OptionType.File) used.Add(o.Filter);
            if (o.Link is { } link) used.Add(link.Text);
        }
        foreach (var p in Profile.All) used.UnionWith([p.Title, p.Help]);
        used.UnionWith([GameScanner.PlainFolder, GameScanner.OwnFolder, GameScanner.ByHand, GameScanner.RegistryKeys, GameScanner.InstalledPrograms]);
        used.UnionWith(GameDatabase.LoadEmbedded().Games.Select(g => g.Note));
        used.UnionWith(Recommendation.All.SelectMany(r => r.Fixes.Select(f => f.Why).Append(r.Why).Append(r.InSurround?.Why ?? r.Why)));
        used.Remove("");
        used.ExceptWith(Neutral);
        return used;
    }

    [Theory]
    [InlineData(null, "de-AT", "de"), InlineData(null, "fr-CA", "fr"), InlineData(null, "en-GB", "en"), InlineData(null, "it-IT", "en"), InlineData("es", "de-DE", "es"), InlineData("xx", "de-DE", "en")]
    public void SpeaksTheLanguageOfWindowsOrEnglish(string? chosen, string windows, string expected) =>
        Assert.Equal(expected, Texts.Pick(chosen, CultureInfo.GetCultureInfo(windows)));

    [Theory, MemberData(nameof(Translated))]
    public void EveryTextIsTranslatedAndNoneIsLeftOver(string code)
    {
        var (used, texts) = (Used(), Texts.Load(code));
        Assert.True(used.Count > 250, "The texts were not found in the source code.");
        Assert.Equal([], used.Where(t => !texts.ContainsKey(t) && t.Any(char.IsLetter)));
        Assert.Equal([], texts.Keys.Where(t => !used.Contains(t)));
    }

    [Theory, MemberData(nameof(Translated))]
    public void TranslationsKeepPlaceholdersAndFileFilters(string code)
    {
        foreach (var (english, text) in Texts.Load(code))
        {
            Assert.False(string.IsNullOrWhiteSpace(text), english);
            Assert.Equal(Placeholder().Matches(english).Select(m => m.Value).Distinct().Order(), Placeholder().Matches(text).Select(m => m.Value).Distinct().Order());
            Assert.Equal(english.Split('|').Where((_, i) => i % 2 == 1), text.Split('|').Where((_, i) => i % 2 == 1));
        }
    }

    [Fact]
    public void UnknownLanguageFallsBackToEnglish()
    {
        var t = new Texts();
        t.Use("xx");
        Assert.Equal("en", t.Code);
        t.Use("de");
        Assert.Equal("de", t.Code);
    }

    [GeneratedRegex(@"\{l:T '([^']*)'\}")] private static partial Regex InXaml();
    // the literals of a call that are its texts: the first, and with N the second
    [GeneratedRegex(@"Texts\.(?:[TF]|Mark)\(\s*""(?:[^""\\]|\\.)*""|Texts\.N\([^""]*""(?:[^""\\]|\\.)*"",\s*""(?:[^""\\]|\\.)*""")] private static partial Regex InCode();
    [GeneratedRegex(@"""((?:[^""\\]|\\.)*)""")] private static partial Regex Literal();
    [GeneratedRegex(@"\{\d[^}]*\}")] private static partial Regex Placeholder();
}
