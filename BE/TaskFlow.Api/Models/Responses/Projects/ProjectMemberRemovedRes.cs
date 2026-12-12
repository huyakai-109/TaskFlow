namespace TaskFlow.Api.Models.Responses.Projects
{
    public class ProjectMemberRemovedRes
    {
        public List<long> UnassignedTaskIds { get; set; } = [];

        public List<long> ReturnedToTodoTaskIds { get; set; } = [];

        public List<long> SteppedOffReviewTaskIds { get; set; } = [];

        public Guid ProjectVersion { get; set; }
    }
}
