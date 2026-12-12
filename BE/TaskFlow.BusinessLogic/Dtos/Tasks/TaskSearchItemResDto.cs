using TaskFlow.Common.Enums;

namespace TaskFlow.BusinessLogic.Dtos.Tasks
{
    // f12 "Task search (topbar)": the lightweight row of GET projects/{projectId}/tasks/search.
    public class TaskSearchItemResDto
    {
        public long Id { get; set; }

        public string Title { get; set; } = string.Empty;

        public TaskWorkflowStatus Status { get; set; }

        public TaskPriority Priority { get; set; }

        public long? AssigneeId { get; set; }

        public string? AssigneeUserName { get; set; }

        public DateOnly? DueDate { get; set; }

        public bool IsOverdue { get; set; }
    }
}
