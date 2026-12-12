namespace TaskFlow.Api.Models.Responses.Projects
{
    public class ProjectMemberCandidateRes
    {
        public long Id { get; set; }

        public string UserName { get; set; } = string.Empty;

        public string? DisplayName { get; set; }

        public string? AvatarUrl { get; set; }
    }
}
