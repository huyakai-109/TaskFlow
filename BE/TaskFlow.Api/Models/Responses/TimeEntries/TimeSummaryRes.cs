namespace TaskFlow.Api.Models.Responses.TimeEntries
{
    public class TimeSummaryRes
    {
        public long TaskId { get; set; }

        public int WorkMinutes { get; set; }

        public int ReviewMinutes { get; set; }

        public int TotalMinutes { get; set; }

        public List<TimeSummaryUserRes> ByUser { get; set; } = [];

        public bool CanLogWork { get; set; }

        public bool CanLogReview { get; set; }

        public DateOnly Today { get; set; }

        public TimeEntryLimitsRes Limits { get; set; } = null!;
    }

    public class TimeSummaryUserRes
    {
        public TimeEntryUserRes User { get; set; } = null!;

        public int WorkMinutes { get; set; }

        public int ReviewMinutes { get; set; }
    }

    public class TimeEntryLimitsRes
    {
        public int MinMinutesPerEntry { get; set; }

        public int MaxMinutesPerEntry { get; set; }

        public int MaxMinutesPerDay { get; set; }

        public int MaxBackdateDays { get; set; }

        public int EditWindowDays { get; set; }

        public int NoteMaxLength { get; set; }
    }
}
