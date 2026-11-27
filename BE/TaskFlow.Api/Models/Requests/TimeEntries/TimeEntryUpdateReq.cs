using System.ComponentModel.DataAnnotations;
using TaskFlow.Common.Constants;

namespace TaskFlow.Api.Models.Requests.TimeEntries
{
    // f11 Endpoint 8. kind is immutable (R11) - not present here.
    public class TimeEntryUpdateReq
    {
        [Required]
        [Range(TimeEntryRules.MinMinutesPerEntry, TimeEntryRules.MaxMinutesPerEntry)]
        public int? Minutes { get; set; }

        [Required]
        public DateOnly? WorkedOn { get; set; }

        [MaxLength(TimeEntryRules.NoteMaxLength)]
        public string? Note { get; set; }

        [Required]
        public Guid? Version { get; set; }
    }
}
