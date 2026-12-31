namespace WiReWrap.Core;

/// <summary>
/// Protection against cheating, known by its files. What reaches as deep into a game as Special K can count as cheating
/// there, whatever it is used for.
/// </summary>
public static class AntiCheat
{
    // (the names of the files as in SteamDB's rules, see THIRD-PARTY-NOTICES.md)
    private static readonly Dictionary<string, string> Files = new(StringComparer.OrdinalIgnoreCase)
    {
        ["PnkBstrA.exe"] = "PunkBuster", ["pbsvc.exe"] = "PunkBuster", ["pbsv.dll"] = "PunkBuster", ["pbcl.dll"] = "PunkBuster",
        ["EasyAntiCheat_Setup.exe"] = "Easy Anti-Cheat", ["EasyAntiCheat_EOS_Setup.exe"] = "Easy Anti-Cheat", ["EasyAntiCheat.dll"] = "Easy Anti-Cheat", ["EasyAntiCheat_x64.dll"] = "Easy Anti-Cheat",
        ["BEService.exe"] = "BattlEye", ["BEService_x64.exe"] = "BattlEye",
        ["EAAntiCheat.Installer.exe"] = "EA anticheat",
        ["gameguard.des"] = "nProtect GameGuard",
        ["HSInst.dll"] = "HackShield",
        ["equ8_conf.json"] = "EQU8",
        ["Randgrid.sys"] = "Ricochet",
        ["TP3Helper.exe"] = "TenProtect",
        ["NEP2.dll"] = "NetEase Yidun", ["NeacSafe64.sys"] = "NetEase", ["NeacSafe64_ex.sys"] = "NetEase",
        ["BlackCall.aes"] = "BlackCipher", ["BlackCall64.aes"] = "BlackCipher", ["BlackCat64.sys"] = "BlackCipher",
        ["anybrainSDK.dll"] = "AnyBrain",
    };

    private static string? NameOf(string file) => Files.GetValueOrDefault(Path.GetFileName(file))
        ?? (Path.GetExtension(file).Equals(".xem", StringComparison.OrdinalIgnoreCase) ? "XIGNCODE3" : Path.GetFileName(Path.GetDirectoryName(file))!.Equals("AntiCheatExpert", StringComparison.OrdinalIgnoreCase) ? "AntiCheatExpert" : null);

    /// <summary>The names of what a game has, each once. None found does not mean that there is none.</summary>
    /// <param name="folder">Of the game as a whole; its program may lie further down.</param>
    public static IReadOnlyList<string> Find(string exe, string folder) =>
        [.. IntroVideos.Files(IntroVideos.RootOf(exe, folder)).Select(NameOf).OfType<string>().Distinct().Order(StringComparer.Ordinal)];
}
