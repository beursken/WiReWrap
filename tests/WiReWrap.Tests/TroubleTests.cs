using System.ComponentModel;
using System.Text;
using WiReWrap.Core;
using Xunit;

namespace WiReWrap.Tests;

/// <summary>What goes wrong is told in the user's words and stands in the log.</summary>
public class TroubleTests
{
    [Fact]
    public void SaysWhatIsWrongAndWithWhichFile()
    {
        using var t = new TempDir();
        File.WriteAllText(t["a.txt"], "x");
        using (new FileStream(t["a.txt"], FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var inUse = Trouble.TextOf(Assert.ThrowsAny<IOException>(() => File.ReadAllText(t["a.txt"])));
            Assert.StartsWith(Texts.T("Another program is using a file at the moment."), inUse);
            Assert.EndsWith($"({t["a.txt"]})", inUse);
        }
        Assert.EndsWith(@"(D:\Baldur's Gate\dsound.dll)", Trouble.TextOf(new UnauthorizedAccessException(@"Access to the path 'D:\Baldur's Gate\dsound.dll' is denied.")));
        var missing = Trouble.TextOf(Assert.ThrowsAny<IOException>(() => File.ReadAllText(t["b.txt"])));
        Assert.Contains(new Win32Exception(2).Message, missing);
        Assert.Contains(t["b.txt"], missing);
        Assert.DoesNotContain("Could not find", missing);
        Assert.Equal(Texts.T("There is no space left on the drive."), Trouble.TextOf(new IOException("x", unchecked((int)0x80070070))));
        Assert.Equal("as it is", Trouble.TextOf(new AggregateException(new UserException("as it is"))));
    }

    [Fact]
    public void LeadsToTheLogForWhatNobodyExpected()
    {
        var text = Trouble.TextOf(new NullReferenceException("Object reference not set"), @"C:\x\WiReWrap.log");
        Assert.Contains(@"C:\x\WiReWrap.log", text);
        Assert.DoesNotContain("Object reference", text);
    }

    [Fact]
    public void AnElevatedProcessHandsItsReasonBack()
    {
        var denied = new UserException("told", new UnauthorizedAccessException());
        Assert.IsType<UnauthorizedAccessException>(Trouble.FromExitCode(Trouble.ExitCodeOf(denied)));
        Assert.NotEqual(0, Trouble.ExitCodeOf(new UserException("only words")));
        Assert.Null(Trouble.FromExitCode(0));
    }

    [Theory]
    [InlineData("<html>Please sign in</html>"), InlineData("{}"), InlineData("null"), InlineData("[]")]
    public async Task AnAnswerThatIsNoneIsToldAsSuch(string answer)
    {
        using var t = new TempDir();
        var store = new ComponentStore(new AppPaths(t.Path, t.Path), new Fake(_ => Encoding.UTF8.GetBytes(answer)));
        foreach (var kind in Enum.GetValues<ComponentKind>()) await Assert.ThrowsAsync<UserException>(() => store.GetLatestAsync(kind));
    }

    [Theory]
    [InlineData(ComponentKind.DgVoodoo, "MS/x86/C:evil.dll"), InlineData(ComponentKind.DgVoodoo, "MS/x86/../evil.dll"), InlineData(ComponentKind.Xidi, "Xidi/Win32/C:evil.dll")]
    public void NothingLeadsOutOfTheFolder(ComponentKind kind, string entry) => Assert.Null(ComponentStore.Wanted(kind, entry));
}
