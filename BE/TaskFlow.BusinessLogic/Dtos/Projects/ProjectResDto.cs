using TaskFlow.Common.Enums;

namespace TaskFlow.BusinessLogic.Dtos.Projects
{
    public class ProjectResDto
    {
        public long Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public string? Description { get; set; }

        public Guid Version { get; set; }

        public ProjectRole MyRole { get; set; }

        // f12 §3: replaces the token's permission strings for client gating
        // inside a project (PR3).
        public string[] MyPermissions { get; set; } = [];

        public int MemberCount { get; set; }

        public DateTimeOffset CreatedAt { get; set; }
    }
}
