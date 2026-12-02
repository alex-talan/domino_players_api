namespace Domain.Domino;

/// <summary>
/// Base for strategies mirroring the scripted heuristics used to train the neural-network player (scores ×10).
/// Candidates are ordered head-by-ascending-tile, then tail-by-ascending-tile; the first highest score wins.
/// </summary>
public abstract class HeuristicTileSelectionStrategy : ITileSelectionStrategy
{
    public TileMove SelectMove(TurnState turn)
    {
        if (TileSelectionRules.GetOpeningMove(turn) is { } openingMove)
        {
            return openingMove;
        }

        int head = turn.Head!.Value;
        int tail = turn.Tail!.Value;
        DominoTile[] orderedHand = turn.YourTiles.Order().Select(TileCatalogue.GetById).ToArray();
        List<Candidate> candidates =
        [
            .. orderedHand.Where(tile => tile.Matches(head)).Select(tile => new Candidate(tile, "head", tile.OtherEnd(head), tail)),
            .. orderedHand.Where(tile => tile.Matches(tail)).Select(tile => new Candidate(tile, "tail", head, tile.OtherEnd(tail)))
        ];

        if (candidates.Count == 0)
        {
            return TileMove.Pass;
        }

        if (candidates.Count == 1)
        {
            return new TileMove(candidates[0].Tile.Id, candidates[0].Position);
        }

        HeuristicContext context = HeuristicContext.From(turn);
        Candidate best = candidates[0];
        int bestScore = Score(best, context);
        foreach (Candidate candidate in candidates.Skip(1))
        {
            int score = Score(candidate, context);
            if (score > bestScore)
            {
                (best, bestScore) = (candidate, score);
            }
        }

        return new TileMove(best.Tile.Id, best.Position);
    }

    protected abstract int Score(Candidate candidate, HeuristicContext context);

    protected static int Matches(Candidate candidate, HeuristicContext context) =>
        context.Hand.Where(tile => tile.Id != candidate.Tile.Id).Sum(tile =>
            (tile.Matches(candidate.NewHead) ? 1 : 0) + (tile.Matches(candidate.NewTail) ? 1 : 0));

    protected static bool IsVoidInBoth(IReadOnlySet<int> voids, Candidate candidate) =>
        voids.Contains(candidate.NewHead) && voids.Contains(candidate.NewTail);

    protected sealed record Candidate(DominoTile Tile, string Position, int NewHead, int NewTail);

    protected sealed record HeuristicContext(IReadOnlyList<DominoTile> Hand, IReadOnlySet<int> NextSeatVoids, IReadOnlySet<int> PartnerVoids)
    {
        public static HeuristicContext From(TurnState turn)
        {
            DominoTile[] hand = turn.YourTiles.Select(TileCatalogue.GetById).ToArray();
            int seat = turn.ToPlay is { Length: 2 } toPlay && toPlay[0] == 'p' && toPlay[1] is >= '0' and <= '3' ? toPlay[1] - '0' : -1;
            if (seat < 0 || turn.Histories is null)
            {
                return new HeuristicContext(hand, new HashSet<int>(), new HashSet<int>());
            }

            IReadOnlyList<IReadOnlySet<int>> voids = PublicHistoryReplay.ComputeVoids(turn.Table, turn.Histories);
            return new HeuristicContext(hand, voids[(seat + 1) % 4], voids[(seat + 2) % 4]);
        }
    }
}

/// <summary>Keeps numbers it can follow: 20 × matches + pips.</summary>
public sealed class SuitControlTileSelectionStrategy : HeuristicTileSelectionStrategy
{
    protected override int Score(Candidate candidate, HeuristicContext context) =>
        (20 * Matches(candidate, context)) + candidate.Tile.Points;
}

/// <summary>Forces the next seat to pass when it is known void in both resulting ends: 100 × block + pips.</summary>
public sealed class BlockingTileSelectionStrategy : HeuristicTileSelectionStrategy
{
    protected override int Score(Candidate candidate, HeuristicContext context) =>
        (IsVoidInBoth(context.NextSeatVoids, candidate) ? 100 : 0) + candidate.Tile.Points;
}

/// <summary>Suit control that avoids blocking its partner: 20 × matches − 80 × partner block + pips.</summary>
public sealed class PartnerTileSelectionStrategy : HeuristicTileSelectionStrategy
{
    protected override int Score(Candidate candidate, HeuristicContext context) =>
        (20 * Matches(candidate, context)) - (IsVoidInBoth(context.PartnerVoids, candidate) ? 80 : 0) + candidate.Tile.Points;
}
