namespace TaskFlow.BusinessLogic.Dtos.Projects
{
    // f12 §3 member-candidates (Gate D2): only what the add-member picker
    // shows - no system role, no account state.
    public class ProjectMemberCandidateResDto
    {
        public long Id { get; set; }

        public string? DisplayName { get; set; }

        public string? AvatarUrl { get; set; }
    }
}
