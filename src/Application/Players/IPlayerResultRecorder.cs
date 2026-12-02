using Domain.Domino;

namespace Application.Players;

public interface IPlayerResultRecorder
{
    public void RecordMove(TurnState turn, TileMove move, int? turnNumber = null, Guid? gameId = null);

    public void Record(bool win, IReadOnlyList<int>? finalTiles = null, GameEndDetails? details = null);

    public void RecordSeatMismatch(string configuredSeat, string requestedSeat, bool rejected);
}

/// <summary>Optional diagnostic metadata supplied by the Master with an end notification.</summary>
public sealed record GameEndDetails(Guid? GameId = null, string? Player = null, string? Reason = null, string? WinningTeam = null)
{
    public bool HasOutcome => Player is not null || Reason is not null || WinningTeam is not null;
}
