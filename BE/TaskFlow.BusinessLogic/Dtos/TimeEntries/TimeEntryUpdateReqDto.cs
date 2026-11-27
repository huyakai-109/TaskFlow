namespace TaskFlow.BusinessLogic.Dtos.TimeEntries
{
    // f11 R11: kind is immutable - not present here (delete and re-log
    // instead).
    public class TimeEntryUpdateReqDto
    {
        public int? Minutes { get; set; }

        public DateOnly? WorkedOn { get; set; }

        public string? Note { get; set; }

        public Guid? Version { get; set; }
    }
}
