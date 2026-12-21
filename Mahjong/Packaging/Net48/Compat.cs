namespace System.Runtime.CompilerServices { internal static class IsExternalInit { } }
namespace System
{
    internal readonly struct Index(int value, bool fromEnd = false)
    {
        public int GetOffset(int length) => fromEnd ? length - value : value;
    }
}

internal static class FrameworkProbe
{
    public static T MaxBy<T,K>(this IEnumerable<T> items, Func<T,K> score)
        => items.OrderByDescending(score).First();
    public static IEnumerable<T> DistinctBy<T, K>(this IEnumerable<T> source, Func<T, K> key)
        => source.GroupBy(key).Select(group => group.First());
    public static IEnumerable<T[]> Chunk<T>(this List<T> source, int count)
    {
        for (int i = 0; i < source.Count; i += count)
            yield return source.Skip(i).Take(count).ToArray();
    }
    public static void Deconstruct<K, V>(this KeyValuePair<K, V> item, out K key, out V value)
        => (key, value) = (item.Key, item.Value);
    public static bool TryDequeue<T>(this Queue<T> source, out T value)
    {
        if (source.Count != 0) { value = source.Dequeue(); return true; }
        value = default!;
        return false;
    }
    public static V? GetValueOrDefault<K,V>(this IReadOnlyDictionary<K,V> source, K key)
        => source.TryGetValue(key, out var value) ? value : default;

    // Test-only bridge for fixed, trusted inputs. No general Windows argument escaping.
    public static void AddArgument(this System.Diagnostics.ProcessStartInfo info, string arg)
    {
        if (arg.Contains("\"") || arg.EndsWith("\\")) throw new NotSupportedException(arg);
        info.Arguments += (info.Arguments.Length == 0 ? "" : " ") + "\"" + arg + "\"";
    }
    public static async Task WaitAsync(this Task task, CancellationToken token)
    {
        var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using (token.Register(() => cancelled.TrySetCanceled()))
            await (await Task.WhenAny(task, cancelled.Task).ConfigureAwait(false)).ConfigureAwait(false);
    }
    public static async Task<T> WaitAsync<T>(this Task<T> task, CancellationToken token)
    {
        await WaitAsync((Task)task, token).ConfigureAwait(false);
        return await task.ConfigureAwait(false);
    }
    public static bool Defined<T>(T value) where T : struct, Enum => Enum.IsDefined(typeof(T), value);

    public static void Shuffle<T>(this Random random, T[] items)
    {
        for (int i = 0; i < items.Length - 1; i++)
        {
            int j = random.Next(i, items.Length);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }
}
