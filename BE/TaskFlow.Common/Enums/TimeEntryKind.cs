namespace TaskFlow.Common.Enums
{
    // ADR 0009 / f11 R8-R13 (Gate 2, time log). Stored as int (house style);
    // never reorder or renumber - values are persisted.
    public enum TimeEntryKind
    {
        Work = 1,
        Review = 2,
    }
}
