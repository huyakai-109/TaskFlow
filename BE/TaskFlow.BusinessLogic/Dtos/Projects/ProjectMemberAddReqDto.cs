using TaskFlow.Common.Enums;

namespace TaskFlow.BusinessLogic.Dtos.Projects
{
    public class ProjectMemberAddReqDto
    {
        public long UserId { get; set; }

        public ProjectRole Role { get; set; }

        public Guid? Version { get; set; }
    }
}
