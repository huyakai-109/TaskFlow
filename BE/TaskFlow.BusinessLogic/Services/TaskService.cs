using TaskFlow.BusinessLogic.Dtos.Base;
using TaskFlow.BusinessLogic.Dtos.Tasks;
using TaskFlow.Common.Constants;
using TaskFlow.Common.Constants.Messages;
using TaskFlow.Common.Enums;
using TaskFlow.Common.Helpers;
using TaskFlow.DataAccess.Entities;
using TaskFlow.Repositories.UoW;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MySqlConnector;

namespace TaskFlow.BusinessLogic.Services
{
    public interface ITaskService
    {
        Task<(string ErrorCode, TaskDetailResDto? Task)> Create(long projectId, TaskCreateReqDto requestDto, long actorUserId);

        Task<(string ErrorCode, TaskDetailResDto? Task)> Get(long id, long actorUserId);

        // f02-capacity.md Technical contract T4 [SIGN-OFF]: the result gains
        // an optional ErrorMessage alongside the error code, carrying the
        // formatted *.CapacityReached text (naming the assignee and the
        // limit). Internal change only - no wire contract change.
        Task<(string ErrorCode, TaskDetailResDto? Task, string? ErrorMessage)> Move(long id, TaskMoveReqDto requestDto, long actorUserId);

        Task<(string ErrorCode, TaskDetailResDto? Task)> Reopen(long id, TaskReopenReqDto requestDto, long actorUserId);

        Task<(string ErrorCode, TaskDetailResDto? Task)> Update(long id, TaskUpdateReqDto requestDto, long actorUserId);

        Task<(string ErrorCode, TaskDetailResDto? Task)> UpdatePriority(long id, TaskUpdatePriorityReqDto requestDto, long actorUserId);

        Task<(string ErrorCode, TaskDetailResDto? Task)> UpdateDueDate(long id, TaskUpdateDueDateReqDto requestDto, long actorUserId);

        // f02-capacity.md Technical contract T4 [SIGN-OFF]: same ErrorMessage
        // addition as Move (slice 3.2), for *.CapacityReached.
        Task<(string ErrorCode, TaskDetailResDto? Task, string? ErrorMessage)> Assign(long id, TaskAssignReqDto requestDto, long actorUserId);

        Task<string> Delete(long id, Guid version, long actorUserId);

        Task<(string ErrorCode, BoardResDto? Board)> GetBoard(long projectId, long actorUserId, TaskSortOrder sort = TaskSortOrder.Priority);

        Task<Pagination<TaskSummaryResDto>> GetList(TaskWorkflowStatus? status, bool? isOverdue, long? assigneeId, bool? reviewQueue, long? reviewerId, long? projectId, int start, int length, long actorUserId, TaskSortOrder sort = TaskSortOrder.Priority);

        Task<(string ErrorCode, Pagination<TaskSummaryResDto>? Page)> GetProjectList(long projectId, TaskWorkflowStatus? status, bool? isOverdue, long? assigneeId, bool? reviewQueue, long? reviewerId, int start, int length, long actorUserId, TaskSortOrder sort = TaskSortOrder.Priority);

        // f12 "Task search (topbar)": access (NotFound / Forbidden) first, then
        // q and limit, each with its own Task.Search.* code.
        Task<(string ErrorCode, List<TaskSearchItemResDto>? Items)> Search(long projectId, string? q, int? limit, long actorUserId);

        // ADR 0009 / f11 R1: validation order NotFound -> Conflict ->
        // NotInReview -> AlreadyTaken -> ActorIsAssignee.
        Task<(string ErrorCode, TaskDetailResDto? Task)> TakeReview(long id, TaskTakeReviewReqDto requestDto, long actorUserId);

        // ADR 0010 / f11 Amendment A1 R1a: validation order NotFound ->
        // Conflict -> NotInReview -> NoReviewer -> NotReviewer ->
        // AlreadyFinished.
        Task<(string ErrorCode, TaskDetailResDto? Task)> FinishReview(long id, TaskFinishReviewReqDto requestDto, long actorUserId);

        // ADR 0010 / f11 Amendment A1 R3: validation order NotFound ->
        // Conflict -> NotInReview -> NoReviewer -> NotPermitted ->
        // AlreadyFinished -> ReasonRequired. Renamed from ReleaseReview.
        Task<(string ErrorCode, TaskDetailResDto? Task)> StepOffReview(long id, TaskStepOffReviewReqDto requestDto, long actorUserId);
    }

    public class TaskService(
        IConfiguration configuration,
        IUnitOfWork unitOfWork,
        IProjectAccessService projectAccessService,
        ILogger<TaskService> logger) : ITaskService
    {
        // f01-workflow.md T5 endpoint 3: always five columns in lifecycle
        // order; F01 ships 50/column, F03 sets per-column page sizes later.
        private static readonly TaskWorkflowStatus[] BoardColumnOrder =
        [
            TaskWorkflowStatus.Backlog,
            TaskWorkflowStatus.Todo,
            TaskWorkflowStatus.InProgress,
            TaskWorkflowStatus.Review,
            TaskWorkflowStatus.Done,
        ];

        private const int BoardColumnPageSize = 50;

        // f03-sorting.md D4 / Technical contract: Done is windowed to the 20
        // most recently completed tasks, never the full column.
        private const int DoneColumnPageSize = 20;

        // f12 "Task search (topbar)": q is 1-100 chars, limit 1-20 (default 10).
        private const int SearchQueryMaxLength = 100;
        private const int SearchDefaultLimit = 10;
        private const int SearchMaxLimit = 20;

        // f12 R19 / §4.5: Create re-runs its block when the assignee's
        // concurrency stamp moved under it (see Create).
        private const int MaxCreateAttempts = 3;

        private readonly string _timeZone = configuration.GetSection(ConfigKeys.Workflow.TimeZone).Get<string>()!;
        private readonly int _maxInProgressPerAssignee = configuration.GetSection(ConfigKeys.Workflow.MaxInProgressPerAssignee).Get<int>();

        // f01-workflow.md Revision R2, D13/D12: order fixed by the contract -
        // PlanningNotPermitted -> AssigneeNotPermitted -> DueDateInPast ->
        // AssigneeNotFound. Priority defaults to Normal when the caller
        // omits it (optional field, T5 Revision R2).
        // f12: project first (ForProject before the retried block, Gate A
        // Q11): a missing project and a non-member both get
        // Task.Create.ProjectNotFound (R14); a member without CreateTasks gets
        // Project.Access.Forbidden.
        public async Task<(string ErrorCode, TaskDetailResDto? Task)> Create(long projectId, TaskCreateReqDto requestDto, long actorUserId)
        {
            var access = await projectAccessService.ForProject(projectId, actorUserId);
            if (access == null)
            {
                return (TaskControllerMS.Create.ProjectNotFound, null);
            }

            if (!access.Has(Permissions.Tasks.CreateTasks))
            {
                return (ProjectControllerMS.Access.Forbidden, null);
            }

            var callerPermissions = access.Permissions;

            if (!callerPermissions.Contains(Permissions.Tasks.PlanTasks) &&
                (requestDto.Priority.HasValue || requestDto.DueDate.HasValue))
            {
                return (TaskControllerMS.Create.PlanningNotPermitted, null);
            }

            if (!callerPermissions.Contains(Permissions.Tasks.AssignAnyone) &&
                requestDto.AssigneeId.HasValue && requestDto.AssigneeId.Value != actorUserId)
            {
                return (TaskControllerMS.Create.AssigneeNotPermitted, null);
            }

            var today = TodayInZone();

            if (requestDto.DueDate.HasValue && requestDto.DueDate.Value < today)
            {
                return (TaskControllerMS.Create.DueDateInPast, null);
            }

            string? assigneeUserName = null;
            if (requestDto.AssigneeId.HasValue)
            {
                var assignee = await unitOfWork.GetRepository<User>().FindById(requestDto.AssigneeId.Value);
                if (assignee == null || assignee.DeactivatedAt.HasValue)
                {
                    return (TaskControllerMS.Create.AssigneeNotFound, null);
                }

                assigneeUserName = assignee.UserName;
            }

            // The history row's TaskId can only be known once the task's
            // identity value is generated, so this is the multi-aggregate-write
            // case (dotnet-patterns.md Recipe 8), not the single-SaveChanges()
            // case f01-workflow.md T2 describes for move/reopen/assign - those
            // mutate a task that already has a real id. Everything this
            // operation reads and writes happens inside the retried block.
            //
            // f12 R19 / §4.5 (Gate D2): the assignee row is loaded (tracked)
            // BEFORE the membership read and its ConcurrencyStamp is bumped in
            // this commit. A member removal bumps the same stamp in its own
            // commit, so a removal that commits between the membership read and
            // this write makes the write fail; the block then runs again and
            // the re-read membership refuses the assignee. Without a retrying
            // execution strategy configured, the re-run is the loop below.
            var strategy = unitOfWork.DbContext.Database.CreateExecutionStrategy();
            TaskItem? task;
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    task = await strategy.ExecuteAsync(requestDto, async (_, state, _) =>
                    {
                        unitOfWork.DbContext.ChangeTracker.Clear();

                        User? assigneeRow = null;
                        if (state.AssigneeId.HasValue)
                        {
                            assigneeRow = await unitOfWork.GetRepository<User>().FindById(state.AssigneeId.Value);

                            // f12 R19: the assignee must be a member of this project.
                            // Read inside the retried block, before anything is
                            // written; a non-member gets the existing AssigneeNotFound
                            // (not an oracle).
                            if (assigneeRow == null || assigneeRow.DeactivatedAt.HasValue || !await IsProjectMember(projectId, assigneeRow.Id))
                            {
                                return (TaskItem?)null;
                            }

                            assigneeRow.ConcurrencyStamp = Guid.NewGuid().ToString();
                        }

                        var newTask = new TaskItem
                        {
                            ProjectId = projectId,
                            Title = state.Title,
                            Description = state.Description,
                            Status = TaskWorkflowStatus.Backlog,
                            Priority = state.Priority ?? TaskPriority.Normal,
                            AssigneeId = state.AssigneeId,
                            DueDate = state.DueDate,
                            CompletedAt = null,
                            IsOverdue = TaskOverdueRule.IsOverdue(state.DueDate, TaskWorkflowStatus.Backlog, today),
                            Version = Guid.NewGuid(),
                        };

                        await using var transaction = await unitOfWork.DbContext.Database.BeginTransactionAsync();

                        await unitOfWork.GetRepository<TaskItem>().Add(newTask);
                        await unitOfWork.SaveChanges();

                        var history = new TaskHistory
                        {
                            TaskId = newTask.Id,
                            Event = TaskHistoryEvent.Created,
                            ActorUserId = actorUserId,
                        };
                        await unitOfWork.GetRepository<TaskHistory>().Add(history);

                        // ADR 0009 / f11 R14: Assigned, same commit as the history row.
                        if (state.AssigneeId.HasValue && await ShouldNotify(state.AssigneeId.Value, actorUserId, assigneeRow))
                        {
                            var notification = new TaskNotification
                            {
                                RecipientUserId = state.AssigneeId.Value,
                                TaskId = newTask.Id,
                                Event = TaskNotificationEvent.Assigned,
                                ActorUserId = actorUserId,
                            };
                            await unitOfWork.GetRepository<TaskNotification>().Add(notification);
                        }

                        await unitOfWork.SaveChanges();

                        await transaction.CommitAsync();

                        return newTask;
                    }, verifySucceeded: null, cancellationToken: default);
                    break;
                }
                catch (Exception ex) when (ex is DbUpdateConcurrencyException || IsDeadlock(ex))
                {
                    // The assignee's stamp changed under us (a removal, or a
                    // concurrent capacity write for the same person): run the
                    // block again on fresh data. Losing every attempt is a
                    // normal concurrency outcome, not a server error.
                    if (attempt >= MaxCreateAttempts)
                    {
                        logger.LogWarning(ex, "Create task in project {ProjectId} lost {Attempts} concurrency attempts; treated as Task.Create.Conflict", projectId, attempt);
                        return (TaskControllerMS.Create.Conflict, null);
                    }
                }
            }

            if (task == null)
            {
                return (TaskControllerMS.Create.AssigneeNotFound, null);
            }

            return (string.Empty, BuildDetail(task, assigneeUserName, null, actorUserId, callerPermissions));
        }

        public async Task<(string ErrorCode, TaskDetailResDto? Task)> Get(long id, long actorUserId)
        {
            // f12 §4.1: membership first (non-member == missing id, R14),
            // then the project role's permission (403 only for members).
            var access = await projectAccessService.ForTask(id, actorUserId);
            if (access == null)
            {
                return (TaskControllerMS.Get.NotFound, null);
            }

            if (!access.Has(Permissions.Tasks.ViewTasks))
            {
                return (ProjectControllerMS.Access.Forbidden, null);
            }

            var callerPermissions = access.Permissions;

            var query = await unitOfWork.GetRepository<TaskItem>().QueryCondition(i => i.Id == id);
            var task = query.FirstOrDefault();

            if (task == null)
            {
                return (TaskControllerMS.Get.NotFound, null);
            }

            var assigneeUserName = await ResolveUserName(task.AssigneeId);
            var reviewerUserName = await ResolveUserName(task.ReviewerId);

            var detail = BuildDetail(task, assigneeUserName, reviewerUserName, actorUserId, callerPermissions);
            detail.LastTransition = await BuildLastTransition(task);

            return (string.Empty, detail);
        }

        // D3 + T2 validation order: existence -> version -> transition validity
        // (same-status, then the transition table) -> actor rule (D5) ->
        // AssigneeRequired -> capacity (f02-capacity.md Technical contract T3).
        public async Task<(string ErrorCode, TaskDetailResDto? Task, string? ErrorMessage)> Move(long id, TaskMoveReqDto requestDto, long actorUserId)
        {
            // f12 §4.1: membership first (non-member == missing id, R14),
            // then the project role's permission (403 only for members).
            var access = await projectAccessService.ForTask(id, actorUserId);
            if (access == null)
            {
                return (TaskControllerMS.Move.NotFound, null, null);
            }

            if (!access.Has(Permissions.Tasks.MoveTasks))
            {
                return (ProjectControllerMS.Access.Forbidden, null, null);
            }

            var callerPermissions = access.Permissions;

            var query = await unitOfWork.GetRepository<TaskItem>().QueryCondition(i => i.Id == id, disableTracking: false);
            var task = query.FirstOrDefault();

            if (task == null)
            {
                return (TaskControllerMS.Move.NotFound, null, null);
            }

            if (task.Version != requestDto.Version)
            {
                return (TaskControllerMS.Move.Conflict, null, null);
            }

            if (requestDto.Status == task.Status)
            {
                return (TaskControllerMS.Move.SameStatus, null, null);
            }

            var edge = TaskTransitions.FindMove(task.Status, requestDto.Status);
            if (edge == null)
            {
                return (TaskControllerMS.Move.InvalidTransition, null, null);
            }

            if (edge.ActorMustNotBeAssignee && task.AssigneeId.HasValue && task.AssigneeId.Value == actorUserId)
            {
                return (TaskControllerMS.Move.ActorIsAssignee, null, null);
            }

            // ADR 0009 / f11 R2: leaving Review (both edges) is owned by the
            // task's reviewer - checked right after D5's ActorIsAssignee,
            // before AssigneeRequired/capacity. No role override (unlike
            // ActorMustBeAssignee's takeover path below).
            if (edge.ActorMustBeReviewer)
            {
                if (!task.ReviewerId.HasValue)
                {
                    return (TaskControllerMS.Move.ReviewerRequired, null, null);
                }

                if (task.ReviewerId.Value != actorUserId)
                {
                    return (TaskControllerMS.Move.ActorNotReviewer, null, null);
                }
            }

            // ADR 0010 / f11 Amendment A1 R2: Review->Done additionally
            // requires the reviewer to have finished - checked after the
            // ActorMustBeReviewer block above (which Review->Done no longer
            // carries) and before the ActorMustBeAssignee (holder) block
            // below.
            if (edge.RequiresReviewCompleted)
            {
                if (!task.ReviewerId.HasValue)
                {
                    return (TaskControllerMS.Move.ReviewerRequired, null, null);
                }

                if (!task.ReviewCompletedAt.HasValue)
                {
                    return (TaskControllerMS.Move.ReviewNotFinished, null, null);
                }
            }

            // f01-workflow.md Revision R2, D11: holder-only progression -
            // Todo->InProgress and InProgress->Review may only be performed
            // by the task's current assignee, no role bypass. No assignee at
            // all -> AssigneeRequired (unchanged code, AC2c); an assignee
            // who is someone else -> the new ActorNotAssignee, distinct from
            // D5's ActorIsAssignee (AC20).
            if (edge.ActorMustBeAssignee)
            {
                if (!task.AssigneeId.HasValue)
                {
                    return (TaskControllerMS.Move.AssigneeRequired, null, null);
                }

                if (task.AssigneeId.Value != actorUserId)
                {
                    return (TaskControllerMS.Move.ActorNotAssignee, null, null);
                }
            }

            // F02 D5/T3: a status that requires an assignee needs one that
            // still resolves to a real user. OccupiesSlot(toStatus) is a
            // subset of AssigneeRequiredWhile(toStatus) (InProgress only, vs
            // InProgress/Review/Done), so the assignee loaded here is reused
            // below for the capacity check and the token bump - no second load.
            User? targetAssignee = null;
            if (TaskCapacityRule.AssigneeRequiredWhile(requestDto.Status))
            {
                if (!task.AssigneeId.HasValue)
                {
                    return (TaskControllerMS.Move.AssigneeRequired, null, null);
                }

                targetAssignee = await unitOfWork.GetRepository<User>().FindById(task.AssigneeId.Value);
                if (targetAssignee == null)
                {
                    return (TaskControllerMS.Move.AssigneeRequired, null, null);
                }
            }

            // F02 D7/T1: the assignee row (and its ConcurrencyStamp) is loaded
            // tracked and counted against before either row is written, so the
            // UPDATE Users ... WHERE ConcurrencyStamp = @original the loser of
            // two concurrent writers emits always fails once the winner
            // commits (ADR 0002).
            if (TaskCapacityRule.OccupiesSlot(requestDto.Status))
            {
                // targetAssignee is guaranteed non-null here only because
                // OccupiesSlot(status) is, today, a strict subset of
                // AssigneeRequiredWhile(status) (both declared together in
                // TaskCapacityRule.cs) - if that invariant is ever broken,
                // this throws a NullReferenceException instead of returning
                // a clean error code. Assign (slice 3.2) relies on the same
                // invariant for the same reason.
                var activeCount = await CountActiveInProgress(targetAssignee!.Id, task.Id);
                if (activeCount >= _maxInProgressPerAssignee)
                {
                    var message = string.Format(TaskControllerMS.Templates.CapacityReached, PersonNameHelper.Label(targetAssignee.DisplayName, targetAssignee.UserName), _maxInProgressPerAssignee);
                    return (TaskControllerMS.Move.CapacityReached, null, message);
                }

                targetAssignee.ConcurrencyStamp = Guid.NewGuid().ToString();
            }

            var fromStatus = task.Status;
            task.Status = requestDto.Status;

            if (task.Status == TaskWorkflowStatus.Done)
            {
                var today = TodayInZone();
                task.CompletedAt = DateTimeHelper.GetDtOffset();
                task.IsOverdue = TaskOverdueRule.IsOverdue(task.DueDate, TaskWorkflowStatus.Done, today);
            }

            // ADR 0010 / f11 Amendment A1 R4: Review->InProgress (send back)
            // clears both the reviewer and the finished timestamp; Review->
            // Done keeps both (they record who approved and when).
            if (fromStatus == TaskWorkflowStatus.Review && task.Status == TaskWorkflowStatus.InProgress)
            {
                task.ReviewerId = null;
                task.ReviewCompletedAt = null;
            }

            task.Version = Guid.NewGuid();

            var history = new TaskHistory
            {
                TaskId = task.Id,
                Event = TaskHistoryEvent.StatusChanged,
                ActorUserId = actorUserId,
                FromValue = fromStatus.ToString(),
                ToValue = task.Status.ToString(),
            };
            await unitOfWork.GetRepository<TaskHistory>().Add(history);

            // D7: a rework move raises the assignee's one in-app notification.
            // Named explicitly by edge rather than "ActorMustNotBeAssignee &&
            // RequiresAssignee", which Review->Done also satisfies.
            if (edge.From == TaskWorkflowStatus.Review && edge.To == TaskWorkflowStatus.InProgress && task.AssigneeId.HasValue)
            {
                var notification = new TaskNotification
                {
                    RecipientUserId = task.AssigneeId.Value,
                    TaskId = task.Id,
                    Event = TaskNotificationEvent.ReturnedForRework,
                    ActorUserId = actorUserId,
                };
                await unitOfWork.GetRepository<TaskNotification>().Add(notification);
            }

            try
            {
                // Exactly one SaveChanges(): task update + history insert +
                // notification insert commit together or not at all (AC31).
                await unitOfWork.SaveChanges();
            }
            catch (DbUpdateConcurrencyException)
            {
                return (TaskControllerMS.Move.Conflict, null, null);
            }
            catch (Exception ex) when (IsDeadlock(ex))
            {
                // Two real concurrent writers can make InnoDB pick a deadlock
                // victim instead of cleanly affecting 0 rows (confirmed
                // empirically under slice 1.2's AC29 test, ROADMAP R13): the
                // victim's whole transaction is already rolled back, so this
                // is the same "someone else moved it, please retry" case as
                // the optimistic-concurrency miss above, not a defect to
                // surface as 500. Pomelo's non-retrying execution strategy
                // wraps the MySqlException two levels deep, inside an
                // InvalidOperationException inside a DbUpdateException, so
                // the type itself can't be matched in the catch clause -
                // only the unwrapped chain can. Any other DbUpdateException
                // (lost connection, FK violation, ...) is deliberately left
                // uncaught here and surfaces as Task.Move.Exception (500) in
                // the controller - IsDeadlock only matches MySQL error 1213.
                // F02 T2: this same deadlock mode is now also reachable via the
                // FK S-lock on the Users row the capacity write bumps under
                // T1 (ADR 0002) - no new handling needed, same catch.
                logger.LogWarning(ex, "Move task {Id} hit a MySQL deadlock (1213); treated as Task.Move.Conflict", id);
                return (TaskControllerMS.Move.Conflict, null, null);
            }

            string? assigneeUserName = targetAssignee?.UserName;
            if (assigneeUserName == null && task.AssigneeId.HasValue)
            {
                var assignee = await unitOfWork.GetRepository<User>().FindById(task.AssigneeId.Value);
                assigneeUserName = assignee?.UserName;
            }

            var reviewerUserName = await ResolveUserName(task.ReviewerId);

            return (string.Empty, BuildDetail(task, assigneeUserName, reviewerUserName, actorUserId, callerPermissions), null);
        }

        // F02 D2/D3/D6/T3: one indexed query, Id != task.Id implements D3/AC9
        // directly (a no-op reassignment to oneself is never refused), the
        // query filter excludes soft-deleted rows (D6, AC20).
        //
        // IgnoreQueryFilters allow-list entry (f12 R21 / ADR 0011 §7): the
        // F02 limit is global per person, across every project, including
        // ones the caller cannot see. The filter is dropped to count them;
        // !IsDeleted is re-applied by hand (D6), and only a number leaves this
        // method - never a task, title or project (Q3).
        private async Task<int> CountActiveInProgress(long assigneeId, long taskId)
        {
            return await unitOfWork.DbContext.Set<TaskItem>()
                .IgnoreQueryFilters()
                .CountAsync(i => !i.IsDeleted && i.AssigneeId == assigneeId && i.Status == TaskWorkflowStatus.InProgress && i.Id != taskId);
        }

        // f12 R19: assignee and reviewer must be members of the task's project.
        // R9 already keeps system Admins out of ProjectMembers.
        private async Task<bool> IsProjectMember(long projectId, long userId)
        {
            return await unitOfWork.DbContext.Set<ProjectMember>()
                .AnyAsync(pm => pm.ProjectId == projectId && pm.UserId == userId);
        }

        // D6/AC6: validated against TaskTransitions.Reopens only - Done is not
        // reachable through Move (AC13). Same validation order as Move
        // (existence -> version -> transition) minus the actor rule, which
        // the Done->Review edge does not carry. AC21 (ReopenTasks) is the
        // [Authorize(Policy)] 403; AC22 (blank reason) is TaskReopenReq's
        // [Required] shape rule - neither needs a check here.
        public async Task<(string ErrorCode, TaskDetailResDto? Task)> Reopen(long id, TaskReopenReqDto requestDto, long actorUserId)
        {
            // f12 §4.1: membership first (non-member == missing id, R14),
            // then the project role's permission (403 only for members).
            var access = await projectAccessService.ForTask(id, actorUserId);
            if (access == null)
            {
                return (TaskControllerMS.Reopen.NotFound, null);
            }

            if (!access.Has(Permissions.Tasks.ReopenTasks))
            {
                return (ProjectControllerMS.Access.Forbidden, null);
            }

            var callerPermissions = access.Permissions;

            var query = await unitOfWork.GetRepository<TaskItem>().QueryCondition(i => i.Id == id, disableTracking: false);
            var task = query.FirstOrDefault();

            if (task == null)
            {
                return (TaskControllerMS.Reopen.NotFound, null);
            }

            if (task.Version != requestDto.Version)
            {
                return (TaskControllerMS.Reopen.Conflict, null);
            }

            var edge = TaskTransitions.FindReopen(task.Status, TaskWorkflowStatus.Review);
            if (edge == null)
            {
                return (TaskControllerMS.Reopen.InvalidTransition, null);
            }

            var today = TodayInZone();
            var wasOverdue = task.IsOverdue;

            task.Status = TaskWorkflowStatus.Review;
            task.CompletedAt = null;
            task.IsOverdue = TaskOverdueRule.IsOverdue(task.DueDate, task.Status, today);

            // ADR 0010 / f11 Amendment A1 R4: Done->Review (reopen) clears
            // both the reviewer and the finished timestamp - no history row
            // for the clear itself, deterministic from this Reopened entry.
            task.ReviewerId = null;
            task.ReviewCompletedAt = null;

            task.Version = Guid.NewGuid();

            var history = new TaskHistory
            {
                TaskId = task.Id,
                Event = TaskHistoryEvent.Reopened,
                ActorUserId = actorUserId,
                FromValue = nameof(TaskWorkflowStatus.Done),
                ToValue = nameof(TaskWorkflowStatus.Review),
                Reason = requestDto.Reason,
            };
            await unitOfWork.GetRepository<TaskHistory>().Add(history);

            // ADR 0009 / f11 R14: Reopened, to the holder, reason copied from
            // this immutable history row.
            if (task.AssigneeId.HasValue && await ShouldNotify(task.AssigneeId.Value, actorUserId))
            {
                var reopenedNotification = new TaskNotification
                {
                    RecipientUserId = task.AssigneeId.Value,
                    TaskId = task.Id,
                    Event = TaskNotificationEvent.Reopened,
                    ActorUserId = actorUserId,
                    Reason = requestDto.Reason,
                };
                await unitOfWork.GetRepository<TaskNotification>().Add(reopenedNotification);
            }

            // AC23 + f01-workflow.md T7 assumption: reopening a task whose due
            // date has already passed writes a second entry, OverdueMarked,
            // whose actor is the reopening user (not System - F04 AC8
            // constrains only the nightly job's actor). Both entries commit in
            // this same SaveChanges() (AC31, F04 AC10).
            if (!wasOverdue && task.IsOverdue)
            {
                var overdueHistory = new TaskHistory
                {
                    TaskId = task.Id,
                    Event = TaskHistoryEvent.OverdueMarked,
                    ActorUserId = actorUserId,
                };
                await unitOfWork.GetRepository<TaskHistory>().Add(overdueHistory);
            }

            try
            {
                await unitOfWork.SaveChanges();
            }
            catch (DbUpdateConcurrencyException)
            {
                return (TaskControllerMS.Reopen.Conflict, null);
            }
            catch (Exception ex) when (IsDeadlock(ex))
            {
                // Same MySQL 1213 lock-upgrade deadlock Move hits under
                // concurrent writers (ROADMAP R13); reopen inserts into
                // TaskHistories in the same SaveChanges() as its UPDATE, so the
                // identical mechanism applies here. See TaskService.Move's
                // catch clause for the full explanation.
                logger.LogWarning(ex, "Reopen task {Id} hit a MySQL deadlock (1213); treated as Task.Reopen.Conflict", id);
                return (TaskControllerMS.Reopen.Conflict, null);
            }

            var assigneeUserName = await ResolveUserName(task.AssigneeId);

            // R4: Reopen always clears the reviewer (above), so this is
            // always null here - no lookup needed.
            return (string.Empty, BuildDetail(task, assigneeUserName, null, actorUserId, callerPermissions));
        }

        // Title/Description only - no history entry (f04-audit.md scope,
        // f01-workflow.md T5 endpoint 5). Same existence -> version guard as
        // every other mutating path; same two-catch concurrency shape (T2).
        public async Task<(string ErrorCode, TaskDetailResDto? Task)> Update(long id, TaskUpdateReqDto requestDto, long actorUserId)
        {
            // f12 §4.1: membership first (non-member == missing id, R14),
            // then the project role's permission (403 only for members).
            var access = await projectAccessService.ForTask(id, actorUserId);
            if (access == null)
            {
                return (TaskControllerMS.Update.NotFound, null);
            }

            if (!access.Has(Permissions.Tasks.UpdateTasks))
            {
                return (ProjectControllerMS.Access.Forbidden, null);
            }

            var callerPermissions = access.Permissions;

            var query = await unitOfWork.GetRepository<TaskItem>().QueryCondition(i => i.Id == id, disableTracking: false);
            var task = query.FirstOrDefault();

            if (task == null)
            {
                return (TaskControllerMS.Update.NotFound, null);
            }

            if (task.Version != requestDto.Version)
            {
                return (TaskControllerMS.Update.Conflict, null);
            }

            task.Title = requestDto.Title;
            task.Description = requestDto.Description;
            task.Version = Guid.NewGuid();

            try
            {
                await unitOfWork.SaveChanges();
            }
            catch (DbUpdateConcurrencyException)
            {
                return (TaskControllerMS.Update.Conflict, null);
            }
            catch (Exception ex) when (IsDeadlock(ex))
            {
                logger.LogWarning(ex, "Update task {Id} hit a MySQL deadlock (1213); treated as Task.Update.Conflict", id);
                return (TaskControllerMS.Update.Conflict, null);
            }

            var assigneeUserName = await ResolveUserName(task.AssigneeId);
            var reviewerUserName = await ResolveUserName(task.ReviewerId);

            return (string.Empty, BuildDetail(task, assigneeUserName, reviewerUserName, actorUserId, callerPermissions));
        }

        // F04 AC4: writes a PriorityChanged entry recording both values as
        // enum names (T2), unconditionally - there is no "same priority"
        // error code in the contract (unlike Move's SameStatus).
        public async Task<(string ErrorCode, TaskDetailResDto? Task)> UpdatePriority(long id, TaskUpdatePriorityReqDto requestDto, long actorUserId)
        {
            // f12 §4.1: membership first (non-member == missing id, R14),
            // then the project role's permission (403 only for members).
            var access = await projectAccessService.ForTask(id, actorUserId);
            if (access == null)
            {
                return (TaskControllerMS.UpdatePriority.NotFound, null);
            }

            if (!access.Has(Permissions.Tasks.PlanTasks))
            {
                return (ProjectControllerMS.Access.Forbidden, null);
            }

            var callerPermissions = access.Permissions;

            var query = await unitOfWork.GetRepository<TaskItem>().QueryCondition(i => i.Id == id, disableTracking: false);
            var task = query.FirstOrDefault();

            if (task == null)
            {
                return (TaskControllerMS.UpdatePriority.NotFound, null);
            }

            if (task.Version != requestDto.Version)
            {
                return (TaskControllerMS.UpdatePriority.Conflict, null);
            }

            var fromPriority = task.Priority;
            task.Priority = requestDto.Priority;
            task.Version = Guid.NewGuid();

            var history = new TaskHistory
            {
                TaskId = task.Id,
                Event = TaskHistoryEvent.PriorityChanged,
                ActorUserId = actorUserId,
                FromValue = fromPriority.ToString(),
                ToValue = task.Priority.ToString(),
            };
            await unitOfWork.GetRepository<TaskHistory>().Add(history);

            try
            {
                await unitOfWork.SaveChanges();
            }
            catch (DbUpdateConcurrencyException)
            {
                return (TaskControllerMS.UpdatePriority.Conflict, null);
            }
            catch (Exception ex) when (IsDeadlock(ex))
            {
                logger.LogWarning(ex, "Update priority of task {Id} hit a MySQL deadlock (1213); treated as Task.UpdatePriority.Conflict", id);
                return (TaskControllerMS.UpdatePriority.Conflict, null);
            }

            var assigneeUserName = await ResolveUserName(task.AssigneeId);
            var reviewerUserName = await ResolveUserName(task.ReviewerId);

            return (string.Empty, BuildDetail(task, assigneeUserName, reviewerUserName, actorUserId, callerPermissions));
        }

        // F04 AC5: writes a DueDateChanged entry with null represented
        // explicitly on either side. A past date is rejected the same way
        // Create rejects one (T3), unless the due date is being cleared to
        // null. IsOverdue is recomputed in the same commit (TaskOverdueRule).
        public async Task<(string ErrorCode, TaskDetailResDto? Task)> UpdateDueDate(long id, TaskUpdateDueDateReqDto requestDto, long actorUserId)
        {
            // f12 §4.1: membership first (non-member == missing id, R14),
            // then the project role's permission (403 only for members).
            var access = await projectAccessService.ForTask(id, actorUserId);
            if (access == null)
            {
                return (TaskControllerMS.UpdateDueDate.NotFound, null);
            }

            if (!access.Has(Permissions.Tasks.PlanTasks))
            {
                return (ProjectControllerMS.Access.Forbidden, null);
            }

            var callerPermissions = access.Permissions;

            var query = await unitOfWork.GetRepository<TaskItem>().QueryCondition(i => i.Id == id, disableTracking: false);
            var task = query.FirstOrDefault();

            if (task == null)
            {
                return (TaskControllerMS.UpdateDueDate.NotFound, null);
            }

            if (task.Version != requestDto.Version)
            {
                return (TaskControllerMS.UpdateDueDate.Conflict, null);
            }

            // D8: the past-date guard fires only when the due date actually
            // changes - a task whose due date is already in the past is never
            // re-validated just because some other field moved (F05 AC14).
            var today = TodayInZone();
            if (requestDto.DueDate.HasValue && requestDto.DueDate != task.DueDate && requestDto.DueDate.Value < today)
            {
                return (TaskControllerMS.UpdateDueDate.DueDateInPast, null);
            }

            var fromDueDate = task.DueDate?.ToString(DateTimeFormats.Date);
            task.DueDate = requestDto.DueDate;
            task.IsOverdue = TaskOverdueRule.IsOverdue(task.DueDate, task.Status, today);
            task.Version = Guid.NewGuid();

            var history = new TaskHistory
            {
                TaskId = task.Id,
                Event = TaskHistoryEvent.DueDateChanged,
                ActorUserId = actorUserId,
                FromValue = fromDueDate,
                ToValue = task.DueDate?.ToString(DateTimeFormats.Date),
            };
            await unitOfWork.GetRepository<TaskHistory>().Add(history);

            try
            {
                await unitOfWork.SaveChanges();
            }
            catch (DbUpdateConcurrencyException)
            {
                return (TaskControllerMS.UpdateDueDate.Conflict, null);
            }
            catch (Exception ex) when (IsDeadlock(ex))
            {
                logger.LogWarning(ex, "Update due date of task {Id} hit a MySQL deadlock (1213); treated as Task.UpdateDueDate.Conflict", id);
                return (TaskControllerMS.UpdateDueDate.Conflict, null);
            }

            var assigneeUserName = await ResolveUserName(task.AssigneeId);
            var reviewerUserName = await ResolveUserName(task.ReviewerId);

            return (string.Empty, BuildDetail(task, assigneeUserName, reviewerUserName, actorUserId, callerPermissions));
        }

        // F04 AC3: writes an AssigneeChanged entry naming both the old and
        // new assignee (as user ids, T2). F02 D5/T3 validation order:
        // existence -> version -> clearing while AssigneeRequiredWhile
        // (AssigneeRequired) -> target exists (AssigneeNotFound, AC17) ->
        // capacity when OccupiesSlot(task.Status) and target != current
        // assignee (AC9's no-op reassignment skips both the check and the
        // token bump).
        public async Task<(string ErrorCode, TaskDetailResDto? Task, string? ErrorMessage)> Assign(long id, TaskAssignReqDto requestDto, long actorUserId)
        {
            // f12 §4.1: membership first (non-member == missing id, R14),
            // then the project role's permission (403 only for members).
            var access = await projectAccessService.ForTask(id, actorUserId);
            if (access == null)
            {
                return (TaskControllerMS.Assign.NotFound, null, null);
            }

            if (!access.Has(Permissions.Tasks.AssignTasks))
            {
                return (ProjectControllerMS.Access.Forbidden, null, null);
            }

            var callerPermissions = access.Permissions;

            var query = await unitOfWork.GetRepository<TaskItem>().QueryCondition(i => i.Id == id, disableTracking: false);
            var task = query.FirstOrDefault();

            if (task == null)
            {
                return (TaskControllerMS.Assign.NotFound, null, null);
            }

            if (task.Version != requestDto.Version)
            {
                return (TaskControllerMS.Assign.Conflict, null, null);
            }

            // f01-workflow.md Revision R2, D12/A3: assignment is locked
            // while Review or Done, for every role including Admin - checked
            // before the D5-era clearing rule below, which now only ever
            // fires for InProgress. Reopen (Done -> Review) does not call
            // this operation, so it is unaffected (A3's exception).
            if (task.Status == TaskWorkflowStatus.Review || task.Status == TaskWorkflowStatus.Done)
            {
                return (TaskControllerMS.Assign.Locked, null, null);
            }

            // D5, clarified 2026-11-05: the assignee cannot be cleared while
            // the task is InProgress, Review or Done. Review/Done are
            // already refused above, so only InProgress reaches this check.
            if (!requestDto.AssigneeId.HasValue && TaskCapacityRule.AssigneeRequiredWhile(task.Status))
            {
                return (TaskControllerMS.Assign.AssigneeRequired, null, null);
            }

            // Revision R2, D12: AssignTasks (every role) covers taking over
            // (assign to self) and releasing one's own assignment only;
            // assigning or clearing someone else's assignment needs
            // AssignAnyone (Manager/Admin).
            if (!callerPermissions.Contains(Permissions.Tasks.AssignAnyone))
            {
                var assigningToOther = requestDto.AssigneeId.HasValue && requestDto.AssigneeId.Value != actorUserId;
                var clearingSomeoneElses = !requestDto.AssigneeId.HasValue && task.AssigneeId.HasValue && task.AssigneeId.Value != actorUserId;

                if (assigningToOther || clearingSomeoneElses)
                {
                    return (TaskControllerMS.Assign.SelfOnly, null, null);
                }
            }

            User? targetAssignee = null;
            if (requestDto.AssigneeId.HasValue)
            {
                targetAssignee = await unitOfWork.GetRepository<User>().FindById(requestDto.AssigneeId.Value);
                // f08-accounts-profile.md "Tasks held by a deactivated user"
                // (f02 R2 AC17 extension): a deactivated user can no longer
                // be chosen as a new assignment target - existing
                // assignments are left untouched elsewhere.
                if (targetAssignee == null || targetAssignee.DeactivatedAt.HasValue)
                {
                    return (TaskControllerMS.Assign.AssigneeNotFound, null, null);
                }

                // f12 R19 / AC13: a non-member of the task's project gets the
                // same AssigneeNotFound, so it is not an oracle.
                if (!await IsProjectMember(access.ProjectId, targetAssignee.Id))
                {
                    return (TaskControllerMS.Assign.AssigneeNotFound, null, null);
                }
            }

            // D3/AC9: reassigning a task to the user already holding it is a
            // no-op - never refused for capacity, and never bumps the token.
            var isNoOpReassignment = requestDto.AssigneeId.HasValue && task.AssigneeId.HasValue && requestDto.AssigneeId.Value == task.AssigneeId.Value;

            // F02 D7/T1: same tracked-row-before-counting order as Move - see
            // Move's comment above its own capacity block for why the order
            // matters (ADR 0002).
            if (TaskCapacityRule.OccupiesSlot(task.Status) && !isNoOpReassignment)
            {
                // targetAssignee is guaranteed non-null here: OccupiesSlot(status)
                // implies AssigneeRequiredWhile(status) (both in TaskCapacityRule.cs),
                // so a clearing request (no AssigneeId) for this status would
                // already have returned AssigneeRequired above - the only way to
                // reach this branch is with requestDto.AssigneeId set, which is
                // what populated targetAssignee. Same invariant Move's capacity
                // block depends on; if it's ever broken this throws a
                // NullReferenceException instead of a clean error code.
                var activeCount = await CountActiveInProgress(targetAssignee!.Id, task.Id);
                if (activeCount >= _maxInProgressPerAssignee)
                {
                    var message = string.Format(TaskControllerMS.Templates.CapacityReached, PersonNameHelper.Label(targetAssignee.DisplayName, targetAssignee.UserName), _maxInProgressPerAssignee);
                    return (TaskControllerMS.Assign.CapacityReached, null, message);
                }
            }

            // F02 D7/T1 bumps the new holder's token when the task occupies a
            // slot. f12 R19 / §4.5 (Gate D2) bumps it for every new holder,
            // whatever the status: targetAssignee was loaded before the
            // membership read above, and a member removal bumps the same
            // stamp, so a removal committing in between makes this save fail
            // with Task.Assign.Conflict - the retry then gets AssigneeNotFound.
            if (targetAssignee != null && !isNoOpReassignment)
            {
                targetAssignee.ConcurrencyStamp = Guid.NewGuid().ToString();
            }

            var fromAssigneeId = task.AssigneeId;
            task.AssigneeId = requestDto.AssigneeId;
            task.Version = Guid.NewGuid();

            var history = new TaskHistory
            {
                TaskId = task.Id,
                Event = TaskHistoryEvent.AssigneeChanged,
                ActorUserId = actorUserId,
                FromValue = fromAssigneeId?.ToString(),
                ToValue = task.AssigneeId?.ToString(),
            };
            await unitOfWork.GetRepository<TaskHistory>().Add(history);

            // ADR 0009 / f11 R14: Assigned, only on a real change of holder.
            // Reuses targetAssignee (already tracked above for the capacity
            // bump) rather than a second lookup.
            if (requestDto.AssigneeId.HasValue && requestDto.AssigneeId.Value != fromAssigneeId
                && await ShouldNotify(requestDto.AssigneeId.Value, actorUserId, targetAssignee))
            {
                var assignedNotification = new TaskNotification
                {
                    RecipientUserId = requestDto.AssigneeId.Value,
                    TaskId = task.Id,
                    Event = TaskNotificationEvent.Assigned,
                    ActorUserId = actorUserId,
                };
                await unitOfWork.GetRepository<TaskNotification>().Add(assignedNotification);
            }

            try
            {
                await unitOfWork.SaveChanges();
            }
            catch (DbUpdateConcurrencyException)
            {
                return (TaskControllerMS.Assign.Conflict, null, null);
            }
            catch (Exception ex) when (IsDeadlock(ex))
            {
                // Same R13 lock-upgrade deadlock Move hits (f02-capacity.md
                // Technical contract T2): the capacity write's UPDATE Users
                // can interleave with the FK S-lock Tasks.AssigneeId itself
                // takes on the referenced Users row.
                logger.LogWarning(ex, "Assign task {Id} hit a MySQL deadlock (1213); treated as Task.Assign.Conflict", id);
                return (TaskControllerMS.Assign.Conflict, null, null);
            }

            // R5: assignment is locked while Review/Done, so ReviewerId is
            // always null on a task Assign can reach - no lookup needed.
            return (string.Empty, BuildDetail(task, targetAssignee?.UserName, null, actorUserId, callerPermissions), null);
        }

        // ADR 0009 / f11 R1: validation order NotFound -> Conflict ->
        // NotInReview -> AlreadyTaken -> ActorIsAssignee (AC1-AC5, AC13.5-6).
        public async Task<(string ErrorCode, TaskDetailResDto? Task)> TakeReview(long id, TaskTakeReviewReqDto requestDto, long actorUserId)
        {
            // f12 §4.1: membership first (non-member == missing id, R14),
            // then the project role's permission (403 only for members).
            var access = await projectAccessService.ForTask(id, actorUserId);
            if (access == null)
            {
                return (TaskControllerMS.TakeReview.NotFound, null);
            }

            if (!access.Has(Permissions.Tasks.ReviewTasks))
            {
                return (ProjectControllerMS.Access.Forbidden, null);
            }

            var callerPermissions = access.Permissions;

            var query = await unitOfWork.GetRepository<TaskItem>().QueryCondition(i => i.Id == id, disableTracking: false);
            var task = query.FirstOrDefault();

            if (task == null)
            {
                return (TaskControllerMS.TakeReview.NotFound, null);
            }

            if (task.Version != requestDto.Version)
            {
                return (TaskControllerMS.TakeReview.Conflict, null);
            }

            if (task.Status != TaskWorkflowStatus.Review)
            {
                return (TaskControllerMS.TakeReview.NotInReview, null);
            }

            if (task.ReviewerId.HasValue)
            {
                return (TaskControllerMS.TakeReview.AlreadyTaken, null);
            }

            if (task.AssigneeId.HasValue && task.AssigneeId.Value == actorUserId)
            {
                return (TaskControllerMS.TakeReview.ActorIsAssignee, null);
            }

            // f12 R19 / §4.5 (Gate D2): the reviewer must stay a member until
            // this commit. The actor's row is loaded (tracked) before the
            // membership is read again here, and its ConcurrencyStamp is
            // bumped in this commit; a member removal bumps the same stamp, so
            // a removal committing between this read and the write makes the
            // save fail with Task.TakeReview.Conflict - a non-member never
            // ends up as reviewer. (The row is null only if the account was
            // hard-deleted; the history FK then fails the write anyway.)
            var actorRow = await unitOfWork.GetRepository<User>().FindById(actorUserId);
            if (!await IsProjectMember(access.ProjectId, actorUserId))
            {
                return (TaskControllerMS.TakeReview.NotFound, null);
            }

            if (actorRow != null)
            {
                actorRow.ConcurrencyStamp = Guid.NewGuid().ToString();
            }

            task.ReviewerId = actorUserId;
            task.Version = Guid.NewGuid();

            var history = new TaskHistory
            {
                TaskId = task.Id,
                Event = TaskHistoryEvent.ReviewTaken,
                ActorUserId = actorUserId,
                ToValue = actorUserId.ToString(),
            };
            await unitOfWork.GetRepository<TaskHistory>().Add(history);

            // ADR 0009 / f11 R14: ReviewTaken, to the holder.
            if (task.AssigneeId.HasValue && await ShouldNotify(task.AssigneeId.Value, actorUserId))
            {
                var notification = new TaskNotification
                {
                    RecipientUserId = task.AssigneeId.Value,
                    TaskId = task.Id,
                    Event = TaskNotificationEvent.ReviewTaken,
                    ActorUserId = actorUserId,
                };
                await unitOfWork.GetRepository<TaskNotification>().Add(notification);
            }

            try
            {
                // One SaveChanges(): the Version concurrency token on Tasks
                // also guards R1's "ReviewerId == null" read-then-write
                // (AC5: two takers racing the same version, 10 rounds).
                await unitOfWork.SaveChanges();
            }
            catch (DbUpdateConcurrencyException)
            {
                return (TaskControllerMS.TakeReview.Conflict, null);
            }
            catch (Exception ex) when (IsDeadlock(ex))
            {
                logger.LogWarning(ex, "Take review of task {Id} hit a MySQL deadlock (1213); treated as Task.TakeReview.Conflict", id);
                return (TaskControllerMS.TakeReview.Conflict, null);
            }

            var assigneeUserName = await ResolveUserName(task.AssigneeId);
            var reviewerUserName = await ResolveUserName(task.ReviewerId);

            return (string.Empty, BuildDetail(task, assigneeUserName, reviewerUserName, actorUserId, callerPermissions));
        }

        // ADR 0010 / f11 Amendment A1 R1a: validation order NotFound ->
        // Conflict -> NotInReview -> NoReviewer -> NotReviewer ->
        // AlreadyFinished (AC34-AC35).
        public async Task<(string ErrorCode, TaskDetailResDto? Task)> FinishReview(long id, TaskFinishReviewReqDto requestDto, long actorUserId)
        {
            // f12 §4.1: membership first (non-member == missing id, R14),
            // then the project role's permission (403 only for members).
            var access = await projectAccessService.ForTask(id, actorUserId);
            if (access == null)
            {
                return (TaskControllerMS.FinishReview.NotFound, null);
            }

            if (!access.Has(Permissions.Tasks.ReviewTasks))
            {
                return (ProjectControllerMS.Access.Forbidden, null);
            }

            var callerPermissions = access.Permissions;

            var query = await unitOfWork.GetRepository<TaskItem>().QueryCondition(i => i.Id == id, disableTracking: false);
            var task = query.FirstOrDefault();

            if (task == null)
            {
                return (TaskControllerMS.FinishReview.NotFound, null);
            }

            if (task.Version != requestDto.Version)
            {
                return (TaskControllerMS.FinishReview.Conflict, null);
            }

            if (task.Status != TaskWorkflowStatus.Review)
            {
                return (TaskControllerMS.FinishReview.NotInReview, null);
            }

            if (!task.ReviewerId.HasValue)
            {
                return (TaskControllerMS.FinishReview.NoReviewer, null);
            }

            if (task.ReviewerId.Value != actorUserId)
            {
                return (TaskControllerMS.FinishReview.NotReviewer, null);
            }

            if (task.ReviewCompletedAt.HasValue)
            {
                return (TaskControllerMS.FinishReview.AlreadyFinished, null);
            }

            task.ReviewCompletedAt = DateTimeHelper.GetDtOffset();
            task.Version = Guid.NewGuid();

            var history = new TaskHistory
            {
                TaskId = task.Id,
                Event = TaskHistoryEvent.ReviewCompleted,
                ActorUserId = actorUserId,
                ToValue = actorUserId.ToString(),
            };
            await unitOfWork.GetRepository<TaskHistory>().Add(history);

            // ADR 0010 / f11 Amendment A1 R14: ReviewCompleted, to the holder.
            if (task.AssigneeId.HasValue && await ShouldNotify(task.AssigneeId.Value, actorUserId))
            {
                var notification = new TaskNotification
                {
                    RecipientUserId = task.AssigneeId.Value,
                    TaskId = task.Id,
                    Event = TaskNotificationEvent.ReviewCompleted,
                    ActorUserId = actorUserId,
                };
                await unitOfWork.GetRepository<TaskNotification>().Add(notification);
            }

            try
            {
                await unitOfWork.SaveChanges();
            }
            catch (DbUpdateConcurrencyException)
            {
                return (TaskControllerMS.FinishReview.Conflict, null);
            }
            catch (Exception ex) when (IsDeadlock(ex))
            {
                logger.LogWarning(ex, "Finish review of task {Id} hit a MySQL deadlock (1213); treated as Task.FinishReview.Conflict", id);
                return (TaskControllerMS.FinishReview.Conflict, null);
            }

            var assigneeUserName = await ResolveUserName(task.AssigneeId);
            var reviewerUserName = await ResolveUserName(task.ReviewerId);

            return (string.Empty, BuildDetail(task, assigneeUserName, reviewerUserName, actorUserId, callerPermissions));
        }

        // ADR 0010 / f11 Amendment A1 R3: validation order NotFound ->
        // Conflict -> NotInReview -> NoReviewer -> NotPermitted ->
        // AlreadyFinished -> ReasonRequired (AC38). Renamed from
        // ReleaseReview.
        public async Task<(string ErrorCode, TaskDetailResDto? Task)> StepOffReview(long id, TaskStepOffReviewReqDto requestDto, long actorUserId)
        {
            // f12 §4.1: membership first (non-member == missing id, R14),
            // then the project role's permission (403 only for members).
            var access = await projectAccessService.ForTask(id, actorUserId);
            if (access == null)
            {
                return (TaskControllerMS.StepOffReview.NotFound, null);
            }

            if (!access.Has(Permissions.Tasks.ReviewTasks))
            {
                return (ProjectControllerMS.Access.Forbidden, null);
            }

            var callerPermissions = access.Permissions;

            var query = await unitOfWork.GetRepository<TaskItem>().QueryCondition(i => i.Id == id, disableTracking: false);
            var task = query.FirstOrDefault();

            if (task == null)
            {
                return (TaskControllerMS.StepOffReview.NotFound, null);
            }

            if (task.Version != requestDto.Version)
            {
                return (TaskControllerMS.StepOffReview.Conflict, null);
            }

            if (task.Status != TaskWorkflowStatus.Review)
            {
                return (TaskControllerMS.StepOffReview.NotInReview, null);
            }

            if (!task.ReviewerId.HasValue)
            {
                return (TaskControllerMS.StepOffReview.NoReviewer, null);
            }

            var steppingOffOwnReview = task.ReviewerId.Value == actorUserId;
            if (!steppingOffOwnReview && !callerPermissions.Contains(Permissions.Tasks.AssignAnyone))
            {
                return (TaskControllerMS.StepOffReview.NotPermitted, null);
            }

            // ADR 0010 / f11 Amendment A1 decision 3: once a review is
            // finished, the reviewer may no longer step off their own review
            // (use Send back) - a Manager/Admin still may, finished or not
            // (revokes the approval), so this check only fires for the
            // reviewer themselves.
            if (steppingOffOwnReview && task.ReviewCompletedAt.HasValue)
            {
                return (TaskControllerMS.StepOffReview.AlreadyFinished, null);
            }

            if (!steppingOffOwnReview && string.IsNullOrWhiteSpace(requestDto.Reason))
            {
                return (TaskControllerMS.StepOffReview.ReasonRequired, null);
            }

            var oldReviewerId = task.ReviewerId.Value;
            task.ReviewerId = null;
            task.ReviewCompletedAt = null;
            task.Version = Guid.NewGuid();

            var history = new TaskHistory
            {
                TaskId = task.Id,
                Event = TaskHistoryEvent.ReviewSteppedOff,
                ActorUserId = actorUserId,
                FromValue = oldReviewerId.ToString(),
                Reason = requestDto.Reason,
            };
            await unitOfWork.GetRepository<TaskHistory>().Add(history);

            // R3 "No stored notification (Q6)".
            try
            {
                await unitOfWork.SaveChanges();
            }
            catch (DbUpdateConcurrencyException)
            {
                return (TaskControllerMS.StepOffReview.Conflict, null);
            }
            catch (Exception ex) when (IsDeadlock(ex))
            {
                logger.LogWarning(ex, "Step off review of task {Id} hit a MySQL deadlock (1213); treated as Task.StepOffReview.Conflict", id);
                return (TaskControllerMS.StepOffReview.Conflict, null);
            }

            var assigneeUserName = await ResolveUserName(task.AssigneeId);

            // R3: just stepped off, always null here - no lookup needed.
            return (string.Empty, BuildDetail(task, assigneeUserName, null, actorUserId, callerPermissions));
        }

        // F04 AC9/D6: soft delete + a Deleted entry in the same commit, trail
        // untouched. UnitOfWork.SaveChangesSoftDelete resets the tracked
        // entry to Unchanged and flips only IsDeleted (CLAUDE.md "Soft
        // delete"), so Version is NOT bumped here - the token stays in the
        // WHERE clause (IsConcurrencyToken), so the version guard still holds.
        public async Task<string> Delete(long id, Guid version, long actorUserId)
        {
            // f12 §4.1: membership first (non-member == missing id, R14),
            // then the project role's permission (403 only for members).
            var access = await projectAccessService.ForTask(id, actorUserId);
            if (access == null)
            {
                return TaskControllerMS.Delete.NotFound;
            }

            if (!access.Has(Permissions.Tasks.DeleteTasks))
            {
                return ProjectControllerMS.Access.Forbidden;
            }

            var query = await unitOfWork.GetRepository<TaskItem>().QueryCondition(i => i.Id == id, disableTracking: false);
            var task = query.FirstOrDefault();

            if (task == null)
            {
                return TaskControllerMS.Delete.NotFound;
            }

            if (task.Version != version)
            {
                return TaskControllerMS.Delete.Conflict;
            }

            await unitOfWork.GetRepository<TaskItem>().Delete(task);

            var history = new TaskHistory
            {
                TaskId = task.Id,
                Event = TaskHistoryEvent.Deleted,
                ActorUserId = actorUserId,
            };
            await unitOfWork.GetRepository<TaskHistory>().Add(history);

            try
            {
                await unitOfWork.SaveChanges();
            }
            catch (DbUpdateConcurrencyException)
            {
                return TaskControllerMS.Delete.Conflict;
            }
            catch (Exception ex) when (IsDeadlock(ex))
            {
                logger.LogWarning(ex, "Delete task {Id} hit a MySQL deadlock (1213); treated as Task.Delete.Conflict", id);
                return TaskControllerMS.Delete.Conflict;
            }

            return string.Empty;
        }

        // f01-workflow.md T5 endpoint 3: always five columns in lifecycle
        // order, empty ones present with zero totals. F03 Technical contract:
        // active columns use ApplyColumnOrder; Done uses ApplyDoneColumnOrder
        // windowed to DoneColumnPageSize before counting, so TotalItems
        // reports min(count, 20) - the [SIGN-OFF] total, not the true count.
        // f12 §3: one project's board. A missing project and a non-member both
        // get Project.Get.NotFound (R14).
        public async Task<(string ErrorCode, BoardResDto? Board)> GetBoard(long projectId, long actorUserId, TaskSortOrder sort = TaskSortOrder.Priority)
        {
            var access = await projectAccessService.ForProject(projectId, actorUserId);
            if (access == null)
            {
                return (ProjectControllerMS.Get.NotFound, null);
            }

            if (!access.Has(Permissions.Tasks.ViewTasks))
            {
                return (ProjectControllerMS.Access.Forbidden, null);
            }

            var board = new BoardResDto { Sort = sort };

            foreach (var status in BoardColumnOrder)
            {
                var query = await unitOfWork.GetRepository<TaskItem>().QueryCondition(i => i.ProjectId == projectId && i.Status == status);

                int pageSize;
                int totalItems;
                List<TaskItem> pageItems;

                if (status == TaskWorkflowStatus.Done)
                {
                    pageSize = DoneColumnPageSize;

                    // Take(DoneColumnPageSize) is applied before CountAsync so
                    // the same IQueryable produces both the windowed list and
                    // min(count, 20) for TotalItems - one code path for both,
                    // not a true count computed then clamped separately.
                    // f10-read-models-and-sort.md Section 1: Done ignores
                    // `sort` entirely (F03 D4) - ApplyDoneColumnOrder never
                    // takes a sort argument.
                    var windowed = ApplyDoneColumnOrder(query).Take(DoneColumnPageSize);
                    totalItems = await windowed.CountAsync();
                    pageItems = await windowed.ToListAsync();
                }
                else
                {
                    pageSize = BoardColumnPageSize;
                    query = ApplyColumnOrder(query, sort);
                    totalItems = await query.CountAsync();
                    pageItems = await query.Take(BoardColumnPageSize).ToListAsync();
                }

                var items = await BuildSummariesAsync(pageItems, actorUserId, _ => access.Permissions);

                board.Columns.Add(new BoardColumnResDto
                {
                    Status = status,
                    Items = items,
                    TotalItems = totalItems,
                    CurrentCount = items.Count,
                    PageSize = pageSize,
                });
            }

            return (string.Empty, board);
        }

        // f12 §3 GET projects/{projectId}/tasks: the same filters as GET tasks,
        // inside one project. Unlike GET tasks?projectId= (an empty page for a
        // project the caller is not in), a non-member, Admin or a missing id
        // gets Project.Get.NotFound (R14, leak matrix).
        public async Task<(string ErrorCode, Pagination<TaskSummaryResDto>? Page)> GetProjectList(long projectId, TaskWorkflowStatus? status, bool? isOverdue, long? assigneeId, bool? reviewQueue, long? reviewerId, int start, int length, long actorUserId, TaskSortOrder sort = TaskSortOrder.Priority)
        {
            var access = await projectAccessService.ForProject(projectId, actorUserId);
            if (access == null)
            {
                return (ProjectControllerMS.Get.NotFound, null);
            }

            if (!access.Has(Permissions.Tasks.ViewTasks))
            {
                return (ProjectControllerMS.Access.Forbidden, null);
            }

            return (string.Empty, await GetList(status, isOverdue, assigneeId, reviewQueue, reviewerId, projectId, start, length, actorUserId, sort));
        }

        // f12 "Task search (topbar)". Title match is a literal, case-insensitive
        // "contains" (collation); "#123" or all digits also match the task id.
        // Rank: exact id, then title starts-with, then the rest; ties by most
        // recently updated, then id. The query filter keeps soft-deleted rows
        // out and the explicit ProjectId keeps other projects out (R15).
        public async Task<(string ErrorCode, List<TaskSearchItemResDto>? Items)> Search(long projectId, string? q, int? limit, long actorUserId)
        {
            var access = await projectAccessService.ForProject(projectId, actorUserId);
            if (access == null)
            {
                return (ProjectControllerMS.Get.NotFound, null);
            }

            if (!access.Has(Permissions.Tasks.ViewTasks))
            {
                return (ProjectControllerMS.Access.Forbidden, null);
            }

            var term = q?.Trim() ?? string.Empty;
            if (term.Length == 0)
            {
                return (TaskControllerMS.Search.QueryRequired, null);
            }

            if (term.Length > SearchQueryMaxLength)
            {
                return (TaskControllerMS.Search.QueryTooLong, null);
            }

            var take = limit ?? SearchDefaultLimit;
            if (take < 1 || take > SearchMaxLimit)
            {
                return (TaskControllerMS.Search.InvalidLimit, null);
            }

            // "#" alone has no digits: it is a plain title search for "#".
            var digits = term.StartsWith('#') && term.Length > 1 ? term[1..] : term;
            var isId = digits.All(char.IsAsciiDigit);
            var exactId = isId && long.TryParse(digits, out var parsed) ? parsed : -1;
            var titleTerm = isId ? digits : term;

            var query = await unitOfWork.GetRepository<TaskItem>().QueryCondition(i => i.ProjectId == projectId);
            var rows = await query
                .Where(i => i.Id == exactId || i.Title.Contains(titleTerm))
                .OrderBy(i => i.Id == exactId ? 0 : i.Title.StartsWith(titleTerm) ? 1 : 2)
                .ThenByDescending(i => i.UpdatedAt)
                .ThenByDescending(i => i.Id)
                .Take(take)
                .ToListAsync();

            var assigneeIds = rows.Where(t => t.AssigneeId.HasValue).Select(t => t.AssigneeId!.Value).Distinct().ToList();
            var userNames = new Dictionary<long, string?>();
            if (assigneeIds.Count > 0)
            {
                var users = await unitOfWork.GetRepository<User>().QueryCondition(u => assigneeIds.Contains(u.Id));
                userNames = await users.ToDictionaryAsync(u => u.Id, u => u.UserName);
            }

            return (string.Empty, [.. rows.Select(t => new TaskSearchItemResDto
            {
                Id = t.Id,
                Title = t.Title,
                Status = t.Status,
                Priority = t.Priority,
                AssigneeId = t.AssigneeId,
                AssigneeUserName = t.AssigneeId.HasValue ? userNames.GetValueOrDefault(t.AssigneeId.Value) : null,
                DueDate = t.DueDate,
                IsOverdue = t.IsOverdue,
            })]);
        }

        // f01-workflow.md T5 endpoint 4: page 2+ of one column, same ordering
        // rule as the board (ApplyColumnOrder). Done uses the same
        // ApplyDoneColumnOrder window as the board and a fixed page size
        // (DoneColumnPageSize), never the caller-supplied length - there is
        // never more than 20 rows to page through.
        //
        // f12 §3 / §4.4: cross-project - every project the caller belongs to.
        // The membership query filter scopes the rows; each row's actions are
        // computed with the caller's role in that row's project.
        public async Task<Pagination<TaskSummaryResDto>> GetList(TaskWorkflowStatus? status, bool? isOverdue, long? assigneeId, bool? reviewQueue, long? reviewerId, long? projectId, int start, int length, long actorUserId, TaskSortOrder sort = TaskSortOrder.Priority)
        {
            var myProjects = await projectAccessService.ForMyProjects(actorUserId);

            var query = await unitOfWork.GetRepository<TaskItem>().QueryAll();

            if (status.HasValue)
            {
                query = query.Where(i => i.Status == status.Value);
            }

            if (isOverdue.HasValue)
            {
                query = query.Where(i => i.IsOverdue == isOverdue.Value);
            }

            // f10-read-models-and-sort.md Section 2: composes with
            // status/isOverdue/sort, uses IX_Tasks_IsDeleted_AssigneeId_Status.
            if (assigneeId.HasValue)
            {
                query = query.Where(i => i.AssigneeId == assigneeId.Value);
            }

            // ADR 0009 / f11 R15, AC20: the derived "waiting for review" queue.
            // Denied (no ReviewTasks, or a status other than Review was also
            // asked for) collapses to the same empty-page shape as a real
            // empty result, rather than a special early return.
            if (reviewQueue == true)
            {
                var denied = !myProjects.Values.Any(a => a.Has(Permissions.Tasks.ReviewTasks)) || (status.HasValue && status != TaskWorkflowStatus.Review);
                query = denied
                    ? query.Where(i => false)
                    : query.Where(i => i.Status == TaskWorkflowStatus.Review && i.ReviewerId == null && (i.AssigneeId == null || i.AssigneeId != actorUserId));
            }

            // f11 AC21: "Your reviews".
            if (reviewerId.HasValue)
            {
                query = query.Where(i => i.ReviewerId == reviewerId.Value);
            }

            // f12 §3 / AC17: one of the caller's projects. The membership
            // filter already scopes every row, so a project the caller is not
            // in gives the same empty page as an empty project.
            if (projectId.HasValue)
            {
                query = query.Where(i => i.ProjectId == projectId.Value);
            }

            Pagination<TaskItem> page;
            if (status == TaskWorkflowStatus.Done)
            {
                var windowed = ApplyDoneColumnOrder(query).Take(DoneColumnPageSize);
                page = await Pagination<TaskItem>.CreateAsync(windowed, start, DoneColumnPageSize);
            }
            else
            {
                query = ApplyColumnOrder(query, sort);
                page = await Pagination<TaskItem>.CreateAsync(query, start, length);
            }

            var items = await BuildSummariesAsync(page.Items, actorUserId, t => myProjects.TryGetValue(t.ProjectId, out var a) ? a.Permissions : []);

            // f12 §3: GET tasks spans projects, so each row names its project
            // (one lookup for the page, through the membership filter).
            var projectIds = items.Select(i => i.ProjectId).Distinct().ToList();
            if (projectIds.Count > 0)
            {
                var projects = await unitOfWork.GetRepository<Project>().QueryCondition(p => projectIds.Contains(p.Id));
                var projectNames = await projects.ToDictionaryAsync(p => p.Id, p => p.Name);
                foreach (var item in items)
                {
                    item.ProjectName = projectNames.GetValueOrDefault(item.ProjectId);
                }
            }

            return new Pagination<TaskSummaryResDto>
            {
                PageNumber = page.PageNumber,
                PageSize = page.PageSize,
                TotalItems = page.TotalItems,
                TotalPages = page.TotalPages,
                Items = items,
            };
        }

        // f03-sorting.md Technical contract / f10-read-models-and-sort.md
        // Section 1: the active-column ordering rule, shared by GetBoard and
        // GetList so there is exactly one OrderBy per sort value to
        // maintain. Expressed entirely in SQL (no in-memory sort), one
        // switch here - never through QueryHelper.ApplySorting, which isn't
        // meant for a fixed enum and throws on unknown columns.
        private static IQueryable<TaskItem> ApplyColumnOrder(IQueryable<TaskItem> query, TaskSortOrder sort) => sort switch
        {
            // D2 (rank already explicit on the enum) -> "has no due date" asc,
            // so undated sorts after dated (D3 - MySQL sorts NULL first on a
            // plain ascending DueDate) -> DueDate asc -> CreatedAt asc -> Id
            // asc (D3's tie-break, required for stable pagination).
            TaskSortOrder.Priority => query
                .OrderBy(i => i.Priority)
                .ThenBy(i => i.DueDate == null)
                .ThenBy(i => i.DueDate)
                .ThenBy(i => i.CreatedAt)
                .ThenBy(i => i.Id),

            // f10 Section 1: DueDate IS NULL asc, DueDate asc, Priority asc,
            // CreatedAt asc, Id asc.
            TaskSortOrder.DueDate => query
                .OrderBy(i => i.DueDate == null)
                .ThenBy(i => i.DueDate)
                .ThenBy(i => i.Priority)
                .ThenBy(i => i.CreatedAt)
                .ThenBy(i => i.Id),

            // f10 Section 1: CreatedAt desc, Id desc.
            TaskSortOrder.Newest => query
                .OrderByDescending(i => i.CreatedAt)
                .ThenByDescending(i => i.Id),

            _ => throw new ArgumentOutOfRangeException(nameof(sort)),
        };

        // f03-sorting.md D4 / Technical contract: Done's own rule -
        // CompletedAt desc (most recently completed first), Id desc as the
        // tie-break the design calls for (not stated by D4, needed for a
        // deterministic order). Priority and CreatedAt play no part here -
        // never fall back to UpdatedAt (f03-sorting.md Technical notes).
        private static IQueryable<TaskItem> ApplyDoneColumnOrder(IQueryable<TaskItem> query)
        {
            return query
                .OrderByDescending(i => i.CompletedAt)
                .ThenByDescending(i => i.Id);
        }

        // f12: permissionsFor gives the caller's project-role permissions for
        // each task's own project (one project on the board, several on GET
        // tasks).
        private async Task<List<TaskSummaryResDto>> BuildSummariesAsync(List<TaskItem> tasks, long actorUserId, Func<TaskItem, string[]> permissionsFor)
        {
            var assigneeIds = tasks.Where(t => t.AssigneeId.HasValue).Select(t => t.AssigneeId!.Value).Distinct().ToList();
            var userNames = new Dictionary<long, string?>();
            if (assigneeIds.Count > 0)
            {
                var users = await unitOfWork.GetRepository<User>().QueryCondition(u => assigneeIds.Contains(u.Id));
                userNames = await users.ToDictionaryAsync(u => u.Id, u => u.UserName);
            }

            // ADR 0009 / f11 "Read DTOs": same batch-lookup shape as the
            // assignee above - no N+1 for the reviewer name either.
            var reviewerIds = tasks.Where(t => t.ReviewerId.HasValue).Select(t => t.ReviewerId!.Value).Distinct().ToList();
            var reviewerNames = new Dictionary<long, string?>();
            if (reviewerIds.Count > 0)
            {
                var reviewers = await unitOfWork.GetRepository<User>().QueryCondition(u => reviewerIds.Contains(u.Id));
                reviewerNames = await reviewers.ToDictionaryAsync(u => u.Id, u => u.UserName);
            }

            var lastTransitions = await BuildLastTransitionsBatch(tasks);

            return [.. tasks.Select(task => BuildSummary(task, actorUserId, permissionsFor(task), userNames, reviewerNames, lastTransitions))];
        }

        private static TaskSummaryResDto BuildSummary(
            TaskItem task,
            long actorUserId,
            string[] callerPermissions,
            Dictionary<long, string?> userNames,
            Dictionary<long, string?> reviewerNames,
            Dictionary<long, LastTransitionResDto?> lastTransitions)
        {
            return new TaskSummaryResDto
            {
                Id = task.Id,
                ProjectId = task.ProjectId,
                Title = task.Title,
                Status = task.Status,
                Priority = task.Priority,
                AssigneeId = task.AssigneeId,
                AssigneeUserName = task.AssigneeId.HasValue && userNames.TryGetValue(task.AssigneeId.Value, out var name) ? name : null,
                ReviewerId = task.ReviewerId,
                ReviewerUserName = task.ReviewerId.HasValue && reviewerNames.TryGetValue(task.ReviewerId.Value, out var reviewerName) ? reviewerName : null,
                ReviewCompletedAt = task.ReviewCompletedAt,
                CanTakeReview = CanTakeReview(task, actorUserId, callerPermissions),
                CanFinishReview = CanFinishReview(task, actorUserId, callerPermissions),
                CanStepOffReview = CanStepOffReview(task, actorUserId, callerPermissions),
                DueDate = task.DueDate,
                IsOverdue = task.IsOverdue,
                CompletedAt = task.CompletedAt,
                Version = task.Version,
                AllowedTransitions = BuildAllowedTransitions(task, actorUserId, callerPermissions),
                CanTakeOver = CanTakeOver(task, actorUserId, callerPermissions),
                CanAssignOthers = CanAssignOthers(task, callerPermissions),
                LastTransition = lastTransitions.GetValueOrDefault(task.Id),
            };
        }

        // f10-read-models-and-sort.md Section 3: one batched query per page
        // (no N+1), the latest StatusChanged/Reopened entry per task whose
        // ToValue equals that task's current status.
        private async Task<Dictionary<long, LastTransitionResDto?>> BuildLastTransitionsBatch(List<TaskItem> tasks)
        {
            var result = new Dictionary<long, LastTransitionResDto?>();
            if (tasks.Count == 0)
            {
                return result;
            }

            var taskIds = tasks.Select(t => t.Id).ToList();
            var histories = await unitOfWork.GetRepository<TaskHistory>().QueryAll();
            var users = unitOfWork.DbContext.Set<User>().IgnoreQueryFilters().AsNoTracking();

            var candidates = await (
                from h in histories
                where taskIds.Contains(h.TaskId) && (h.Event == TaskHistoryEvent.StatusChanged || h.Event == TaskHistoryEvent.Reopened)
                join u in users on h.ActorUserId equals (long?)u.Id into actorJoin
                from actor in actorJoin.DefaultIfEmpty()
                select new LastTransitionRow
                {
                    TaskId = h.TaskId,
                    FromValue = h.FromValue,
                    ToValue = h.ToValue,
                    CreatedAt = h.CreatedAt,
                    Id = h.Id,
                    ActorUserId = h.ActorUserId,
                    ActorUserName = actor != null ? actor.UserName : null,
                    ActorDisplayName = actor != null ? actor.DisplayName : null,
                }).ToListAsync();

            var byTask = candidates.ToLookup(c => c.TaskId);
            foreach (var task in tasks)
            {
                var currentStatus = task.Status.ToString();
                var match = byTask[task.Id]
                    .Where(c => c.ToValue == currentStatus)
                    .OrderByDescending(c => c.CreatedAt)
                    .ThenByDescending(c => c.Id)
                    .FirstOrDefault();

                result[task.Id] = match == null ? null : new LastTransitionResDto
                {
                    From = match.FromValue,
                    To = match.ToValue,
                    At = match.CreatedAt,
                    Actor = match.ActorUserId.HasValue
                        ? new LastTransitionActorResDto { Id = match.ActorUserId.Value, UserName = match.ActorUserName ?? string.Empty, DisplayName = match.ActorDisplayName }
                        : null,
                };
            }

            return result;
        }

        private async Task<LastTransitionResDto?> BuildLastTransition(TaskItem task)
        {
            var batch = await BuildLastTransitionsBatch([task]);
            return batch.GetValueOrDefault(task.Id);
        }

        // Join projection shape only - not returned past this service.
        private class LastTransitionRow
        {
            public long TaskId { get; set; }

            public string? FromValue { get; set; }

            public string? ToValue { get; set; }

            public DateTimeOffset CreatedAt { get; set; }

            public long Id { get; set; }

            public long? ActorUserId { get; set; }

            public string? ActorUserName { get; set; }

            public string? ActorDisplayName { get; set; }
        }

        private static List<AllowedTransitionResDto> BuildAllowedTransitions(TaskItem task, long actorUserId, string[] callerPermissions)
        {
            return [.. TaskTransitions
                .AllowedFor(task.Status, task.AssigneeId, actorUserId, callerPermissions, task.ReviewerId, task.ReviewCompletedAt.HasValue)
                .Select(result => new AllowedTransitionResDto
                {
                    Status = result.Edge.To.ToString(),
                    Operation = result.Edge.Operation,
                    RequiresReason = result.Edge.RequiresReason,
                    RequiresTakeover = result.RequiresTakeover,
                })];
        }

        // f01-workflow.md Revision R2 wire changes: capacity is deliberately
        // not applied to either flag, matching D10's existing precedent for
        // allowedTransitions (an unassigned Todo task still offers the drop;
        // the picker/capacity check resolves it).
        private static bool CanTakeOver(TaskItem task, long actorUserId, string[] callerPermissions)
        {
            if (task.Status is TaskWorkflowStatus.Review or TaskWorkflowStatus.Done)
            {
                return false;
            }

            if (!callerPermissions.Contains(Permissions.Tasks.AssignTasks))
            {
                return false;
            }

            return !task.AssigneeId.HasValue || task.AssigneeId.Value != actorUserId;
        }

        private static bool CanAssignOthers(TaskItem task, string[] callerPermissions)
        {
            if (task.Status is TaskWorkflowStatus.Review or TaskWorkflowStatus.Done)
            {
                return false;
            }

            return callerPermissions.Contains(Permissions.Tasks.AssignAnyone);
        }

        // ADR 0009 / f11 "Shapes": Review, no reviewer yet, caller isn't the
        // holder, caller holds ReviewTasks (AC14/AC20).
        private static bool CanTakeReview(TaskItem task, long actorUserId, string[] callerPermissions)
        {
            if (task.Status != TaskWorkflowStatus.Review || task.ReviewerId.HasValue)
            {
                return false;
            }

            if (task.AssigneeId.HasValue && task.AssigneeId.Value == actorUserId)
            {
                return false;
            }

            return callerPermissions.Contains(Permissions.Tasks.ReviewTasks);
        }

        // ADR 0010 / f11 Amendment A1 "Shapes": Review, caller is the
        // reviewer, not finished yet, caller holds ReviewTasks.
        private static bool CanFinishReview(TaskItem task, long actorUserId, string[] callerPermissions)
        {
            if (task.Status != TaskWorkflowStatus.Review || task.ReviewerId != actorUserId || task.ReviewCompletedAt.HasValue)
            {
                return false;
            }

            return callerPermissions.Contains(Permissions.Tasks.ReviewTasks);
        }

        // ADR 0010 / f11 Amendment A1 "Shapes": Review, reviewer set, and
        // either (caller is that reviewer and not finished) or (caller is
        // someone else with AssignAnyone - may step a reviewer off even a
        // finished review, decision 3). Renamed from CanReleaseReview.
        private static bool CanStepOffReview(TaskItem task, long actorUserId, string[] callerPermissions)
        {
            if (task.Status != TaskWorkflowStatus.Review || !task.ReviewerId.HasValue)
            {
                return false;
            }

            if (task.ReviewerId.Value == actorUserId)
            {
                return !task.ReviewCompletedAt.HasValue;
            }

            return callerPermissions.Contains(Permissions.Tasks.AssignAnyone);
        }

        // ADR 0009 / f11 R14: shared by every write path that raises a
        // stored notification (Create/Assign/Reopen/TakeReview). Never the
        // actor; never a soft-deleted (FindById already applies Users' own
        // query filter, so it simply returns null) or deactivated recipient.
        private async Task<bool> ShouldNotify(long recipientUserId, long actorUserId, User? alreadyLoadedRecipient = null)
        {
            if (recipientUserId == actorUserId)
            {
                return false;
            }

            var recipient = alreadyLoadedRecipient ?? await unitOfWork.GetRepository<User>().FindById(recipientUserId);

            return recipient != null && !recipient.DeactivatedAt.HasValue;
        }

        private async Task<string?> ResolveUserName(long? userId)
        {
            if (!userId.HasValue)
            {
                return null;
            }

            var user = await unitOfWork.GetRepository<User>().FindById(userId.Value);
            return user?.UserName;
        }

        // f01-workflow.md T2, ROADMAP R13: retry the MySQL 1213 lock-upgrade
        // deadlock the same way on every write path below.
        private static bool IsDeadlock(Exception ex)
        {
            for (var current = ex; current != null; current = current.InnerException)
            {
                if (current is MySqlException { ErrorCode: MySqlErrorCode.LockDeadlock })
                {
                    return true;
                }
            }

            return false;
        }

        private DateOnly TodayInZone()
        {
            return DateTimeHelper.GetDtOffset().ToDateInZone(_timeZone);
        }

        private static TaskDetailResDto BuildDetail(TaskItem task, string? assigneeUserName, string? reviewerUserName, long actorUserId, string[] callerPermissions)
        {
            return new TaskDetailResDto
            {
                Id = task.Id,
                ProjectId = task.ProjectId,
                Title = task.Title,
                Description = task.Description,
                Status = task.Status,
                Priority = task.Priority,
                AssigneeId = task.AssigneeId,
                AssigneeUserName = assigneeUserName,
                ReviewerId = task.ReviewerId,
                ReviewerUserName = reviewerUserName,
                ReviewCompletedAt = task.ReviewCompletedAt,
                CanTakeReview = CanTakeReview(task, actorUserId, callerPermissions),
                CanFinishReview = CanFinishReview(task, actorUserId, callerPermissions),
                CanStepOffReview = CanStepOffReview(task, actorUserId, callerPermissions),
                DueDate = task.DueDate,
                IsOverdue = task.IsOverdue,
                CompletedAt = task.CompletedAt,
                Version = task.Version,
                AllowedTransitions = BuildAllowedTransitions(task, actorUserId, callerPermissions),
                CanTakeOver = CanTakeOver(task, actorUserId, callerPermissions),
                CanAssignOthers = CanAssignOthers(task, callerPermissions),
                CreatedAt = task.CreatedAt,
                CreatedBy = task.CreatedBy,
                UpdatedAt = task.UpdatedAt,
            };
        }
    }
}
