using System.Buffers.Binary;
using System.Security.Cryptography;
using UnifiedPOS.Domain.Loyalty.Entities;

namespace UnifiedPOS.Domain.Loyalty.Rules;

/// <summary>A raffle period: whole local dates, both ends inclusive.</summary>
public sealed record RafflePeriod(DateOnly Start, DateOnly End)
{
    public bool Contains(DateOnly date) => date >= Start && date <= End;
}

public sealed record RaffleCandidate(Guid CustomerId, int Entries);

/// <summary>Raffle periods, entries, prizes and the seeded draw (BR-F02 to BR-F06).</summary>
public static class RaffleCalculator
{
    public const int SeedLength = 32;

    /// <summary>
    /// BR-F02: the calendar month or quarter containing <paramref name="date"/>. After a frequency change the new
    /// period is trimmed to start after <paramref name="previousEnd"/> and end before <paramref name="nextStart"/>
    /// (the neighbouring existing periods), so periods never overlap.
    /// </summary>
    public static RafflePeriod PeriodContaining(
        DateOnly date, RaffleFrequency frequency, DateOnly? previousEnd = null, DateOnly? nextStart = null)
    {
        var months = frequency == RaffleFrequency.Quarterly ? 3 : 1;
        var startMonth = (date.Month - 1) / months * months + 1;
        var start = new DateOnly(date.Year, startMonth, 1);
        var end = start.AddMonths(months).AddDays(-1);

        if (previousEnd is { } before && before >= start && before < date)
        {
            start = before.AddDays(1);
        }
        if (nextStart is { } after && after <= end && after > date)
        {
            end = after.AddDays(-1);
        }
        return new RafflePeriod(start, end);
    }

    /// <summary>BR-F03: whole entries only; leftover points don't carry over.</summary>
    public static int Entries(int expiredPoints, int pointsPerEntry) =>
        expiredPoints <= 0 ? 0 : expiredPoints / pointsPerEntry;

    /// <summary>BR-F06: a points prize is <c>prize_cents × redeem.points_per_dollar / 100</c> points.</summary>
    public static int PrizePoints(long prizeCents, int redeemPointsPerDollar) =>
        checked((int)(prizeCents * redeemPointsPerDollar / 100));

    /// <summary>BR-F05: a fresh seed from the cryptographic RNG.</summary>
    public static byte[] NewSeed() => RandomNumberGenerator.GetBytes(SeedLength);

    /// <summary>
    /// BR-F04: weighted selection without replacement. The same candidates and seed always give the same winners,
    /// so a stored seed lets anyone reproduce the draw. Candidates with no entries can't win.
    /// </summary>
    public static IReadOnlyList<RaffleCandidate> Draw(IEnumerable<RaffleCandidate> candidates, int winners, byte[] seed)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(winners);
        ArgumentOutOfRangeException.ThrowIfNotEqual(seed.Length, SeedLength);

        // A fixed order, so the result depends only on the data and the seed.
        var pool = candidates.Where(c => c.Entries > 0).OrderBy(c => c.CustomerId).ToList();
        if (pool.Select(c => c.CustomerId).Distinct().Count() != pool.Count)
        {
            throw new ArgumentException("Each customer must appear once.", nameof(candidates));
        }

        var stream = new SeededStream(seed);
        var result = new List<RaffleCandidate>();
        while (result.Count < winners && pool.Count > 0)
        {
            var ticket = stream.NextBelow((ulong)pool.Sum(c => (long)c.Entries));
            var index = 0;
            for (var cumulative = (ulong)pool[0].Entries; ticket >= cumulative; cumulative += (ulong)pool[index].Entries)
            {
                index++;
            }
            result.Add(pool[index]);
            pool.RemoveAt(index);
        }
        return result;
    }

    /// <summary>Deterministic uniform numbers: SHA-256(seed ‖ counter), with rejection sampling to avoid bias.</summary>
    private sealed class SeededStream(byte[] seed)
    {
        private ulong _counter;

        public ulong NextBelow(ulong bound)
        {
            // 2^64 mod bound: values below it would make the low results more likely.
            var threshold = (ulong.MaxValue - bound + 1) % bound;
            while (true)
            {
                var value = Next();
                if (value >= threshold)
                {
                    return value % bound;
                }
            }
        }

        private ulong Next()
        {
            Span<byte> input = stackalloc byte[SeedLength + sizeof(ulong)];
            seed.CopyTo(input);
            BinaryPrimitives.WriteUInt64BigEndian(input[SeedLength..], _counter++);
            Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
            SHA256.HashData(input, hash);
            return BinaryPrimitives.ReadUInt64BigEndian(hash);
        }
    }
}
