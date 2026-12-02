using Domain.Domino;

namespace Application.Players;

public sealed class PlayerApplicationService(
    ITileSelectionStrategy tileSelectionStrategy,
    IPlayerResultRecorder playerResultRecorder,
    PlayerSeatPolicy? seatPolicy = null)
{
    public TileMove SelectMove(TurnState turn, int? turnNumber = null, Guid? gameId = null)
    {
        if (seatPolicy is not null && turn.ToPlay is not null && turn.ToPlay != seatPolicy.Id)
        {
            playerResultRecorder.RecordSeatMismatch(seatPolicy.Id, turn.ToPlay, seatPolicy.Strict);
            if (seatPolicy.Strict)
            {
                throw new SeatMismatchException(seatPolicy.Id, turn.ToPlay);
            }
        }

        TileMove move = tileSelectionStrategy.SelectMove(turn);
        playerResultRecorder.RecordMove(turn, move, turnNumber, gameId);
        return move;
    }

    public void RecordResult(bool win, IReadOnlyList<int>? finalTiles = null, GameEndDetails? details = null) =>
        playerResultRecorder.Record(win, finalTiles, details);
}
