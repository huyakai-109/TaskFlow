namespace TaskFlow.BusinessLogic.Dtos.Tasks
{
    public class TaskReleaseReviewReqDto
    {
        public Guid? Version { get; set; }

        public string? Reason { get; set; }
    }
}
