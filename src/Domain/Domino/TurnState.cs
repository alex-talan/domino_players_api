namespace Domain.Domino;

/// <summary>
/// The supplied state of one turn. <paramref name="ToPlay"/> and <paramref name="Histories"/> (p0..p3, null when
/// disqualified) are optional public context used only by history-aware strategies.
/// </summary>
public sealed record TurnState(
    IReadOnlyList<int> Table,
    int? Head,
    int? Tail,
    IReadOnlyList<int> YourTiles,
    string? ToPlay = null,
    IReadOnlyList<IReadOnlyList<int>?>? Histories = null);

public sealed record TileMove(int Tile, string Position)
{
    public static TileMove Pass { get; } = new(-1, string.Empty);
}
