using TaskFlow.BusinessLogic.Dtos.Base;
using TaskFlow.BusinessLogic.Dtos.TimeEntries;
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
    public interface ITimeEntryService
    {
        Task<(string ErrorCode, Pagination<TimeEntryResDto>? Page)> GetList(long taskId, long actorUserId, int start, int length);

        Task<(string ErrorCode, TimeSummaryResDto? Summary)> GetSummary(long taskId, long actorUserId);

        // f11 R8-R10: validation order TaskNotFound -> StatusNotAllowed ->
        // NotHolder/NotReviewer -> FutureDate -> TooOld -> BeforeTaskCreated
        // -> DailyLimitExceeded.
        Task<(string ErrorCode, TimeEntryResDto? Entry)> Create(long taskId, TimeEntryCreateReqDto requestDto, long actorUserId);

        // f11 R11: validation order NotFound -> Conflict -> NotOwner ->
        // EditWindowClosed -> FutureDate -> TooOld -> BeforeTaskCreated ->
        // DailyLimitExceeded.
        Task<(string ErrorCode, TimeEntryResDto? Entry)> Update(long taskId, long id, TimeEntryUpdateReqDto requestDto, long actorUserId);

        // f11 R11: validation order NotFound -> Conflict -> NotOwner ->
        // EditWindowClosed.
        Task<string> Delete(long taskId, long id, Guid version, long actorUserId);
    }

    public class TimeEntryService(
        IConfiguration configuration,
        IUnitOfWork unitOfWork,
        IProjectAccessService projectAccessService,
        ILogger<TimeEntryService> logger) : ITimeEntryService
    {
        private readonly string _timeZone = configuration.GetSection(ConfigKeys.Workflow.TimeZone).Get<string>()!;

        // f11 R13: list/summary ordering and name resolution share this batch
        // shape - no N+1 for the owner's display name.
        public async Task<(string ErrorCode, Pagination<TimeEntryResDto>? Page)> GetList(long taskId, long actorUserId, int start, int length)
        {
            // f12 §4.1: the task's project first; a non-member gets the same
            // NotFound as a missing task (R14).
            var access = await projectAccessService.ForTask(taskId, actorUserId);
            if (access == null)
            {
                return (TimeEntryControllerMS.GetList.TaskNotFound, null);
            }

            if (!access.Has(Permissions.Tasks.ViewTasks))
            {
                return (ProjectControllerMS.Access.Forbidden, null);
            }

            var taskExists = await unitOfWork.GetRepository<TaskItem>().Any(i => i.Id == taskId);
            if (!taskExists)
            {
                return (TimeEntryControllerMS.GetList.TaskNotFound, null);
            }

            var entries = await unitOfWork.GetRepository<TimeEntry>().QueryCondition(e => e.TaskId == taskId);

            // f11 Endpoints 5: ordered workedOn desc, createdAt desc, id desc.
            var query = entries
                .OrderByDescending(e => e.WorkedOn)
                .ThenByDescending(e => e.CreatedAt)
                .ThenByDescending(e => e.Id);

            var page = await Pagination<TimeEntry>.CreateAsync(query, start, length);
            var items = await BuildDtos(page.Items, actorUserId);

            return (string.Empty, new Pagination<TimeEntryResDto>
            {
                PageNumber = page.PageNumber,
                PageSize = page.PageSize,
                TotalItems = page.TotalItems,
                TotalPages = page.TotalPages,
                Items = items,
            });
        }

        public async Task<(string ErrorCode, TimeSummaryResDto? Summary)> GetSummary(long taskId, long actorUserId)
        {
            // f12 §4.1: the task's project first; a non-member gets the same
            // NotFound as a missing task (R14).
            var access = await projectAccessService.ForTask(taskId, actorUserId);
            if (access == null)
            {
                return (TimeEntryControllerMS.GetSummary.TaskNotFound, null);
            }

            if (!access.Has(Permissions.Tasks.ViewTasks))
            {
                return (ProjectControllerMS.Access.Forbidden, null);
            }

            var taskQuery = await unitOfWork.GetRepository<TaskItem>().QueryCondition(i => i.Id == taskId);
            var task = taskQuery.FirstOrDefault();

            if (task == null)
            {
                return (TimeEntryControllerMS.GetSummary.TaskNotFound, null);
            }

            var entries = await unitOfWork.GetRepository<TimeEntry>().QueryCondition(e => e.TaskId == taskId);
            var rows = await entries.ToListAsync();

            var workMinutes = rows.Where(e => e.Kind == TimeEntryKind.Work).Sum(e => e.Minutes);
            var reviewMinutes = rows.Where(e => e.Kind == TimeEntryKind.Review).Sum(e => e.Minutes);

            var userIds = rows.Select(e => e.UserId).Distinct().ToList();
            var userRefs = await LoadUserRefs(userIds);

            // f11 "Shapes": byUser ordered displayName ?? userName, then id -
            // ReportService's own looser "??" convention (PersonNameHelper's
            // blank-treated-as-absent rule is not used here, same as Reports).
            var byUser = rows
                .GroupBy(e => e.UserId)
                .Select(g => BuildUserTotals(g.Key, g, userRefs))
                .OrderBy(u => u.User.DisplayName ?? u.User.UserName)
                .ThenBy(u => u.User.Id)
                .ToList();

            var (holders, reviewers) = await GetEligibility(taskId, task);

            return (string.Empty, new TimeSummaryResDto
            {
                TaskId = taskId,
                WorkMinutes = workMinutes,
                ReviewMinutes = reviewMinutes,
                TotalMinutes = workMinutes + reviewMinutes,
                ByUser = byUser,
                CanLogWork = holders.Contains(actorUserId) && task.Status != TaskWorkflowStatus.Backlog,
                CanLogReview = reviewers.Contains(actorUserId),
                Today = TodayInZone(),
                Limits = BuildLimits(),
            });
        }

        public async Task<(string ErrorCode, TimeEntryResDto? Entry)> Create(long taskId, TimeEntryCreateReqDto requestDto, long actorUserId)
        {
            // f12 §4.1: the task's project first; a non-member gets the same
            // NotFound as a missing task (R14).
            var access = await projectAccessService.ForTask(taskId, actorUserId);
            if (access == null)
            {
                return (TimeEntryControllerMS.Create.TaskNotFound, null);
            }

            if (!access.Has(Permissions.Tasks.ViewTasks))
            {
                return (ProjectControllerMS.Access.Forbidden, null);
            }

            var taskQuery = await unitOfWork.GetRepository<TaskItem>().QueryCondition(i => i.Id == taskId);
            var task = taskQuery.FirstOrDefault();

            if (task == null)
            {
                return (TimeEntryControllerMS.Create.TaskNotFound, null);
            }

            var kind = requestDto.Kind!.Value;
            var minutes = requestDto.Minutes!.Value;
            var workedOn = requestDto.WorkedOn!.Value;

            if (kind == TimeEntryKind.Work && task.Status == TaskWorkflowStatus.Backlog)
            {
                return (TimeEntryControllerMS.Create.StatusNotAllowed, null);
            }

            var (holders, reviewers) = await GetEligibility(taskId, task);

            if (kind == TimeEntryKind.Work && !holders.Contains(actorUserId))
            {
                return (TimeEntryControllerMS.Create.NotHolder, null);
            }

            if (kind == TimeEntryKind.Review && !reviewers.Contains(actorUserId))
            {
                return (TimeEntryControllerMS.Create.NotReviewer, null);
            }

            var today = TodayInZone();
            if (workedOn > today)
            {
                return (TimeEntryControllerMS.Create.FutureDate, null);
            }

            if (workedOn < today.AddDays(-TimeEntryRules.MaxBackdateDays))
            {
                return (TimeEntryControllerMS.Create.TooOld, null);
            }

            var taskCreatedLocalDate = task.CreatedAt.ToDateInZone(_timeZone);
            if (workedOn < taskCreatedLocalDate)
            {
                return (TimeEntryControllerMS.Create.BeforeTaskCreated, null);
            }

            // The entry's TaskHistory row needs the identity-generated entry
            // id, so this is the multi-aggregate-write case (dotnet-patterns.md
            // Recipe 8, precedent TaskService.Create): everything read and
            // written lives inside the retried block; concurrency/deadlock are
            // caught outside the execution strategy, never inside it.
            //
            // R10: the owner's own row must be LOADED before the daily-cap sum
            // is read, so the ConcurrencyStamp's original value (what EF uses
            // in the save's WHERE clause) is captured before the vulnerable
            // read -- otherwise a concurrent writer could commit between our
            // read and our save without ever being caught by the lock. Same
            // technique as F02's capacity guard, applied to the read-then-write
            // on the cap, and ordered correctly this time.
            TimeEntry entry;
            try
            {
                var strategy = unitOfWork.DbContext.Database.CreateExecutionStrategy();
                var (errorCode, created) = await strategy.ExecuteAsync((Kind: kind, Minutes: minutes, WorkedOn: workedOn, Note: requestDto.Note), async (_, state, _) =>
                {
                    unitOfWork.DbContext.ChangeTracker.Clear();

                    var owner = await unitOfWork.GetRepository<User>().FindById(actorUserId);

                    var existingMinutes = await SumMinutesForDay(actorUserId, state.WorkedOn, excludeEntryId: null);
                    if (existingMinutes + state.Minutes > TimeEntryRules.MaxMinutesPerDay)
                    {
                        return (TimeEntryControllerMS.Create.DailyLimitExceeded, (TimeEntry?)null);
                    }

                    owner!.ConcurrencyStamp = Guid.NewGuid().ToString();

                    var newEntry = new TimeEntry
                    {
                        TaskId = taskId,
                        UserId = actorUserId,
                        Kind = state.Kind,
                        Minutes = state.Minutes,
                        WorkedOn = state.WorkedOn,
                        Note = state.Note,
                        Version = Guid.NewGuid(),
                    };

                    await using var transaction = await unitOfWork.DbContext.Database.BeginTransactionAsync();

                    await unitOfWork.GetRepository<TimeEntry>().Add(newEntry);
                    await unitOfWork.SaveChanges();

                    var history = new TaskHistory
                    {
                        TaskId = taskId,
                        Event = TaskHistoryEvent.TimeLogged,
                        ActorUserId = actorUserId,
                        ToValue = BuildEntryValue(newEntry),
                        Reason = newEntry.Note,
                    };
                    await unitOfWork.GetRepository<TaskHistory>().Add(history);
                    await unitOfWork.SaveChanges();

                    await transaction.CommitAsync();

                    return (string.Empty, (TimeEntry?)newEntry);
                }, verifySucceeded: null, cancellationToken: default);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    return (errorCode, null);
                }

                entry = created!;
            }
            catch (DbUpdateConcurrencyException)
            {
                return (TimeEntryControllerMS.Create.Conflict, null);
            }
            catch (Exception ex) when (IsDeadlock(ex))
            {
                logger.LogWarning(ex, "Create time entry for task {TaskId} hit a MySQL deadlock (1213); treated as TimeEntry.Create.Conflict", taskId);
                return (TimeEntryControllerMS.Create.Conflict, null);
            }

            return (string.Empty, await BuildDto(entry, actorUserId));
        }

        public async Task<(string ErrorCode, TimeEntryResDto? Entry)> Update(long taskId, long id, TimeEntryUpdateReqDto requestDto, long actorUserId)
        {
            // f12 §4.1: the task's project first; a non-member gets the same
            // NotFound as a missing task (R14).
            var access = await projectAccessService.ForTask(taskId, actorUserId);
            if (access == null)
            {
                return (TimeEntryControllerMS.Update.NotFound, null);
            }

            if (!access.Has(Permissions.Tasks.ViewTasks))
            {
                return (ProjectControllerMS.Access.Forbidden, null);
            }

            var entryQuery = await unitOfWork.GetRepository<TimeEntry>().QueryCondition(e => e.Id == id, disableTracking: false);
            var entry = entryQuery.FirstOrDefault();

            if (entry == null || entry.TaskId != taskId)
            {
                return (TimeEntryControllerMS.Update.NotFound, null);
            }

            var taskQuery = await unitOfWork.GetRepository<TaskItem>().QueryCondition(i => i.Id == taskId);
            var task = taskQuery.FirstOrDefault();
            if (task == null)
            {
                return (TimeEntryControllerMS.Update.NotFound, null);
            }

            if (entry.Version != requestDto.Version)
            {
                return (TimeEntryControllerMS.Update.Conflict, null);
            }

            if (entry.UserId != actorUserId)
            {
                return (TimeEntryControllerMS.Update.NotOwner, null);
            }

            if (DateTimeHelper.GetDtOffset() >= entry.CreatedAt.AddDays(TimeEntryRules.EditWindowDays))
            {
                return (TimeEntryControllerMS.Update.EditWindowClosed, null);
            }

            var minutes = requestDto.Minutes!.Value;
            var workedOn = requestDto.WorkedOn!.Value;

            var today = TodayInZone();
            if (workedOn > today)
            {
                return (TimeEntryControllerMS.Update.FutureDate, null);
            }

            if (workedOn < today.AddDays(-TimeEntryRules.MaxBackdateDays))
            {
                return (TimeEntryControllerMS.Update.TooOld, null);
            }

            var taskCreatedLocalDate = task.CreatedAt.ToDateInZone(_timeZone);
            if (workedOn < taskCreatedLocalDate)
            {
                return (TimeEntryControllerMS.Update.BeforeTaskCreated, null);
            }

            // R10: same as Create -- the owner's own row must be LOADED
            // (capturing the ConcurrencyStamp's original value) before the
            // daily-cap sum is read, so a concurrent writer's commit between
            // our read and our save is caught by the optimistic lock.
            var owner = await unitOfWork.GetRepository<User>().FindById(entry.UserId);

            var existingMinutes = await SumMinutesForDay(entry.UserId, workedOn, excludeEntryId: entry.Id);
            if (existingMinutes + minutes > TimeEntryRules.MaxMinutesPerDay)
            {
                return (TimeEntryControllerMS.Update.DailyLimitExceeded, null);
            }

            var oldValue = BuildEntryValue(entry);

            entry.Minutes = minutes;
            entry.WorkedOn = workedOn;
            entry.Note = requestDto.Note;
            entry.Version = Guid.NewGuid();

            var newValue = BuildEntryValue(entry);

            owner!.ConcurrencyStamp = Guid.NewGuid().ToString();

            var history = new TaskHistory
            {
                TaskId = taskId,
                Event = TaskHistoryEvent.TimeEntryEdited,
                ActorUserId = actorUserId,
                FromValue = oldValue,
                ToValue = newValue,
                Reason = entry.Note,
            };
            await unitOfWork.GetRepository<TaskHistory>().Add(history);

            try
            {
                await unitOfWork.SaveChanges();
            }
            catch (DbUpdateConcurrencyException)
            {
                return (TimeEntryControllerMS.Update.Conflict, null);
            }
            catch (Exception ex) when (IsDeadlock(ex))
            {
                logger.LogWarning(ex, "Update time entry {Id} hit a MySQL deadlock (1213); treated as TimeEntry.Update.Conflict", id);
                return (TimeEntryControllerMS.Update.Conflict, null);
            }

            return (string.Empty, await BuildDto(entry, actorUserId));
        }

        public async Task<string> Delete(long taskId, long id, Guid version, long actorUserId)
        {
            // f12 §4.1: the task's project first; a non-member gets the same
            // NotFound as a missing task (R14).
            var access = await projectAccessService.ForTask(taskId, actorUserId);
            if (access == null)
            {
                return TimeEntryControllerMS.Delete.NotFound;
            }

            if (!access.Has(Permissions.Tasks.ViewTasks))
            {
                return ProjectControllerMS.Access.Forbidden;
            }

            var entryQuery = await unitOfWork.GetRepository<TimeEntry>().QueryCondition(e => e.Id == id, disableTracking: false);
            var entry = entryQuery.FirstOrDefault();

            if (entry == null || entry.TaskId != taskId)
            {
                return TimeEntryControllerMS.Delete.NotFound;
            }

            var taskExists = await unitOfWork.GetRepository<TaskItem>().Any(i => i.Id == taskId);
            if (!taskExists)
            {
                return TimeEntryControllerMS.Delete.NotFound;
            }

            if (entry.Version != version)
            {
                return TimeEntryControllerMS.Delete.Conflict;
            }

            if (entry.UserId != actorUserId)
            {
                return TimeEntryControllerMS.Delete.NotOwner;
            }

            if (DateTimeHelper.GetDtOffset() >= entry.CreatedAt.AddDays(TimeEntryRules.EditWindowDays))
            {
                return TimeEntryControllerMS.Delete.EditWindowClosed;
            }

            var oldValue = BuildEntryValue(entry);

            var history = new TaskHistory
            {
                TaskId = taskId,
                Event = TaskHistoryEvent.TimeEntryDeleted,
                ActorUserId = actorUserId,
                FromValue = oldValue,
            };
            await unitOfWork.GetRepository<TaskHistory>().Add(history);

            // UnitOfWork.SaveChangesSoftDelete turns this Remove into
            // IsDeleted = true (CLAUDE.md "Soft delete") - Version is not
            // bumped, the token stays usable in the WHERE clause.
            await unitOfWork.GetRepository<TimeEntry>().Delete(entry);

            try
            {
                await unitOfWork.SaveChanges();
            }
            catch (DbUpdateConcurrencyException)
            {
                return TimeEntryControllerMS.Delete.Conflict;
            }
            catch (Exception ex) when (IsDeadlock(ex))
            {
                logger.LogWarning(ex, "Delete time entry {Id} hit a MySQL deadlock (1213); treated as TimeEntry.Delete.Conflict", id);
                return TimeEntryControllerMS.Delete.Conflict;
            }

            return string.Empty;
        }

        // R9: task-scoped, holders/reviewers computed from the current
        // pointer plus the task's own AssigneeChanged/ReviewTaken trail -
        // "ever holder"/"ever reviewer", never just the current one.
        private async Task<(HashSet<long> Holders, HashSet<long> Reviewers)> GetEligibility(long taskId, TaskItem task)
        {
            var holders = new HashSet<long>();
            if (task.AssigneeId.HasValue)
            {
                holders.Add(task.AssigneeId.Value);
            }

            var reviewers = new HashSet<long>();
            if (task.ReviewerId.HasValue)
            {
                reviewers.Add(task.ReviewerId.Value);
            }

            var histories = await unitOfWork.GetRepository<TaskHistory>().QueryCondition(
                h => h.TaskId == taskId && (h.Event == TaskHistoryEvent.AssigneeChanged || h.Event == TaskHistoryEvent.ReviewTaken));
            var rows = await histories.ToListAsync();

            foreach (var row in rows)
            {
                if (row.Event == TaskHistoryEvent.AssigneeChanged)
                {
                    if (long.TryParse(row.FromValue, out var fromId))
                    {
                        holders.Add(fromId);
                    }

                    if (long.TryParse(row.ToValue, out var toId))
                    {
                        holders.Add(toId);
                    }
                }
                else if (long.TryParse(row.ToValue, out var reviewerId))
                {
                    reviewers.Add(reviewerId);
                }
            }

            return (holders, reviewers);
        }

        // R10: the sum excludes the edited row on update (the brief's "excl-
        // uding the edited row"); a create has no row to exclude.
        //
        // IgnoreQueryFilters allow-list entry (f12 R21 / ADR 0011 §7): the F11
        // daily cap is global per person, across every project, including ones
        // the caller cannot see. The filter is dropped to sum them; !IsDeleted
        // is re-applied by hand (same rows as before F12), and only a number
        // leaves this method (Q4).
        private async Task<int> SumMinutesForDay(long userId, DateOnly workedOn, long? excludeEntryId)
        {
            var query = unitOfWork.DbContext.Set<TimeEntry>()
                .IgnoreQueryFilters()
                .Where(e => !e.IsDeleted && e.UserId == userId && e.WorkedOn == workedOn);

            if (excludeEntryId.HasValue)
            {
                query = query.Where(e => e.Id != excludeEntryId.Value);
            }

            return await query.SumAsync(e => (int?)e.Minutes) ?? 0;
        }

        private async Task<TimeEntryResDto> BuildDto(TimeEntry entry, long actorUserId)
        {
            var dtos = await BuildDtos([entry], actorUserId);
            return dtos[0];
        }

        private async Task<List<TimeEntryResDto>> BuildDtos(List<TimeEntry> entries, long actorUserId)
        {
            var userIds = entries.Select(e => e.UserId).Distinct().ToList();
            var userRefs = await LoadUserRefs(userIds);
            var now = DateTimeHelper.GetDtOffset();

            return [.. entries.Select(entry => new TimeEntryResDto
            {
                Id = entry.Id,
                TaskId = entry.TaskId,
                Kind = entry.Kind,
                Minutes = entry.Minutes,
                WorkedOn = entry.WorkedOn,
                Note = entry.Note,
                User = userRefs.TryGetValue(entry.UserId, out var user) ? user : UnknownUser(entry.UserId),
                CreatedAt = entry.CreatedAt,
                UpdatedAt = entry.UpdatedAt,
                Version = entry.Version,
                CanEdit = CanEditOrDelete(entry, actorUserId, now),
                CanDelete = CanEditOrDelete(entry, actorUserId, now),
            })];
        }

        private static TimeSummaryUserResDto BuildUserTotals(long userId, IEnumerable<TimeEntry> entries, Dictionary<long, TimeEntryUserResDto> userRefs)
        {
            var rows = entries.ToList();

            return new TimeSummaryUserResDto
            {
                User = userRefs.TryGetValue(userId, out var user) ? user : UnknownUser(userId),
                WorkMinutes = rows.Where(e => e.Kind == TimeEntryKind.Work).Sum(e => e.Minutes),
                ReviewMinutes = rows.Where(e => e.Kind == TimeEntryKind.Review).Sum(e => e.Minutes),
            };
        }

        private static TimeEntryUserResDto UnknownUser(long userId)
        {
            return new TimeEntryUserResDto { Id = userId, UserName = string.Empty, IsActive = false };
        }

        private static bool CanEditOrDelete(TimeEntry entry, long actorUserId, DateTimeOffset now)
        {
            return entry.UserId == actorUserId && now < entry.CreatedAt.AddDays(TimeEntryRules.EditWindowDays);
        }

        // R13: names resolved with IgnoreQueryFilters - a deactivated or
        // soft-deleted owner's entries stay listed and counted, isActive
        // reflects both states.
        private async Task<Dictionary<long, TimeEntryUserResDto>> LoadUserRefs(List<long> userIds)
        {
            if (userIds.Count == 0)
            {
                return new Dictionary<long, TimeEntryUserResDto>();
            }

            var users = await unitOfWork.DbContext.Set<User>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(u => userIds.Contains(u.Id))
                .Select(u => new { u.Id, u.UserName, u.DisplayName, u.IsDeleted, u.DeactivatedAt })
                .ToListAsync();

            return users.ToDictionary(u => u.Id, u => new TimeEntryUserResDto
            {
                Id = u.Id,
                UserName = u.UserName ?? string.Empty,
                DisplayName = u.DisplayName,
                IsActive = !u.IsDeleted && !u.DeactivatedAt.HasValue,
            });
        }

        private static TimeEntryLimitsResDto BuildLimits()
        {
            return new TimeEntryLimitsResDto
            {
                MinMinutesPerEntry = TimeEntryRules.MinMinutesPerEntry,
                MaxMinutesPerEntry = TimeEntryRules.MaxMinutesPerEntry,
                MaxMinutesPerDay = TimeEntryRules.MaxMinutesPerDay,
                MaxBackdateDays = TimeEntryRules.MaxBackdateDays,
                EditWindowDays = TimeEntryRules.EditWindowDays,
                NoteMaxLength = TimeEntryRules.NoteMaxLength,
            };
        }

        // R12: "{entryId}|{userId}|{kind}|{minutes}|{workedOn:yyyy-MM-dd}" -
        // TaskHistoryMessages parses this same shape back out on read.
        private static string BuildEntryValue(TimeEntry entry)
        {
            return $"{entry.Id}|{entry.UserId}|{(int)entry.Kind}|{entry.Minutes}|{entry.WorkedOn:yyyy-MM-dd}";
        }

        // f01-workflow.md T2, ROADMAP R13: same MySQL 1213 retry-detection as
        // TaskService.IsDeadlock - not extracted to a shared helper: this is
        // only the second use, and doing so would add a MySqlConnector
        // reference to a shared location for ten lines of code.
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
    }
}
