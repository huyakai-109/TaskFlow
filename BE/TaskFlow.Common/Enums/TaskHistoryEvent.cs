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

        // ADR 0010 / f11 Amendment A1 decision 3: renamed from
        // ReviewReleased - int 10 unchanged (so no stored data changes
        // meaning).
        ReviewSteppedOff = 10,

        // ADR 0009 / f11 R12 (Gate 2, time log).
        TimeLogged = 11,
        TimeEntryEdited = 12,
        TimeEntryDeleted = 13,

        // ADR 0010 / f11 Amendment A1 decision 1: Finish review.
        ReviewCompleted = 14,
    }
}
