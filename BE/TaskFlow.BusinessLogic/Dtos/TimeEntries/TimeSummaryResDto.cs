namespace TaskFlow.BusinessLogic.Dtos.TimeEntries
{
    public class TimeSummaryResDto
    {
        public long TaskId { get; set; }

        public int WorkMinutes { get; set; }

        public int ReviewMinutes { get; set; }

        public int TotalMinutes { get; set; }

        // f11 "Shapes": ordered displayName ?? userName, then id.
        public List<TimeSummaryUserResDto> ByUser { get; set; } = [];

        public bool CanLogWork { get; set; }

        public bool CanLogReview { get; set; }

        public DateOnly Today { get; set; }

        public TimeEntryLimitsResDto Limits { get; set; } = null!;
    }

    public class TimeSummaryUserResDto
    {
        public TimeEntryUserResDto User { get; set; } = null!;

        public int WorkMinutes { get; set; }

        public int ReviewMinutes { get; set; }
    }

    // f11 R8/R8a/R10/R11: echoed so the client never hardcodes a limit
    // (same reasoning as ReportRules' SmallSampleThreshold in every report
    // response's meta).
    public class TimeEntryLimitsResDto
    {
        public int MinMinutesPerEntry { get; set; }

        public int MaxMinutesPerEntry { get; set; }

        public int MaxMinutesPerDay { get; set; }

        public int MaxBackdateDays { get; set; }

        public int EditWindowDays { get; set; }

        public int NoteMaxLength { get; set; }
    }
}
