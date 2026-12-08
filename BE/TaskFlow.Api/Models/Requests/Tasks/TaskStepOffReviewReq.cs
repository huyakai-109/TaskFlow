using System.ComponentModel.DataAnnotations;

namespace TaskFlow.Api.Models.Requests.Tasks
{
    public class TaskStepOffReviewReq
    {
        [Required]
        public Guid? Version { get; set; }

        // Optional for the reviewer releasing their own review (R3);
        // business-required (ReasonRequired) for anyone else - the service
        // enforces that, not a shape attribute.
        [MaxLength(500)]
        public string? Reason { get; set; }
    }
}
