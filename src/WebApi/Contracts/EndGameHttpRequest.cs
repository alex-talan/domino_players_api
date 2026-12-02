using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Application.Players;

namespace WebApi.Contracts;

/// <summary>Reports the Master's team result and this player's optional final hand.</summary>
public sealed class EndGameHttpRequest : IValidatableObject
{
    /// <summary>True for both winning teammates; false for both losing teammates.</summary>
    [JsonRequired]
    [JsonPropertyName("win")]
    [Required]
    public bool? Win { get; init; }

    [JsonPropertyName("your_tiles")]
    public int[]? YourTiles { get; init; }

    /// <summary>Optional diagnostic game identifier assigned by the Master.</summary>
    [JsonPropertyName("game_id")]
    public Guid? GameId { get; init; }

    /// <summary>Optional last requested turn number of the game.</summary>
    [JsonPropertyName("turn")]
    [Range(1, int.MaxValue)]
    public int? Turn { get; init; }

    /// <summary>Optional seat the notification is addressed to (p0–p3).</summary>
    [JsonPropertyName("player")]
    [RegularExpression("^p[0-3]$")]
    public string? Player { get; init; }

    /// <summary>Optional end reason: domino, blocked, forfeit or no_contest.</summary>
    [JsonPropertyName("reason")]
    [RegularExpression("^(domino|blocked|forfeit|no_contest)$")]
    public string? Reason { get; init; }

    /// <summary>Optional winning team (Team0 or Team1); null when no team won.</summary>
    [JsonPropertyName("winning_team")]
    [RegularExpression("^Team[01]$")]
    public string? WinningTeam { get; init; }

    public GameEndDetails ToDetails() => new(GameId, Player, Reason, WinningTeam);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (YourTiles is null)
        {
            yield break;
        }

        if (YourTiles.Length > 7 || YourTiles.Any(tile => tile is < 0 or > 27)
            || YourTiles.Distinct().Count() != YourTiles.Length)
        {
            yield return new ValidationResult(
                "Final hand must contain zero to seven unique tile identifiers from 0 to 27.", [nameof(YourTiles)]);
        }
    }
}