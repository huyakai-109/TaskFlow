using System.ComponentModel.DataAnnotations;
using TaskFlow.Common.Enums;

namespace TaskFlow.Api.Models.Requests.Projects
{
    public class ProjectMemberAddReq
    {
        [Range(1, long.MaxValue)]
        public long UserId { get; set; }

        [Required]
        [EnumDataType(typeof(ProjectRole))]
        public ProjectRole Role { get; set; }

        [Required]
        public Guid? Version { get; set; }
    }
}
