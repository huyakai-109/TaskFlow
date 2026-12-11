namespace TaskFlow.DataAccess.Scoping
{
    // Used by MyDbContext's constructors that receive no scope (design time,
    // a context built by hand): reads nothing project-owned. Fails closed.
    public sealed class NoAccessDataScope : IDataScope
    {
        public static readonly NoAccessDataScope Instance = new();

        private NoAccessDataScope()
        {
        }

        public long? UserId => null;

        public bool IsSystem => false;
    }
}
