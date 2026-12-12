using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace TaskFlow.Tests.Fixtures
{
    // f12 PR2 Gate D2: deterministic race tests. Each of the first maxFires
    // times a query whose SQL matches the predicate has executed (its reader
    // is open, nothing of the operation is written yet), the action runs to
    // completion on its own context and connection - e.g. a member removal
    // that commits - and only then does the code under test continue. No
    // sleeps, no timing.
    public sealed class CommandHookInterceptor(Func<string, bool> matches, Func<Task> action, int maxFires = 1) : DbCommandInterceptor
    {
        private int _fired;

        public int FireCount => Math.Min(_fired, maxFires);

        public bool Fired => _fired > 0;

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (matches(command.CommandText) && Interlocked.Increment(ref _fired) <= maxFires)
            {
                await action();
            }

            return result;
        }
    }
}
