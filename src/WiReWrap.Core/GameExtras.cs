using System.Text.Json;
using System.Text.Json.Serialization;

namespace WiReWrap.Core;

public enum LinkKind { Widescreen, Patch, Engine, Extension, NormalMaps, ModManager, Renderer }

/// <summary>Something by others that helps a game. It is only pointed to: this program neither downloads nor installs it.</summary>
public sealed record GameLink(LinkKind Kind, string Name, string Url);

/// <summary>What the program knows about a game besides its wrappers: which films it starts without, and what others have made for it.</summary>
public sealed record GameExtras
{
    /// <summary>In the game list.</summary>
    public required string Name { get; init; }
    /// <summary>Ends of paths, with * and ? in the names.</summary>
    public string[] Intros { get; init; } = [];
    /// <summary>The game does not start if a film is missing, so none is offered to be set aside.</summary>
    public bool NeedsVideos { get; init; }
    /// <summary>Where the list of films comes from.</summary>
    public string? Source { get; init; }
    public GameLink[] Links { get; init; } = [];

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, RespectNullableAnnotations = true, Converters = { new JsonStringEnumConverter(null, false) },
    };

    private static readonly Lazy<Dictionary<string, GameExtras>> ByName = new(() =>
    {
        using var s = typeof(GameExtras).Assembly.GetManifestResourceStream("extras.json")!;
        return JsonSerializer.Deserialize<GameExtras[]>(s, Json)!.ToDictionary(e => e.Name);
    });

    public static IReadOnlyCollection<GameExtras> All => ByName.Value.Values;

    public static GameExtras? For(GameInfo? info) => info is null ? null : ByName.Value.GetValueOrDefault(info.Name);
}
