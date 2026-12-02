namespace Infrastructure.Options;

public sealed class PlayerOptions
{
    public const string SectionName = "Player";

    public string Name { get; init; } = "Player";

    public string Id { get; init; } = "p0";

    public string Strategy { get; init; } = "Greedy";

    /// <summary>When true, /play requests for a seat other than <see cref="Id"/> are rejected with HTTP 400.</summary>
    public bool StrictSeat { get; init; }
}