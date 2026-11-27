using TaskFlow.Common.Enums;

namespace TaskFlow.BusinessLogic.Dtos.TimeEntries
{
    public class TimeEntryCreateReqDto
    {
        // Nullable to mirror TimeEntryCreateReq's [Required] fields (f01
        // T2 convention: a missing field is a field-level model error, never
        // a silently-bound default) - guaranteed non-null by the time the
        // service runs, since the controller only maps after ModelState is
        // valid.
        public TimeEntryKind? Kind { get; set; }

        public int? Minutes { get; set; }

        public DateOnly? WorkedOn { get; set; }

        public string? Note { get; set; }
    }
}
