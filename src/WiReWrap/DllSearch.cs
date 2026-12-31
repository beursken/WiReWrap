using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

// (the folder of the program is mostly the one for downloads: a DLL that has got in there must not be taken for one of Windows)
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace WiReWrap;

/// <summary>Libraries that are asked for by their bare name come from Windows' own folder only.</summary>
internal static partial class DllSearch
{
    private const uint System32Only = 0x800;

#pragma warning disable CA2255 // (it has to be in force before anything of WPF is loaded)
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Restrict() => SetDefaultDllDirectories(System32Only);

    [DllImport("kernel32.dll", ExactSpelling = true)] private static extern bool SetDefaultDllDirectories(uint directories);
}
