using System.ComponentModel.DataAnnotations;

namespace TaskFlow.Api.Models.Requests.Tasks
{
    public class TaskFinishReviewReq
    {
        // Nullable so a missing field is a field-level model error instead of
        // silently binding Guid.Empty (f01-workflow.md T2 convention).
        [Required]
        public Guid? Version { get; set; }
    }
}
