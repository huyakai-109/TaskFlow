namespace TaskFlow.DataAccess.Scoping
{
    // f12 §4.2 / ADR 0011 §4: who the current unit of work reads as.
    // MyDbContext's query filters on TaskItem, TimeEntry and Project read
    // these two values per query (EF parameterises them). A scope that is
    // neither system nor a user matches nothing - the filter fails closed.
    public interface IDataScope
    {
        long? UserId { get; }

        bool IsSystem { get; }
    }
}
