namespace TaskFlow.Common.Enums
{
    // f12 R7 / ADR 0011 §3: one role per ProjectMembers row. Stored as int.
    public enum ProjectRole
    {
        Manager = 1,
        Member = 2,
    }
}
