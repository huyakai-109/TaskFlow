using TaskFlow.Common.Enums;

namespace TaskFlow.BusinessLogic.Dtos.Tasks
{
    // Board card / list row shape (f01-workflow.md T5 TaskSummaryRes).
    public class TaskSummaryResDto
    {
        public long Id { get; set; }

        // f12 §3, additive. ProjectName is filled by GET tasks only (null on the board).
        public long ProjectId { get; set; }

        public string? ProjectName { get; set; }

        public string Title { get; set; } = string.Empty;

        public TaskWorkflowStatus Status { get; set; }

        public TaskPriority Priority { get; set; }

        public long? AssigneeId { get; set; }

        public string? AssigneeUserName { get; set; }

        // ADR 0009 / f11 R1, R5 - same shape as the detail read.
        public long? ReviewerId { get; set; }

        public string? ReviewerUserName { get; set; }

        // ADR 0010 / f11 Amendment A1 - same shape as the detail read.
        public DateTimeOffset? ReviewCompletedAt { get; set; }

        public bool CanTakeReview { get; set; }

        public bool CanFinishReview { get; set; }

        // Renamed from CanReleaseReview.
        public bool CanStepOffReview { get; set; }

        public DateOnly? DueDate { get; set; }

        public bool IsOverdue { get; set; }

        public DateTimeOffset? CompletedAt { get; set; }

        public Guid Version { get; set; }

        public List<AllowedTransitionResDto> AllowedTransitions { get; set; } = [];

        // f01-workflow.md Revision R2: canTakeOver (caller holds AssignTasks,
        // status not in {Review, Done}, assignee != caller) and
        // canAssignOthers (caller holds AssignAnyone, status not in
        // {Review, Done}). Capacity is deliberately not applied, same as D10.
        public bool CanTakeOver { get; set; }

        public bool CanAssignOthers { get; set; }

        // f10-read-models-and-sort.md Section 3, additive.
        public LastTransitionResDto? LastTransition { get; set; }
    }
}
