using Application.Players;
using Domain.Domino;
using Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Infrastructure.Players;

public sealed class LoggingPlayerResultRecorder(
    ILogger<LoggingPlayerResultRecorder> logger,
    IOptions<PlayerOptions> playerOptions) : IPlayerResultRecorder
{
    private const string MoveTemplate =
        "[{PlayerName}] [{PlayerId}/{TeamId}] TURN:{Turn} - TABLE:[{Table}] - My Tiles:[{YourTiles}] - My Move:({Tile}, {Position})";

    private const string ResultTemplate = "[{PlayerName}] [{PlayerId}/{TeamId}] Winning team: {WinningTeamId}. My team {Outcome}.";

    public void RecordMove(TurnState turn, TileMove move, int? turnNumber = null, Guid? gameId = null)
    {
        object turnText = turnNumber.HasValue ? turnNumber.Value : "unavailable";
        string table = string.Join(", ", turn.Table);
        string yourTiles = string.Join(", ", turn.YourTiles);
        string teamId = DominoTeams.GetTeamId(playerOptions.Value.Id);
        if (gameId is null)
        {
            logger.LogInformation(MoveTemplate,
                playerOptions.Value.Name, playerOptions.Value.Id, teamId, turnText, table, yourTiles, move.Tile, move.Position);
        }
        else
        {
            logger.LogInformation(MoveTemplate + " | game_id:{GameId}",
                playerOptions.Value.Name, playerOptions.Value.Id, teamId, turnText, table, yourTiles, move.Tile, move.Position, gameId);
        }
    }

    public void Record(bool win, IReadOnlyList<int>? finalTiles = null, GameEndDetails? details = null)
    {
        string teamId = DominoTeams.GetTeamId(playerOptions.Value.Id);
        string winningTeamId = win ? teamId : teamId == "Team0" ? "Team1" : "Team0";
        string outcome = win ? "wins" : "loses";
        // The suffix is empty without Master diagnostics, so the documented message stays unchanged.
        logger.LogInformation(ResultTemplate + "{Details}",
            playerOptions.Value.Name, playerOptions.Value.Id, teamId, winningTeamId, outcome, FormatDetails(details));

        if (finalTiles is null)
        {
            logger.LogInformation("[{PlayerName}] [{PlayerId}/{TeamId}] Final Tiles: unavailable",
                playerOptions.Value.Name, playerOptions.Value.Id, teamId);
        }
        else
        {
            logger.LogInformation("[{PlayerName}] [{PlayerId}/{TeamId}] Final Tiles:[{FinalTiles}]",
                playerOptions.Value.Name, playerOptions.Value.Id, teamId, string.Join(", ", finalTiles));
        }
    }

    public void RecordSeatMismatch(string configuredSeat, string requestedSeat, bool rejected) =>
        logger.LogWarning(
            "[{PlayerName}] [{PlayerId}/{TeamId}] Seat mismatch: configured {ConfiguredSeat} but asked to play as {RequestedSeat}. {Action}",
            playerOptions.Value.Name, configuredSeat, DominoTeams.GetTeamId(configuredSeat), configuredSeat, requestedSeat,
            rejected ? "Request rejected (Player:StrictSeat)." : "Answering anyway.");

    private static string FormatDetails(GameEndDetails? details)
    {
        if (details is null)
        {
            return string.Empty;
        }

        string outcome = details.HasOutcome
            ? $" | player:{details.Player ?? "unavailable"} reason:{details.Reason ?? "unavailable"} winning_team:{details.WinningTeam ?? "unavailable"}"
            : string.Empty;
        string gameId = details.GameId is { } id ? $" | game_id:{id}" : string.Empty;
        return outcome + gameId;
    }
}
