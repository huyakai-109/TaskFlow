using TaskFlow.Common.Enums;

namespace TaskFlow.Api.Models.Responses.TimeEntries
{
    public class TimeEntryRes
    {
        public long Id { get; set; }

        public long TaskId { get; set; }

        public TimeEntryKind Kind { get; set; }

        public int Minutes { get; set; }

        public DateOnly WorkedOn { get; set; }

        public string? Note { get; set; }

        public TimeEntryUserRes User { get; set; } = null!;

        public DateTimeOffset CreatedAt { get; set; }

        public DateTimeOffset UpdatedAt { get; set; }

        public Guid Version { get; set; }

        public bool CanEdit { get; set; }

        public bool CanDelete { get; set; }
    }

    public class TimeEntryUserRes
    {
        public long Id { get; set; }

        public string UserName { get; set; } = string.Empty;

        public string? DisplayName { get; set; }

        public bool IsActive { get; set; }
    }
}
