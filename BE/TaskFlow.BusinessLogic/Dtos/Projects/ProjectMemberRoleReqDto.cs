using TaskFlow.Common.Enums;

namespace TaskFlow.BusinessLogic.Dtos.Projects
{
    public class ProjectMemberRoleReqDto
    {
        public ProjectRole Role { get; set; }

        public Guid? Version { get; set; }
    }
}
