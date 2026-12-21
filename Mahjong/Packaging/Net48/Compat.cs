namespace System.Runtime.CompilerServices { internal static class IsExternalInit { } }
namespace System
{
    internal readonly struct Index(int value, bool fromEnd = false)
    {
        public int GetOffset(int length) => fromEnd ? length - value : value;
    }
}

internal static class FrameworkCompatibility
{
    public static T MaxBy<T,K>(this IEnumerable<T> items, Func<T,K> score)
        => items.OrderByDescending(score).First();
    public static IEnumerable<T> DistinctBy<T, K>(this IEnumerable<T> source, Func<T, K> key)
        => source.GroupBy(key).Select(group => group.First());
    public static IEnumerable<T[]> Chunk<T>(this IEnumerable<T> items, int count)
    {
        var source = items.ToList();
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

    public static async Task WaitAsync(this Task task, CancellationToken token)
    {
        if (task.IsCompleted) { await task.ConfigureAwait(false); return; }
        var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using (token.Register(() => cancelled.TrySetCanceled()))
        {
            var first = await Task.WhenAny(task, cancelled.Task).ConfigureAwait(false);
            if (first != task)
            {
                // Closing a timed-out pipe can fault the abandoned operation later.
                _ = task.ContinueWith(t => { _ = t.Exception; }, CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
            }
            await first.ConfigureAwait(false);
        }
    }
    public static async Task<T> WaitAsync<T>(this Task<T> task, CancellationToken token)
    {
        await WaitAsync((Task)task, token).ConfigureAwait(false);
        return await task.ConfigureAwait(false);
    }

    public static void Shuffle<T>(this Random random, T[] items)
    {
        for (int i = 0; i < items.Length - 1; i++)
        {
            int j = random.Next(i, items.Length);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }
}
