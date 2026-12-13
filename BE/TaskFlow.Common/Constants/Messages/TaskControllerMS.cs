namespace TaskFlow.Common.Constants.Messages
{
    // One file per controller (f01-workflow.md T3, approved 2026-10-25).
    public static class TaskControllerMS
    {
        public struct Create
        {
            public const string DueDateInPast = "Task.Create.DueDateInPast";
            public const string AssigneeNotFound = "Task.Create.AssigneeNotFound";

            // f01-workflow.md Revision R2, D13/A2: a Member supplying
            // priority or due date is refused, never silently dropped.
            public const string PlanningNotPermitted = "Task.Create.PlanningNotPermitted";

            // Revision R2, D12: AssignTasks (all roles) covers self-assign
            // only; assigning someone else on create needs AssignAnyone.
            public const string AssigneeNotPermitted = "Task.Create.AssigneeNotPermitted";

            // f12 §3: the target project is missing, or the caller is not a
            // member of it (R14). Used by the compat POST tasks as well.
            public const string ProjectNotFound = "Task.Create.ProjectNotFound";

            // f12 Gate D2: the assignee's concurrency token kept moving (a member
            // removal or concurrent capacity writes) on every attempt. HTTP 400,
            // same style as Task.Assign.Conflict.
            public const string Conflict = "Task.Create.Conflict";
            public const string Exception = "Task.Create.Exception";
        }

        public struct Get
        {
            public const string NotFound = "Task.Get.NotFound";
            public const string Exception = "Task.Get.Exception";
        }

        // AssigneeRequired / CapacityReached: F02 slice 3.1 (f02-capacity.md
        // Technical contract T3/T4).
        public struct Move
        {
            public const string NotFound = "Task.Move.NotFound";
            public const string Conflict = "Task.Move.Conflict";
            public const string InvalidTransition = "Task.Move.InvalidTransition";
            public const string SameStatus = "Task.Move.SameStatus";
            public const string ActorIsAssignee = "Task.Move.ActorIsAssignee";

            // f01-workflow.md Revision R2, D11: holder-only progression -
            // Todo->InProgress and InProgress->Review may only be done by
            // the task's current assignee. Distinct from ActorIsAssignee
            // (D5, leaving Review), per AC20.
            public const string ActorNotAssignee = "Task.Move.ActorNotAssignee";
            public const string AssigneeRequired = "Task.Move.AssigneeRequired";
            public const string CapacityReached = "Task.Move.CapacityReached";

            // ADR 0009 / f11 R2: leaving Review (both edges) additionally
            // requires a reviewer to be set, and the caller to be it - no
            // role override. Checked after ActorIsAssignee (D5), before
            // AssigneeRequired/capacity.
            public const string ReviewerRequired = "Task.Move.ReviewerRequired";
            public const string ActorNotReviewer = "Task.Move.ActorNotReviewer";

            // ADR 0010 / f11 Amendment A1: Review->Done additionally requires
            // the reviewer to have finished (RequiresReviewCompleted),
            // checked after ReviewerRequired/ActorNotReviewer and before the
            // ActorMustBeAssignee block below.
            public const string ReviewNotFinished = "Task.Move.ReviewNotFinished";
            public const string Exception = "Task.Move.Exception";
        }

        // ADR 0009 / f11 R1: validation order NotFound -> Conflict ->
        // NotInReview -> AlreadyTaken -> ActorIsAssignee.
        public struct TakeReview
        {
            public const string NotFound = "Task.TakeReview.NotFound";
            public const string Conflict = "Task.TakeReview.Conflict";
            public const string NotInReview = "Task.TakeReview.NotInReview";
            public const string AlreadyTaken = "Task.TakeReview.AlreadyTaken";
            public const string ActorIsAssignee = "Task.TakeReview.ActorIsAssignee";
            public const string Exception = "Task.TakeReview.Exception";
        }

        // ADR 0010 / f11 Amendment A1: Finish review. Validation order
        // NotFound -> Conflict -> NotInReview -> NoReviewer -> NotReviewer ->
        // AlreadyFinished.
        public struct FinishReview
        {
            public const string NotFound = "Task.FinishReview.NotFound";
            public const string Conflict = "Task.FinishReview.Conflict";
            public const string NotInReview = "Task.FinishReview.NotInReview";
            public const string NoReviewer = "Task.FinishReview.NoReviewer";
            public const string NotReviewer = "Task.FinishReview.NotReviewer";
            public const string AlreadyFinished = "Task.FinishReview.AlreadyFinished";
            public const string Exception = "Task.FinishReview.Exception";
        }

        // ADR 0010 / f11 Amendment A1: renamed from ReleaseReview (unreleased,
        // so no client break). Validation order NotFound -> Conflict ->
        // NotInReview -> NoReviewer -> NotPermitted -> AlreadyFinished ->
        // ReasonRequired.
        public struct StepOffReview
        {
            public const string NotFound = "Task.StepOffReview.NotFound";
            public const string Conflict = "Task.StepOffReview.Conflict";
            public const string NotInReview = "Task.StepOffReview.NotInReview";
            public const string NoReviewer = "Task.StepOffReview.NoReviewer";
            public const string NotPermitted = "Task.StepOffReview.NotPermitted";
            public const string AlreadyFinished = "Task.StepOffReview.AlreadyFinished";
            public const string ReasonRequired = "Task.StepOffReview.ReasonRequired";
            public const string Exception = "Task.StepOffReview.Exception";
        }

        // f02-capacity.md Technical contract T4 [SIGN-OFF]: the envelope's
        // error field for *.CapacityReached is formatted from this template,
        // naming the assignee and the configured limit - never a literal at
        // the call site.
        public struct Templates
        {
            public const string CapacityReached = "{0} already has {1} tasks in progress, which is the limit.";
        }

        // Done -> Review only, validated against TaskTransitions.Reopens, not
        // Moves (f01-workflow.md T3/T4, D6, AC6, AC13).
        public struct Reopen
        {
            public const string NotFound = "Task.Reopen.NotFound";
            public const string Conflict = "Task.Reopen.Conflict";
            public const string InvalidTransition = "Task.Reopen.InvalidTransition";
            public const string Exception = "Task.Reopen.Exception";
        }

        // Title/Description only - no history entry (f04-audit.md scope,
        // f01-workflow.md T5 endpoint 5).
        public struct Update
        {
            public const string NotFound = "Task.Update.NotFound";
            public const string Conflict = "Task.Update.Conflict";
            public const string Exception = "Task.Update.Exception";
        }

        public struct UpdatePriority
        {
            public const string NotFound = "Task.UpdatePriority.NotFound";
            public const string Conflict = "Task.UpdatePriority.Conflict";
            public const string Exception = "Task.UpdatePriority.Exception";
        }

        public struct UpdateDueDate
        {
            public const string NotFound = "Task.UpdateDueDate.NotFound";
            public const string Conflict = "Task.UpdateDueDate.Conflict";
            public const string DueDateInPast = "Task.UpdateDueDate.DueDateInPast";
            public const string Exception = "Task.UpdateDueDate.Exception";
        }

        // AssigneeRequired / CapacityReached: F02 slice 3.2 (f02-capacity.md
        // Technical contract T3/T4).
        public struct Assign
        {
            public const string NotFound = "Task.Assign.NotFound";
            public const string Conflict = "Task.Assign.Conflict";
            public const string AssigneeNotFound = "Task.Assign.AssigneeNotFound";
            public const string AssigneeRequired = "Task.Assign.AssigneeRequired";

            // f01-workflow.md Revision R2, D12/A3: assignment is locked
            // while the task is Review or Done, for every role including
            // Admin - closes the self-approval loophole. Reopen (Done ->
            // Review) is a status transition, not an Assign call, and is
            // unaffected (A3 exception).
            public const string Locked = "Task.Assign.Locked";

            // D12: AssignTasks (all roles) covers taking over (assign to
            // self) and releasing one's own assignment only; assigning or
            // clearing another user's assignment needs AssignAnyone.
            public const string SelfOnly = "Task.Assign.SelfOnly";
            public const string CapacityReached = "Task.Assign.CapacityReached";
            public const string Exception = "Task.Assign.Exception";
        }

        public struct Delete
        {
            public const string NotFound = "Task.Delete.NotFound";
            public const string Conflict = "Task.Delete.Conflict";
            public const string Exception = "Task.Delete.Exception";
        }

        public struct GetList
        {
            public const string Exception = "Task.GetList.Exception";
        }

        public struct GetBoard
        {
            public const string Exception = "Task.GetBoard.Exception";
        }

        // f12 "Task search (topbar)": q and limit are checked in the service so
        // each failure carries its own code, not Request.Validation.Failed.
        public struct Search
        {
            public const string QueryRequired = "Task.Search.QueryRequired";
            public const string QueryTooLong = "Task.Search.QueryTooLong";
            public const string InvalidLimit = "Task.Search.InvalidLimit";
            public const string Exception = "Task.Search.Exception";
        }
    }
}
