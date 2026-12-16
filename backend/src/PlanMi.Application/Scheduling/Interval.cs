namespace PlanMi.Application.Scheduling;

/// <summary>Yarı açık UTC zaman aralığı [Start, End). Bitişik aralıklar (10:00–10:30 ve 10:30–11:00) çakışmaz.</summary>
public readonly record struct Interval(DateTime Start, DateTime End)
{
    public bool Overlaps(Interval o) => Start < o.End && o.Start < End;
    public bool Contains(Interval o) => Start <= o.Start && o.End <= End;
    public TimeSpan Duration => End - Start;
}

public static class IntervalSet
{
    /// <summary>Sıralar ve çakışan/bitişik aralıkları birleştirir.</summary>
    public static List<Interval> Normalize(IEnumerable<Interval> items)
    {
        var sorted = items.Where(i => i.End > i.Start).OrderBy(i => i.Start).ToList();
        var result = new List<Interval>();
        foreach (var i in sorted)
        {
            if (result.Count > 0 && i.Start <= result[^1].End)
                result[^1] = result[^1] with { End = i.End > result[^1].End ? i.End : result[^1].End };
            else
                result.Add(i);
        }
        return result;
    }

    public static List<Interval> Union(IEnumerable<Interval> a, IEnumerable<Interval> b) => Normalize(a.Concat(b));

    /// <summary>a'dan b'deki tüm aralıkları çıkarır.</summary>
    public static List<Interval> Subtract(IEnumerable<Interval> a, IEnumerable<Interval> b)
    {
        var cuts = Normalize(b);
        var result = new List<Interval>();
        foreach (var src in Normalize(a))
        {
            var cur = src.Start;
            foreach (var c in cuts)
            {
                if (c.End <= cur || c.Start >= src.End) continue;
                if (c.Start > cur) result.Add(new Interval(cur, c.Start));
                if (c.End > cur) cur = c.End;
                if (cur >= src.End) break;
            }
            if (cur < src.End) result.Add(new Interval(cur, src.End));
        }
        return result;
    }

    public static bool AnyOverlap(IEnumerable<Interval> set, Interval i) => set.Any(x => x.Overlaps(i));
}
