using System.ComponentModel.DataAnnotations;
using TaskFlow.Common.Constants;

namespace TaskFlow.Api.Models.Requests.Projects
{
    public class ProjectCreateReq
    {
        // f12 R5: 1..100 after trimming ([Required] rejects whitespace only).
        [Required]
        [MaxLength(ProjectConstants.NameMaxLength)]
        public string Name { get; set; } = string.Empty;

        [MaxLength(ProjectConstants.DescriptionMaxLength)]
        public string? Description { get; set; }
    }
}
