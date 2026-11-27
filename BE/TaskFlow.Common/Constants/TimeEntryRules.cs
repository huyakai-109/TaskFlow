namespace TaskFlow.Common.Constants
{
    // ADR 0009 / f11 R8-R13 (Gate 2, time log). Used everywhere a limit is
    // checked - the [Range]/[MaxLength] attributes, the DB check constraint
    // and TimeSummaryRes.limits - never a literal.
    public static class TimeEntryRules
    {
        public const int MinMinutesPerEntry = 1;

        public const int MaxMinutesPerEntry = 960;

        public const int MaxMinutesPerDay = 960;

        public const int MaxBackdateDays = 30;

        public const int EditWindowDays = 7;

        public const int NoteMaxLength = 500;
    }
}
