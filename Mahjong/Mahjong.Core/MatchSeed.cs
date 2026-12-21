public static class MatchSeed
{
#if NETFRAMEWORK
    static readonly Random Source = new();
    public static int Next() { lock (Source) return Source.Next(); }
#else
    public static int Next() => Random.Shared.Next();
#endif
}
