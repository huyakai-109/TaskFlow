using System.ComponentModel.DataAnnotations;
using TaskFlow.Common.Constants;
using TaskFlow.Common.Enums;

namespace TaskFlow.Api.Models.Requests.TimeEntries
{
    // f11 Endpoint 7. The API carries integer minutes only (R8); how the
    // client turns typed text into minutes is R8a and never reaches here.
    public class TimeEntryCreateReq
    {
        [Required]
        [EnumDataType(typeof(TimeEntryKind))]
        public TimeEntryKind? Kind { get; set; }

        [Required]
        [Range(TimeEntryRules.MinMinutesPerEntry, TimeEntryRules.MaxMinutesPerEntry)]
        public int? Minutes { get; set; }

        [Required]
        public DateOnly? WorkedOn { get; set; }

        [MaxLength(TimeEntryRules.NoteMaxLength)]
        public string? Note { get; set; }
    }
}
