namespace TaskFlow.Common.Enums
{
    public enum TaskHistoryEvent
    {
        Created = 1,
        StatusChanged = 2,
        AssigneeChanged = 3,
        PriorityChanged = 4,
        DueDateChanged = 5,
        Reopened = 6,
        OverdueMarked = 7,
        Deleted = 8,

        // ADR 0009 / f11 "History event shapes". 11-13 (time log) are Gate 2.
        ReviewTaken = 9,
        ReviewReleased = 10,
    }
}
