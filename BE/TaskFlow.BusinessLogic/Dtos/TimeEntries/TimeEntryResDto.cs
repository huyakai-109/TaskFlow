using TaskFlow.Common.Enums;

namespace TaskFlow.BusinessLogic.Dtos.TimeEntries
{
    public class TimeEntryResDto
    {
        public long Id { get; set; }

        public long TaskId { get; set; }

        public TimeEntryKind Kind { get; set; }

        public int Minutes { get; set; }

        public DateOnly WorkedOn { get; set; }

        public string? Note { get; set; }

        public TimeEntryUserResDto User { get; set; } = null!;

        public DateTimeOffset CreatedAt { get; set; }

        public DateTimeOffset UpdatedAt { get; set; }

        public Guid Version { get; set; }

        // f11 "Shapes": owner and inside the 7-day edit window (R11).
        public bool CanEdit { get; set; }

        public bool CanDelete { get; set; }
    }

    public class TimeEntryUserResDto
    {
        public long Id { get; set; }

        public string UserName { get; set; } = string.Empty;

        public string? DisplayName { get; set; }

        // R13: deactivated or soft-deleted - resolved with IgnoreQueryFilters,
        // never hidden from the list/summary.
        public bool IsActive { get; set; }
    }
}
