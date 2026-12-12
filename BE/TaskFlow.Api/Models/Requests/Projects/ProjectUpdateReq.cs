using System.ComponentModel.DataAnnotations;
using TaskFlow.Common.Constants;

namespace TaskFlow.Api.Models.Requests.Projects
{
    public class ProjectUpdateReq
    {
        [Required]
        [MaxLength(ProjectConstants.NameMaxLength)]
        public string Name { get; set; } = string.Empty;

        [MaxLength(ProjectConstants.DescriptionMaxLength)]
        public string? Description { get; set; }

        // Nullable so a missing field is a field-level model error instead of
        // silently binding Guid.Empty (same as TaskUpdateReq).
        [Required]
        public Guid? Version { get; set; }
    }
}
