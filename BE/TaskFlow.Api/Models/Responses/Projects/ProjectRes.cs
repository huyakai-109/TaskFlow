using TaskFlow.Common.Enums;

namespace TaskFlow.Api.Models.Responses.Projects
{
    public class ProjectRes
    {
        public long Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public string? Description { get; set; }

        public Guid Version { get; set; }

        public ProjectRole MyRole { get; set; }

        public string[] MyPermissions { get; set; } = [];

        public int MemberCount { get; set; }

        public DateTimeOffset CreatedAt { get; set; }
    }
}
