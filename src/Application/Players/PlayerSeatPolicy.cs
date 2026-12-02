namespace Application.Players;

/// <summary>The seat this instance is configured for and whether requests for another seat are rejected.</summary>
public sealed record PlayerSeatPolicy(string Id, bool Strict);

/// <summary>Raised in strict seat mode when a request targets another seat; mapped to HTTP 400.</summary>
public sealed class SeatMismatchException(string configuredSeat, string requestedSeat)
    : ArgumentException($"This player is configured for seat {configuredSeat} but the request is for {requestedSeat}.");
