using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SpiderBrowser.Models;

internal static class CityPreparation
{
    internal sealed class Pending<T>(Func<T> start) : IDisposable
    {
        private readonly Task<T> _work = Task.Run(start);
        internal T Complete() => _work.GetAwaiter().GetResult();
        public void Dispose() => ((Task)_work).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing).GetAwaiter().GetResult();
    }

    internal static IEnumerable<TResult> InOrder<T, TResult>(this IEnumerable<T> entries, Func<T, Task<TResult>> begin, int ahead = 1)
    {
        int limit = Math.Clamp(Environment.ProcessorCount - 1, 2, 4) * ahead;
        var pending = new Queue<Task<TResult>>(limit);
        try
        {
            foreach (var entry in entries)
            {
                pending.Enqueue(begin(entry));
                if (pending.Count == limit) yield return pending.Dequeue().GetAwaiter().GetResult();
            }
            while (pending.Count != 0) yield return pending.Dequeue().GetAwaiter().GetResult();
        }
        finally
        {
            foreach (Task task in pending)
                task.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing).GetAwaiter().GetResult();
        }
    }
}
