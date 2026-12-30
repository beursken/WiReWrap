namespace WiReWrap.Core;

/// <summary>What DXVK draws with. It comes with the driver of the graphics card.</summary>
public static class Vulkan
{
    /// <summary>Whether a driver has brought it for programs of this architecture. Which version the card can do is not told by this.</summary>
    public static bool IsInstalled(Bits bits) => File.Exists(Path.Combine(VcRuntime.Folder(bits), "vulkan-1.dll"));
}
