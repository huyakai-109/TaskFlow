using TaskFlow.Common.Enums;

namespace TaskFlow.BusinessLogic.Dtos.Projects
{
    public class ProjectListItemResDto
    {
        public long Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public string? Description { get; set; }

        public ProjectRole MyRole { get; set; }

        public int MemberCount { get; set; }

        // Tasks not yet Done (soft-deleted tasks excluded).
        public int OpenTaskCount { get; set; }

        public DateTimeOffset CreatedAt { get; set; }
    }
}
