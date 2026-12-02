namespace Domain.Domino;

/// <summary>
/// Deduces each seat's known-missing numbers ("voids") from the public request alone.
/// Tiles left of [6|6] in the spatial table were head plays (nearest first), tiles right of it tail plays; histories
/// interleave lap by lap in p0..p3 order. Tiles in no history (disqualified players) were placed at an unknown time, so
/// every consistent placement time is explored and only numbers proven on all consistent replays are kept.
/// </summary>
public static class PublicHistoryReplay
{
    private const int Seats = 4;

    public static IReadOnlyList<IReadOnlySet<int>> ComputeVoids(
        IReadOnlyList<int> table, IReadOnlyList<IReadOnlyList<int>?> histories)
    {
        IReadOnlySet<int>[] none = Enumerable.Range(0, Seats).Select(_ => (IReadOnlySet<int>)new HashSet<int>()).ToArray();
        int openingIndex = IndexOf(table, TileCatalogue.DoubleSixId);
        if (histories.Count != Seats || openingIndex < 0)
        {
            return none;
        }

        // Chronological placement order on each side, starting next to the opening tile.
        int[] headSide = table.Take(openingIndex).Reverse().ToArray();
        int[] tailSide = table.Skip(openingIndex + 1).ToArray();
        int[]? headEnds = ChainEnds(headSide);
        int[]? tailEnds = ChainEnds(tailSide);
        if (headEnds is null || tailEnds is null)
        {
            return none;
        }

        HashSet<int> known = histories
            .Where(history => history is not null)
            .SelectMany(history => history!)
            .Where(tile => tile >= 0)
            .ToHashSet();
        bool[] headOrphan = headSide.Select(tile => !known.Contains(tile)).ToArray();
        bool[] tailOrphan = tailSide.Select(tile => !known.Contains(tile)).ToArray();

        List<Branch> branches = [new(0, 0, EmptyVoids())];
        foreach ((int seat, int entry) in Timeline(histories))
        {
            List<Branch> next = [];
            foreach (Branch branch in branches)
            {
                if (entry == TileCatalogue.DoubleSixId)
                {
                    next.Add(branch);
                }
                else if (entry < 0)
                {
                    // Orphan tiles may have been placed before this pass; explore every consistent placement.
                    for (int head = branch.Head; head <= Reach(headOrphan, branch.Head); head++)
                    {
                        for (int tail = branch.Tail; tail <= Reach(tailOrphan, branch.Tail); tail++)
                        {
                            int[][] voids = branch.Voids.Select(set => set.ToArray()).ToArray();
                            voids[seat] = voids[seat].Append(headEnds[head]).Append(tailEnds[tail]).Distinct().Order().ToArray();
                            next.Add(new Branch(head, tail, voids));
                        }
                    }
                }
                else if (Place(branch, entry, headSide, headOrphan, isHead: true) is { } headPlaced)
                {
                    next.Add(headPlaced);
                }
                else if (Place(branch, entry, tailSide, tailOrphan, isHead: false) is { } tailPlaced)
                {
                    next.Add(tailPlaced);
                }
            }

            branches = next.DistinctBy(branch => branch.Key).ToList();
            if (branches.Count == 0)
            {
                return none;
            }
        }

        List<Branch> complete = branches
            .Where(branch => Reach(headOrphan, branch.Head) == headSide.Length && Reach(tailOrphan, branch.Tail) == tailSide.Length)
            .ToList();
        if (complete.Count == 0)
        {
            return none;
        }

        return Enumerable.Range(0, Seats)
            .Select(seat => (IReadOnlySet<int>)complete
                .Select(branch => branch.Voids[seat].AsEnumerable())
                .Aggregate((left, right) => left.Intersect(right))
                .ToHashSet())
            .ToArray();
    }

    private static Branch? Place(Branch branch, int tile, int[] side, bool[] orphan, bool isHead)
    {
        int start = isHead ? branch.Head : branch.Tail;
        int index = Array.IndexOf(side, tile, start);
        if (index < 0 || Reach(orphan, start) < index)
        {
            return null;
        }

        return isHead ? branch with { Head = index + 1 } : branch with { Tail = index + 1 };
    }

    // Furthest prefix length reachable from start by placing only orphan tiles.
    private static int Reach(bool[] orphan, int start)
    {
        int position = start;
        while (position < orphan.Length && orphan[position])
        {
            position++;
        }

        return position;
    }

    // ends[k] is the exposed value on that side after its first k placements.
    private static int[]? ChainEnds(int[] side)
    {
        int[] ends = new int[side.Length + 1];
        ends[0] = 6;
        for (int index = 0; index < side.Length; index++)
        {
            DominoTile tile = TileCatalogue.GetById(side[index]);
            if (!tile.Matches(ends[index]))
            {
                return null;
            }

            ends[index + 1] = tile.OtherEnd(ends[index]);
        }

        return ends;
    }

    private static IEnumerable<(int Seat, int Entry)> Timeline(IReadOnlyList<IReadOnlyList<int>?> histories)
    {
        int laps = histories.Max(history => history?.Count ?? 0);
        for (int lap = 0; lap < laps; lap++)
        {
            for (int seat = 0; seat < Seats; seat++)
            {
                if (histories[seat] is { } history && lap < history.Count)
                {
                    yield return (seat, history[lap]);
                }
            }
        }
    }

    private static int IndexOf(IReadOnlyList<int> values, int value)
    {
        for (int index = 0; index < values.Count; index++)
        {
            if (values[index] == value)
            {
                return index;
            }
        }

        return -1;
    }

    private static int[][] EmptyVoids() => Enumerable.Range(0, Seats).Select(_ => Array.Empty<int>()).ToArray();

    private sealed record Branch(int Head, int Tail, int[][] Voids)
    {
        public string Key => $"{Head}|{Tail}|{string.Join(';', Voids.Select(set => string.Join(',', set)))}";
    }
}
