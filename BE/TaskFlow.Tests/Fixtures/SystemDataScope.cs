using TaskFlow.DataAccess.Scoping;

namespace TaskFlow.Tests.Fixtures
{
    // f12 §4.2: contexts the fixture hands to tests seed and inspect rows
    // directly, across every project - the same system scope the overdue job
    // uses. The HTTP host under test keeps its own per-request scope.
    public sealed class SystemDataScope : IDataScope
    {
        public static readonly SystemDataScope Instance = new();

        private SystemDataScope()
        {
        }

        public long? UserId => null;

        public bool IsSystem => true;
    }
}
