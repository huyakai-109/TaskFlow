using TaskFlow.BusinessLogic.Dtos.Base;
using TaskFlow.BusinessLogic.Dtos.TaskHistories;
using TaskFlow.Common.Constants;
using TaskFlow.Common.Constants.Messages;
using TaskFlow.Common.Enums;
using TaskFlow.Common.Helpers;
using TaskFlow.DataAccess.Entities;
using TaskFlow.Repositories.UoW;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace TaskFlow.BusinessLogic.Services
{
    public interface ITaskHistoryService
    {
        Task<(string ErrorCode, Pagination<TaskHistoryResDto>? Page)> GetList(long taskId, long actorUserId, int start, int length);
    }

    public class TaskHistoryService(IConfiguration configuration, IUnitOfWork unitOfWork, IProjectAccessService projectAccessService) : ITaskHistoryService
    {
        private readonly string _timeZone = configuration.GetSection(ConfigKeys.Workflow.TimeZone).Get<string>()!;

        // f04-audit.md T3: oldest first, ORDER BY CreatedAt, Id (AC18's
        // deterministic tie-break). A soft-deleted task's trail still reads
        // (AC20) and a genuinely missing id still fails (AC19). f12 §4.2: the
        // existence check is ForTask(includeDeleted: true), which also
        // requires membership of the task's project - a non-member gets the
        // same TaskNotFound as a missing id (R14). The actor join still uses
        // IgnoreQueryFilters() on Users so an entry by a since-deleted user
        // resolves a name; that goes through IUnitOfWork.DbContext directly
        // because no repository method exposes IgnoreQueryFilters.
        public async Task<(string ErrorCode, Pagination<TaskHistoryResDto>? Page)> GetList(long taskId, long actorUserId, int start, int length)
        {
            var access = await projectAccessService.ForTask(taskId, actorUserId, includeDeleted: true);
            if (access == null)
            {
                return (TaskHistoryControllerMS.GetList.TaskNotFound, null);
            }

            if (!access.Has(Permissions.Tasks.ViewTasks))
            {
                return (ProjectControllerMS.Access.Forbidden, null);
            }

            var histories = await unitOfWork.GetRepository<TaskHistory>().QueryAll();

            var query =
                from h in histories
                where h.TaskId == taskId
                orderby h.CreatedAt, h.Id
                select h;

            var page = await Pagination<TaskHistory>.CreateAsync(query, start, length);

            // ADR 0010 / f11 Amendment A1 "Names" (Issue 2 + Issue 3): one
            // batched Users lookup covering the actor ids plus every id
            // parsed from AssigneeChanged From/To, ReviewTaken To,
            // ReviewCompleted To, and ReviewSteppedOff From - no per-row
            // query, resolved as PersonNameHelper.Label (DisplayName trimmed
            // non-blank, else UserName), in memory (not relying on SQL
            // translation of IsNullOrWhiteSpace).
            var ids = new List<long>();
            foreach (var row in page.Items)
            {
                if (row.ActorUserId.HasValue)
                {
                    ids.Add(row.ActorUserId.Value);
                }

                switch (row.Event)
                {
                    case TaskHistoryEvent.AssigneeChanged:
                        if (long.TryParse(row.FromValue, out var fromAssigneeId))
                        {
                            ids.Add(fromAssigneeId);
                        }

                        if (long.TryParse(row.ToValue, out var toAssigneeId))
                        {
                            ids.Add(toAssigneeId);
                        }

                        break;
                    case TaskHistoryEvent.ReviewTaken:
                    case TaskHistoryEvent.ReviewCompleted:
                        if (long.TryParse(row.ToValue, out var reviewerToId))
                        {
                            ids.Add(reviewerToId);
                        }

                        break;
                    case TaskHistoryEvent.ReviewSteppedOff:
                        if (long.TryParse(row.FromValue, out var reviewerFromId))
                        {
                            ids.Add(reviewerFromId);
                        }

                        break;
                }
            }

            var labels = new Dictionary<long, string>();
            if (ids.Count > 0)
            {
                var distinctIds = ids.Distinct().ToList();
                var users = await unitOfWork.DbContext.Set<User>()
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(u => distinctIds.Contains(u.Id))
                    .Select(u => new { u.Id, u.UserName, u.DisplayName })
                    .ToListAsync();
                labels = users.ToDictionary(u => u.Id, u => PersonNameHelper.Label(u.DisplayName, u.UserName));
            }

            var items = page.Items.Select(history => BuildDto(history, labels)).ToList();

            return (string.Empty, new Pagination<TaskHistoryResDto>
            {
                PageNumber = page.PageNumber,
                PageSize = page.PageSize,
                TotalItems = page.TotalItems,
                TotalPages = page.TotalPages,
                Items = items,
            });
        }

        private TaskHistoryResDto BuildDto(TaskHistory history, Dictionary<long, string> labels)
        {
            var occurredAtLocal = history.CreatedAt.ToTimezone(_timeZone);
            var actorName = history.ActorUserId.HasValue && labels.TryGetValue(history.ActorUserId.Value, out var resolvedActorName) ? resolvedActorName : null;

            string? fromAssigneeName = null;
            string? toAssigneeName = null;
            string? reviewerName = null;
            var isSelfStepOff = false;

            switch (history.Event)
            {
                case TaskHistoryEvent.AssigneeChanged:
                    fromAssigneeName = long.TryParse(history.FromValue, out var fromId) && labels.TryGetValue(fromId, out var fromName) ? fromName : null;
                    toAssigneeName = long.TryParse(history.ToValue, out var toId) && labels.TryGetValue(toId, out var toName) ? toName : null;
                    break;
                case TaskHistoryEvent.ReviewTaken:
                case TaskHistoryEvent.ReviewCompleted:
                    toAssigneeName = long.TryParse(history.ToValue, out var reviewerToId) && labels.TryGetValue(reviewerToId, out var reviewerToName) ? reviewerToName : null;
                    break;
                case TaskHistoryEvent.ReviewSteppedOff:
                    if (long.TryParse(history.FromValue, out var reviewerFromId))
                    {
                        reviewerName = labels.TryGetValue(reviewerFromId, out var reviewerFromName) ? reviewerFromName : null;
                        isSelfStepOff = history.ActorUserId.HasValue && history.ActorUserId.Value == reviewerFromId;
                    }

                    break;
            }

            return new TaskHistoryResDto
            {
                Id = history.Id,
                TaskId = history.TaskId,
                Event = history.Event,
                ActorUserId = history.ActorUserId,
                ActorName = actorName,
                FromValue = history.FromValue,
                ToValue = history.ToValue,
                Reason = history.Reason,
                OccurredAt = history.CreatedAt,
                OccurredAtLocal = occurredAtLocal,
                Message = TaskHistoryMessages.Build(history.Event, actorName, history.FromValue, history.ToValue, history.Reason, fromAssigneeName, toAssigneeName, isSelfStepOff, reviewerName),
            };
        }
    }
}
