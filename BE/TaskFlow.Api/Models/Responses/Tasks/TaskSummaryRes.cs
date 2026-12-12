using TaskFlow.Common.Enums;

namespace TaskFlow.Api.Models.Responses.Tasks
{
    public class TaskSummaryRes
    {
        public long Id { get; set; }

        // f12 §3, additive. ProjectName is filled by GET tasks only (null on the board).
        public long ProjectId { get; set; }

        public string? ProjectName { get; set; }

        public string Title { get; set; } = string.Empty;

        public TaskWorkflowStatus Status { get; set; }

        public TaskPriority Priority { get; set; }

        public AssigneeRes? Assignee { get; set; }

        // ADR 0009 / f11 "Shapes": same AssigneeRes shape as the assignee.
        public AssigneeRes? Reviewer { get; set; }

        // ADR 0010 / f11 Amendment A1.
        public DateTimeOffset? ReviewCompletedAt { get; set; }

        public bool CanTakeReview { get; set; }

        public bool CanFinishReview { get; set; }

        // Renamed from CanReleaseReview.
        public bool CanStepOffReview { get; set; }

        public DateOnly? DueDate { get; set; }

        public bool IsOverdue { get; set; }

        public DateTimeOffset? CompletedAt { get; set; }

        public Guid Version { get; set; }

        public List<AllowedTransitionRes> AllowedTransitions { get; set; } = [];

        public bool CanTakeOver { get; set; }

        public bool CanAssignOthers { get; set; }

        public LastTransitionRes? LastTransition { get; set; }
    }

    public class LastTransitionRes
    {
        public string? From { get; set; }

        public string To { get; set; } = string.Empty;

        public LastTransitionActorRes? Actor { get; set; }

        public DateTimeOffset At { get; set; }
    }

    public class LastTransitionActorRes
    {
        public long Id { get; set; }

        public string UserName { get; set; } = string.Empty;

        public string? DisplayName { get; set; }
    }
}
