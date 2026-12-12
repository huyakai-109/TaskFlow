using TaskFlow.Common.Enums;

namespace TaskFlow.Api.Models.Responses.Projects
{
    public class ProjectListItemRes
    {
        public long Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public string? Description { get; set; }

        public ProjectRole MyRole { get; set; }

        public int MemberCount { get; set; }

        public int OpenTaskCount { get; set; }

        public DateTimeOffset CreatedAt { get; set; }
    }
}
