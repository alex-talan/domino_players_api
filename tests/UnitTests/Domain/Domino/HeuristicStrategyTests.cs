using Domain.Domino;
using FluentAssertions;

namespace UnitTests.Domain.Domino;

public sealed class HeuristicStrategyTests
{
    // Game: lap 0 — p0 27, p1 26 (5,6) at tail, p2 passes on 6/5, p3 24 (4,6) at head;
    // lap 1 — p0 20 (3,5) at tail, p1 passes on 4/3, p2 19 (3,4) at head, p3 passes on 3/3.
    private static readonly int[] FullTable = [19, 24, 27, 26, 20];
    private static readonly IReadOnlyList<int>?[] FullHistories = [[27, 20], [26, -1], [-1, 19], [24, -1]];

    [Fact]
    public void Replay_ShouldDeriveExactVoidsFromPasses()
    {
        IReadOnlyList<IReadOnlySet<int>> voids = PublicHistoryReplay.ComputeVoids(FullTable, FullHistories);

        voids[0].Should().BeEmpty();
        voids[1].Should().BeEquivalentTo([3, 4]);
        voids[2].Should().BeEquivalentTo([5, 6]);
        voids[3].Should().BeEquivalentTo([3]);
    }

    [Fact]
    public void Replay_ShouldKeepOnlyNumbersProvenOnEveryPlacementOfDisqualifiedPlayersTiles()
    {
        // p3 was disqualified: its tile 24 is on the table but its placement time is unknown.
        IReadOnlyList<int>?[] histories = [[27, 20], [26, -1], [-1, 19], null];

        IReadOnlyList<IReadOnlySet<int>> voids = PublicHistoryReplay.ComputeVoids(FullTable, histories);

        voids[2].Should().BeEquivalentTo([5]);
        voids[1].Should().BeEquivalentTo([3]);
        voids[3].Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(InconsistentRequests))]
    public void Replay_ShouldDeduceNothingFromInconsistentRequests(int[] table, IReadOnlyList<int>?[] histories)
    {
        IReadOnlyList<IReadOnlySet<int>> voids = PublicHistoryReplay.ComputeVoids(table, histories);

        voids.Should().HaveCount(4).And.OnlyContain(set => set.Count == 0);
    }

    public static IEnumerable<object[]> InconsistentRequests()
    {
        yield return [new[] { 19, 24, 27, 26, 20 }, new IReadOnlyList<int>?[] { new[] { 27, 21 }, new[] { 26, -1 }, new[] { -1, 19 }, new[] { 24, -1 } }];
        yield return [new[] { 0, 27 }, new IReadOnlyList<int>?[] { new[] { 27 }, new[] { 0 }, new[] { -1 }, new int[0] }];
        yield return [new[] { 0 }, new IReadOnlyList<int>?[] { new[] { 0 }, new int[0], new int[0], new int[0] }];
    }

    [Fact]
    public void SuitControl_ShouldKeepTheMostFollowableNumbersInsteadOfMostPips()
    {
        TurnState turn = new([27], 6, 5, [26, 11, 12], "p0", [[27], [], [], []]);

        new SuitControlTileSelectionStrategy().SelectMove(turn).Should().Be(new TileMove(12, "head"));
        new GreedyTileSelectionStrategy().SelectMove(turn).Tile.Should().Be(26);
    }

    [Fact]
    public void Blocking_ShouldExposeTwoEndsTheNextSeatProvedItLacks()
    {
        TurnState turn = new(FullTable, 3, 3, [18, 21], "p0", FullHistories);

        new BlockingTileSelectionStrategy().SelectMove(turn).Should().Be(new TileMove(18, "head"));
        new GreedyTileSelectionStrategy().SelectMove(turn).Tile.Should().Be(21);
    }

    [Fact]
    public void Partner_ShouldAvoidLeavingBothEndsOnItsPartnersVoids()
    {
        TurnState turn = new([24, 27, 26], 4, 5, [25, 23, 11], "p0", [[27], [26], [-1], [24]]);

        new PartnerTileSelectionStrategy().SelectMove(turn).Should().Be(new TileMove(25, "tail"));
        new SuitControlTileSelectionStrategy().SelectMove(turn).Should().Be(new TileMove(23, "head"));
    }

    [Fact]
    public void Blocking_WithoutHistories_ShouldFallBackToHighestPipsWithoutPassing()
    {
        TurnState turn = new(FullTable, 3, 3, [18, 21]);

        new BlockingTileSelectionStrategy().SelectMove(turn).Should().Be(new TileMove(21, "head"));
    }

    public static IEnumerable<object[]> HeuristicStrategies()
    {
        yield return [new SuitControlTileSelectionStrategy()];
        yield return [new BlockingTileSelectionStrategy()];
        yield return [new PartnerTileSelectionStrategy()];
    }

    [Theory]
    [MemberData(nameof(HeuristicStrategies))]
    public void HeuristicStrategies_ShouldOpenWithDoubleSix(ITileSelectionStrategy strategy) =>
        strategy.SelectMove(new TurnState([], null, null, [0, 14, 27], "p0", [[], [], [], []])).Should().Be(new TileMove(27, "head"));

    [Theory]
    [MemberData(nameof(HeuristicStrategies))]
    public void HeuristicStrategies_ShouldPassOnlyWithoutLegalTile(ITileSelectionStrategy strategy)
    {
        strategy.SelectMove(new TurnState([3], 0, 3, [22, 7], "p1", [[3], [], [], []])).Should().Be(TileMove.Pass);
        strategy.SelectMove(new TurnState([3], 0, 3, [22, 0], "p1", [[3], [], [], []])).Should().Be(new TileMove(0, "head"));
    }

    [Theory]
    [MemberData(nameof(HeuristicStrategies))]
    public void HeuristicStrategies_ShouldAlwaysReturnALegalMove(ITileSelectionStrategy strategy)
    {
        Random random = new(1234);
        for (int sample = 0; sample < 500; sample++)
        {
            int head = random.Next(7);
            int tail = random.Next(7);
            int[] hand = Enumerable.Range(0, 27).OrderBy(_ => random.Next()).Take(random.Next(1, 8)).ToArray();
            TurnState turn = new([27], head, tail, hand, "p2", [[27], [-1], [], []]);

            TileMove move = strategy.SelectMove(turn);

            bool anyLegal = hand.Any(id => TileCatalogue.GetById(id).Matches(head) || TileCatalogue.GetById(id).Matches(tail));
            if (!anyLegal)
            {
                move.Should().Be(TileMove.Pass);
                continue;
            }

            hand.Should().Contain(move.Tile);
            int end = move.Position == "head" ? head : tail;
            TileCatalogue.GetById(move.Tile).Matches(end).Should().BeTrue();
        }
    }
}
