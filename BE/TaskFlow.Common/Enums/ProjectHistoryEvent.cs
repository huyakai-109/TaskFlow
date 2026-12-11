namespace TaskFlow.Common.Enums
{
    // f12 §6 (Q10): ProjectHistories events. Append-only, write-only in F12.
    public enum ProjectHistoryEvent
    {
        Created = 1,
        Renamed = 2,
        MemberAdded = 3,
        MemberRemoved = 4,
        MemberRoleChanged = 5,
        MemberLeft = 6,
    }
}
