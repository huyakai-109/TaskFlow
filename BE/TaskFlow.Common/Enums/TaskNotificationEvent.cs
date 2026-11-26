namespace TaskFlow.Common.Enums
{
    public enum TaskNotificationEvent
    {
        ReturnedForRework = 1,

        // ADR 0009 / f11 R14 (three new stored events; ReviewRequested is
        // derived, never stored - R15).
        Assigned = 2,
        Reopened = 3,
        ReviewTaken = 4,

        // ADR 0010 / f11 Amendment A1 decision 1: Finish review, to the holder.
        ReviewCompleted = 5,
    }
}
