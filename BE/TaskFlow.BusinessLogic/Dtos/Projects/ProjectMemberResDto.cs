using TaskFlow.Common.Enums;

namespace TaskFlow.BusinessLogic.Dtos.Projects
{
    public class ProjectMemberResDto
    {
        public long UserId { get; set; }

        public string UserName { get; set; } = string.Empty;

        public string? DisplayName { get; set; }

        public string? AvatarUrl { get; set; }

        public ProjectRole Role { get; set; }

        public bool IsActive { get; set; }

        public DateTimeOffset AddedAt { get; set; }
    }
}
