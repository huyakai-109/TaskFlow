namespace TaskFlow.BusinessLogic.Dtos.Projects
{
    // f12 R11 / §3: the task ids the removal cascade changed. A task held in
    // Review with a reviewer appears in all three lists.
    public class ProjectMemberRemovedResDto
    {
        public List<long> UnassignedTaskIds { get; set; } = [];

        public List<long> ReturnedToTodoTaskIds { get; set; } = [];

        public List<long> SteppedOffReviewTaskIds { get; set; } = [];

        public Guid ProjectVersion { get; set; }
    }
}
