using MySqlConnector;
using TaskFlow.BusinessLogic.Dtos.Projects;
using TaskFlow.BusinessLogic.Ports;
using TaskFlow.Common.Constants;
using TaskFlow.Common.Constants.Messages;
using TaskFlow.Common.Enums;
using TaskFlow.Common.Helpers;
using TaskFlow.DataAccess.Entities;
using TaskFlow.Repositories.UoW;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace TaskFlow.BusinessLogic.Services
{
    // f12 §3 (PR2): projects and membership. Every id-based method starts
    // with IProjectAccessService.ForProject: a missing project and a
    // non-member get the same *.NotFound (R14); Project.Access.Forbidden
    // only once membership is established (§4.1).
    public interface IProjectService
    {
        Task<List<ProjectListItemResDto>> GetList(long actorUserId);

        Task<(string ErrorCode, ProjectResDto? Project)> Create(ProjectCreateReqDto requestDto, long actorUserId);

        Task<(string ErrorCode, ProjectResDto? Project)> Get(long projectId, long actorUserId);

        Task<(string ErrorCode, ProjectResDto? Project)> Update(long projectId, ProjectUpdateReqDto requestDto, long actorUserId);

        Task<(string ErrorCode, List<ProjectMemberResDto>? Members)> GetMembers(long projectId, long actorUserId);

        Task<(string ErrorCode, List<ProjectMemberCandidateResDto>? Users)> GetMemberCandidates(long projectId, string keyword, long actorUserId);

        Task<(string ErrorCode, ProjectMemberResDto? Member)> AddMember(long projectId, ProjectMemberAddReqDto requestDto, long actorUserId);

        Task<(string ErrorCode, ProjectMemberResDto? Member)> ChangeMemberRole(long projectId, long userId, ProjectMemberRoleReqDto requestDto, long actorUserId);

        Task<(string ErrorCode, ProjectMemberRemovedResDto? Result)> RemoveMember(long projectId, long userId, Guid version, long actorUserId);
    }

    // R10 (kit Recipe 14): every membership change (add, role change,
    // removal, leave) and every rename bumps Projects.Version in the same
    // commit, and the request carries the version it read. Two concurrent
    // changes therefore cannot both commit: the second gets
    // Project.*.Conflict. The last-Manager guard is row-based (counts Manager
    // rows whatever their account state, §4.5).
    public class ProjectService(
        ILogger<ProjectService> logger,
        IUnitOfWork unitOfWork,
        IProjectAccessService projectAccessService,
        IUserPresenceNotifier presenceNotifier) : IProjectService
    {
        // R11 "Concurrency": a removal whose cascade lost an optimistic check
        // on a task row or the removed user's capacity token (not the
        // project's own version) is re-run from scratch; the re-run re-reads
        // everything and re-checks the client's project version.
        private const int MaxRemovalAttempts = 3;

        // Membership is the scope (the query filter): only the caller's own
        // projects, ordered by name. Empty for a system Admin (R2).
        public async Task<List<ProjectListItemResDto>> GetList(long actorUserId)
        {
            var myProjects = await projectAccessService.ForMyProjects(actorUserId);
            if (myProjects.Count == 0)
            {
                return [];
            }

            var ids = myProjects.Keys.ToList();
            var context = unitOfWork.DbContext;

            var rows = await context.Set<Project>()
                .AsNoTracking()
                .Where(p => ids.Contains(p.Id))
                .OrderBy(p => p.Name)
                .ThenBy(p => p.Id)
                .Select(p => new
                {
                    p.Id,
                    p.Name,
                    p.Description,
                    p.CreatedAt,
                    MemberCount = context.Set<ProjectMember>().Count(m => m.ProjectId == p.Id),
                    OpenTaskCount = context.Set<TaskItem>().Count(t => t.ProjectId == p.Id && t.Status != TaskWorkflowStatus.Done),
                })
                .ToListAsync();

            return [.. rows.Select(r => new ProjectListItemResDto
            {
                Id = r.Id,
                Name = r.Name,
                Description = r.Description,
                MyRole = myProjects[r.Id].Role,
                MemberCount = r.MemberCount,
                OpenTaskCount = r.OpenTaskCount,
                CreatedAt = r.CreatedAt,
            })];
        }

        // R6: the CreateProjects policy is on the route (a system permission,
        // from the token). The creator becomes the first Manager, and the
        // Created history row is written, in the same commit. The member row
        // and the history row need the identity value, so this is the
        // multi-aggregate-write case (Recipe 8, precedent TaskService.Create).
        public async Task<(string ErrorCode, ProjectResDto? Project)> Create(ProjectCreateReqDto requestDto, long actorUserId)
        {
            var strategy = unitOfWork.DbContext.Database.CreateExecutionStrategy();
            var project = await strategy.ExecuteAsync(requestDto, async (_, state, _) =>
            {
                unitOfWork.DbContext.ChangeTracker.Clear();

                var newProject = new Project
                {
                    Name = state.Name,
                    Description = state.Description,
                    Version = Guid.NewGuid(),
                };

                await using var transaction = await unitOfWork.DbContext.Database.BeginTransactionAsync();

                await unitOfWork.GetRepository<Project>().Add(newProject);
                await unitOfWork.SaveChanges();

                await unitOfWork.GetRepository<ProjectMember>().Add(new ProjectMember
                {
                    ProjectId = newProject.Id,
                    UserId = actorUserId,
                    Role = ProjectRole.Manager,
                });

                // §6 (amended after Gate C): the name goes in ToValue.
                await unitOfWork.GetRepository<ProjectHistory>().Add(new ProjectHistory
                {
                    ProjectId = newProject.Id,
                    Event = ProjectHistoryEvent.Created,
                    ActorUserId = actorUserId,
                    ToValue = newProject.Name,
                });

                await unitOfWork.SaveChanges();
                await transaction.CommitAsync();

                return newProject;
            }, verifySucceeded: null, cancellationToken: default);

            return (string.Empty, BuildProject(project, new ProjectAccess(project.Id, ProjectRole.Manager), memberCount: 1));
        }

        public async Task<(string ErrorCode, ProjectResDto? Project)> Get(long projectId, long actorUserId)
        {
            var access = await projectAccessService.ForProject(projectId, actorUserId);
            if (access == null)
            {
                return (ProjectControllerMS.Get.NotFound, null);
            }

            var project = await LoadProject(projectId, tracked: false);
            if (project == null)
            {
                return (ProjectControllerMS.Get.NotFound, null);
            }

            return (string.Empty, BuildProject(project, access, await CountMembers(projectId)));
        }

        // R8: Manager only. A Renamed history row only when the name changes;
        // an unchanged request is a success without a write.
        public async Task<(string ErrorCode, ProjectResDto? Project)> Update(long projectId, ProjectUpdateReqDto requestDto, long actorUserId)
        {
            var access = await projectAccessService.ForProject(projectId, actorUserId);
            if (access == null)
            {
                return (ProjectControllerMS.Update.NotFound, null);
            }

            if (!access.Has(Permissions.Projects.ManageProjectMembers))
            {
                return (ProjectControllerMS.Access.Forbidden, null);
            }

            var project = await LoadProject(projectId, tracked: true);
            if (project == null)
            {
                return (ProjectControllerMS.Update.NotFound, null);
            }

            if (project.Version != requestDto.Version)
            {
                return (ProjectControllerMS.Update.Conflict, null);
            }

            var nameChanged = !string.Equals(project.Name, requestDto.Name, StringComparison.Ordinal);
            var descriptionChanged = !string.Equals(project.Description, requestDto.Description, StringComparison.Ordinal);
            if (!nameChanged && !descriptionChanged)
            {
                return (string.Empty, BuildProject(project, access, await CountMembers(projectId)));
            }

            if (nameChanged)
            {
                await unitOfWork.GetRepository<ProjectHistory>().Add(new ProjectHistory
                {
                    ProjectId = projectId,
                    Event = ProjectHistoryEvent.Renamed,
                    ActorUserId = actorUserId,
                    FromValue = project.Name,
                    ToValue = requestDto.Name,
                });
            }

            project.Name = requestDto.Name;
            project.Description = requestDto.Description;
            project.Version = Guid.NewGuid();

            var saveError = await SaveOrConflict(ProjectControllerMS.Update.Conflict, projectId);
            if (saveError != null)
            {
                return (saveError, null);
            }

            return (string.Empty, BuildProject(project, access, await CountMembers(projectId)));
        }

        public async Task<(string ErrorCode, List<ProjectMemberResDto>? Members)> GetMembers(long projectId, long actorUserId)
        {
            var access = await projectAccessService.ForProject(projectId, actorUserId);
            if (access == null)
            {
                return (ProjectControllerMS.Members.NotFound, null);
            }

            var context = unitOfWork.DbContext;
            var rows = await (
                from m in context.Set<ProjectMember>()
                join u in context.Set<User>() on m.UserId equals u.Id
                where m.ProjectId == projectId
                orderby u.UserName
                select new { Member = m, User = u })
                .AsNoTracking()
                .ToListAsync();

            return (string.Empty, [.. rows.Select(r => BuildMember(r.Member, r.User))]);
        }

        // §3 (Q9) and Gate D2: Manager only; active, non-Admin, not yet a
        // member; userName or displayName prefix; at most 20; name and avatar
        // only (ProjectMemberCandidateRes: no system role, no account state).
        public async Task<(string ErrorCode, List<ProjectMemberCandidateResDto>? Users)> GetMemberCandidates(long projectId, string keyword, long actorUserId)
        {
            var access = await projectAccessService.ForProject(projectId, actorUserId);
            if (access == null)
            {
                return (ProjectControllerMS.Members.NotFound, null);
            }

            if (!access.Has(Permissions.Projects.ManageProjectMembers))
            {
                return (ProjectControllerMS.Access.Forbidden, null);
            }

            var context = unitOfWork.DbContext;
            var adminIds = context.Set<UserRole>().Where(ur => ur.RoleId == RolePolicies.Admin.Id).Select(ur => ur.UserId);
            var memberIds = context.Set<ProjectMember>().Where(m => m.ProjectId == projectId).Select(m => m.UserId);

            var users = await context.Set<User>()
                .AsNoTracking()
                .Where(u => u.DeactivatedAt == null
                    && !adminIds.Contains(u.Id)
                    && !memberIds.Contains(u.Id)
                    && (u.UserName!.StartsWith(keyword) || (u.DisplayName != null && u.DisplayName.StartsWith(keyword))))
                .OrderBy(u => u.UserName)
                .ThenBy(u => u.Id)
                .Take(ProjectConstants.CandidateLimit)
                .ToListAsync();

            return (string.Empty, [.. users.Select(u => new ProjectMemberCandidateResDto
            {
                Id = u.Id,
                UserName = u.UserName ?? string.Empty,
                DisplayName = u.DisplayName,
                AvatarUrl = AvatarKeyHelper.BuildUrl(u.Id, u.AvatarObjectKey),
            })]);
        }

        // Validation order: NotFound -> Forbidden -> Conflict -> UserNotEligible
        // -> AlreadyMember. R9: one code for every eligibility reason.
        public async Task<(string ErrorCode, ProjectMemberResDto? Member)> AddMember(long projectId, ProjectMemberAddReqDto requestDto, long actorUserId)
        {
            var access = await projectAccessService.ForProject(projectId, actorUserId);
            if (access == null)
            {
                return (ProjectControllerMS.Members.NotFound, null);
            }

            if (!access.Has(Permissions.Projects.ManageProjectMembers))
            {
                return (ProjectControllerMS.Access.Forbidden, null);
            }

            var project = await LoadProject(projectId, tracked: true);
            if (project == null)
            {
                return (ProjectControllerMS.Members.NotFound, null);
            }

            if (project.Version != requestDto.Version)
            {
                return (ProjectControllerMS.Members.Conflict, null);
            }

            // Loaded (tracked) before the Admin check below so its
            // ConcurrencyStamp is captured first: R12's ChangeRole bumps the
            // same stamp, so "add as member" and "promote to Admin" cannot
            // both commit (one gets its Conflict).
            var user = await unitOfWork.GetRepository<User>().FindById(requestDto.UserId);
            if (user == null || user.DeactivatedAt.HasValue || await IsSystemAdmin(user.Id))
            {
                return (ProjectControllerMS.Members.UserNotEligible, null);
            }

            if (await FindMember(projectId, user.Id, tracked: false) != null)
            {
                return (ProjectControllerMS.Members.AlreadyMember, null);
            }

            var member = new ProjectMember
            {
                ProjectId = projectId,
                UserId = user.Id,
                Role = requestDto.Role,
            };
            await unitOfWork.GetRepository<ProjectMember>().Add(member);

            await unitOfWork.GetRepository<ProjectHistory>().Add(new ProjectHistory
            {
                ProjectId = projectId,
                Event = ProjectHistoryEvent.MemberAdded,
                ActorUserId = actorUserId,
                SubjectUserId = user.Id,
                ToValue = requestDto.Role.ToString(),
            });

            project.Version = Guid.NewGuid();
            user.ConcurrencyStamp = Guid.NewGuid().ToString();

            var saveError = await SaveOrConflict(ProjectControllerMS.Members.Conflict, projectId);
            if (saveError != null)
            {
                return (saveError, null);
            }

            return (string.Empty, BuildMember(member, user));
        }

        // Same role again is a success without a write. Demoting the last
        // Manager row is refused (R10, row-based).
        public async Task<(string ErrorCode, ProjectMemberResDto? Member)> ChangeMemberRole(long projectId, long userId, ProjectMemberRoleReqDto requestDto, long actorUserId)
        {
            var access = await projectAccessService.ForProject(projectId, actorUserId);
            if (access == null)
            {
                return (ProjectControllerMS.Members.NotFound, null);
            }

            if (!access.Has(Permissions.Projects.ManageProjectMembers))
            {
                return (ProjectControllerMS.Access.Forbidden, null);
            }

            var project = await LoadProject(projectId, tracked: true);
            if (project == null)
            {
                return (ProjectControllerMS.Members.NotFound, null);
            }

            if (project.Version != requestDto.Version)
            {
                return (ProjectControllerMS.Members.Conflict, null);
            }

            var member = await FindMember(projectId, userId, tracked: true);
            var user = member == null ? null : await unitOfWork.GetRepository<User>().FindById(userId);
            if (member == null || user == null)
            {
                return (ProjectControllerMS.Members.MemberNotFound, null);
            }

            if (member.Role == requestDto.Role)
            {
                return (string.Empty, BuildMember(member, user));
            }

            if (member.Role == ProjectRole.Manager && !await HasAnotherManager(projectId, userId))
            {
                return (ProjectControllerMS.Members.LastManager, null);
            }

            await unitOfWork.GetRepository<ProjectHistory>().Add(new ProjectHistory
            {
                ProjectId = projectId,
                Event = ProjectHistoryEvent.MemberRoleChanged,
                ActorUserId = actorUserId,
                SubjectUserId = userId,
                FromValue = member.Role.ToString(),
                ToValue = requestDto.Role.ToString(),
            });

            member.Role = requestDto.Role;
            project.Version = Guid.NewGuid();

            var saveError = await SaveOrConflict(ProjectControllerMS.Members.Conflict, projectId);
            if (saveError != null)
            {
                return (saveError, null);
            }

            return (string.Empty, BuildMember(member, user));
        }

        // R8: a Manager removes anyone; any member may remove themselves
        // (leave). A Member naming someone else gets 403 before anything
        // about that user is read, so it reveals nothing about membership.
        public async Task<(string ErrorCode, ProjectMemberRemovedResDto? Result)> RemoveMember(long projectId, long userId, Guid version, long actorUserId)
        {
            var access = await projectAccessService.ForProject(projectId, actorUserId);
            if (access == null)
            {
                return (ProjectControllerMS.Members.NotFound, null);
            }

            var isLeave = userId == actorUserId;
            if (!isLeave && !access.Has(Permissions.Projects.ManageProjectMembers))
            {
                return (ProjectControllerMS.Access.Forbidden, null);
            }

            for (var attempt = 1; ; attempt++)
            {
                unitOfWork.DbContext.ChangeTracker.Clear();

                try
                {
                    var (errorCode, result) = await TryRemoveMember(projectId, userId, version, actorUserId, isLeave);
                    if (!string.IsNullOrEmpty(errorCode))
                    {
                        return (errorCode, null);
                    }

                    // R16 / §5.7: after the commit, never before it.
                    presenceNotifier.NotifyProjectAccessRevoked(userId, projectId);
                    return (string.Empty, result);
                }
                catch (DbUpdateConcurrencyException) when (attempt < MaxRemovalAttempts)
                {
                    // A task row or the removed user's token changed under the
                    // cascade: run it again on fresh data.
                }
                catch (DbUpdateConcurrencyException)
                {
                    return (ProjectControllerMS.Members.Conflict, null);
                }
                catch (Exception ex) when (IsDeadlock(ex))
                {
                    if (attempt < MaxRemovalAttempts)
                    {
                        continue;
                    }

                    logger.LogWarning(ex, "Remove member {UserId} from project {ProjectId} hit a MySQL deadlock (1213); treated as Project.Members.Conflict", userId, projectId);
                    return (ProjectControllerMS.Members.Conflict, null);
                }
            }
        }

        // One attempt of the removal: every read and write of the membership
        // delete and the R11 cascade, committed by ONE SaveChanges (one
        // transaction). Optimistic checks in that commit: Projects.Version
        // (R10), each changed task's Version, and the removed user's
        // ConcurrencyStamp - which TaskService.Create/Assign bump whenever
        // they give this user a task, so an assignment that committed after
        // the task read below makes this attempt fail and re-run, and one that
        // has not committed yet fails on its own re-check (R19, §4.5).
        private async Task<(string ErrorCode, ProjectMemberRemovedResDto? Result)> TryRemoveMember(long projectId, long userId, Guid version, long actorUserId, bool isLeave)
        {
            var project = await LoadProject(projectId, tracked: true);
            if (project == null)
            {
                return (ProjectControllerMS.Members.NotFound, null);
            }

            if (project.Version != version)
            {
                return (ProjectControllerMS.Members.Conflict, null);
            }

            var member = await FindMember(projectId, userId, tracked: true);
            if (member == null)
            {
                return (ProjectControllerMS.Members.MemberNotFound, null);
            }

            if (member.Role == ProjectRole.Manager && !await HasAnotherManager(projectId, userId))
            {
                return (ProjectControllerMS.Members.LastManager, null);
            }

            // Loaded before the task read so its stamp is captured first
            // (same order as F02's capacity guard). Null only for a
            // soft-deleted account, which can hold no new assignment anyway.
            var user = await unitOfWork.GetRepository<User>().FindById(userId);

            var taskQuery = await unitOfWork.GetRepository<TaskItem>().QueryCondition(
                t => t.ProjectId == projectId
                    && t.Status != TaskWorkflowStatus.Done
                    && (t.AssigneeId == userId || t.ReviewerId == userId),
                disableTracking: false);
            var tasks = await taskQuery.OrderBy(t => t.Id).ToListAsync();

            var result = new ProjectMemberRemovedResDto();
            foreach (var task in tasks)
            {
                await ApplyRemovalCascade(task, userId, actorUserId, result);
            }

            await unitOfWork.GetRepository<ProjectMember>().Delete(new List<ProjectMember> { member });

            await unitOfWork.GetRepository<ProjectHistory>().Add(new ProjectHistory
            {
                ProjectId = projectId,
                Event = isLeave ? ProjectHistoryEvent.MemberLeft : ProjectHistoryEvent.MemberRemoved,
                ActorUserId = actorUserId,
                SubjectUserId = userId,
                FromValue = member.Role.ToString(),
            });

            project.Version = Guid.NewGuid();
            if (user != null)
            {
                user.ConcurrencyStamp = Guid.NewGuid().ToString();
            }

            await unitOfWork.SaveChanges();

            result.ProjectVersion = project.Version;
            return (string.Empty, result);
        }

        // R11 table, one task. Done never reaches here (filtered above). The
        // two moves to Todo are system edges, used only here - not in
        // TaskTransitions. No notifications (Q12).
        private async Task ApplyRemovalCascade(TaskItem task, long removedUserId, long actorUserId, ProjectMemberRemovedResDto result)
        {
            var isHolder = task.AssigneeId == removedUserId;
            var history = new List<TaskHistory>();

            if (isHolder)
            {
                // Holder in Review: the (other) reviewer is stepped off first,
                // then the task returns to Todo - it would be stranded in
                // Review without a holder (ADR 0010).
                if (task.Status == TaskWorkflowStatus.Review && task.ReviewerId.HasValue)
                {
                    history.Add(CascadeHistory(task.Id, TaskHistoryEvent.ReviewSteppedOff, actorUserId, task.ReviewerId.Value.ToString(), null));
                    task.ReviewerId = null;
                    task.ReviewCompletedAt = null;
                    result.SteppedOffReviewTaskIds.Add(task.Id);
                }

                if (task.Status == TaskWorkflowStatus.InProgress || task.Status == TaskWorkflowStatus.Review)
                {
                    history.Add(CascadeHistory(task.Id, TaskHistoryEvent.StatusChanged, actorUserId, task.Status.ToString(), nameof(TaskWorkflowStatus.Todo)));
                    task.Status = TaskWorkflowStatus.Todo;
                    result.ReturnedToTodoTaskIds.Add(task.Id);
                }

                history.Add(CascadeHistory(task.Id, TaskHistoryEvent.AssigneeChanged, actorUserId, removedUserId.ToString(), null));
                task.AssigneeId = null;
                result.UnassignedTaskIds.Add(task.Id);
            }
            else if (task.Status == TaskWorkflowStatus.Review && task.ReviewerId == removedUserId)
            {
                // Reviewer: stepped off, the task stays in Review and needs a
                // new reviewer; a finished review is withdrawn (ADR 0010 §3).
                history.Add(CascadeHistory(task.Id, TaskHistoryEvent.ReviewSteppedOff, actorUserId, removedUserId.ToString(), null));
                task.ReviewerId = null;
                task.ReviewCompletedAt = null;
                result.SteppedOffReviewTaskIds.Add(task.Id);
            }

            if (history.Count == 0)
            {
                return;
            }

            task.Version = Guid.NewGuid();
            foreach (var row in history)
            {
                await unitOfWork.GetRepository<TaskHistory>().Add(row);
            }
        }

        private static TaskHistory CascadeHistory(long taskId, TaskHistoryEvent historyEvent, long actorUserId, string? fromValue, string? toValue)
        {
            return new TaskHistory
            {
                TaskId = taskId,
                Event = historyEvent,
                ActorUserId = actorUserId,
                FromValue = fromValue,
                ToValue = toValue,
                Reason = ProjectConstants.RemovedFromProjectReason,
            };
        }

        // null = saved; otherwise the operation's Conflict code (an
        // optimistic check lost, or a MySQL deadlock between two concurrent
        // membership writes on the same Projects row).
        private async Task<string?> SaveOrConflict(string conflictCode, long projectId)
        {
            try
            {
                await unitOfWork.SaveChanges();
                return null;
            }
            catch (DbUpdateConcurrencyException)
            {
                return conflictCode;
            }
            catch (Exception ex) when (IsDeadlock(ex))
            {
                logger.LogWarning(ex, "Write on project {ProjectId} hit a MySQL deadlock (1213); treated as {Code}", projectId, conflictCode);
                return conflictCode;
            }
        }

        private async Task<Project?> LoadProject(long projectId, bool tracked)
        {
            var query = await unitOfWork.GetRepository<Project>().QueryCondition(p => p.Id == projectId, disableTracking: !tracked);
            return await query.FirstOrDefaultAsync();
        }

        private async Task<ProjectMember?> FindMember(long projectId, long userId, bool tracked)
        {
            var query = await unitOfWork.GetRepository<ProjectMember>().QueryCondition(m => m.ProjectId == projectId && m.UserId == userId, disableTracking: !tracked);
            return await query.FirstOrDefaultAsync();
        }

        private async Task<bool> HasAnotherManager(long projectId, long userId)
        {
            return await unitOfWork.DbContext.Set<ProjectMember>()
                .AnyAsync(m => m.ProjectId == projectId && m.UserId != userId && m.Role == ProjectRole.Manager);
        }

        private async Task<int> CountMembers(long projectId)
        {
            return await unitOfWork.DbContext.Set<ProjectMember>().CountAsync(m => m.ProjectId == projectId);
        }

        // R9: read from UserRoles, never from a token.
        private async Task<bool> IsSystemAdmin(long userId)
        {
            return await unitOfWork.DbContext.Set<UserRole>()
                .AnyAsync(ur => ur.UserId == userId && ur.RoleId == RolePolicies.Admin.Id);
        }

        private static ProjectResDto BuildProject(Project project, ProjectAccess access, int memberCount)
        {
            return new ProjectResDto
            {
                Id = project.Id,
                Name = project.Name,
                Description = project.Description,
                Version = project.Version,
                MyRole = access.Role,
                MyPermissions = access.Permissions,
                MemberCount = memberCount,
                CreatedAt = project.CreatedAt,
            };
        }

        private static ProjectMemberResDto BuildMember(ProjectMember member, User user)
        {
            return new ProjectMemberResDto
            {
                UserId = user.Id,
                UserName = user.UserName ?? string.Empty,
                DisplayName = user.DisplayName,
                AvatarUrl = AvatarKeyHelper.BuildUrl(user.Id, user.AvatarObjectKey),
                Role = member.Role,
                IsActive = user.DeactivatedAt == null,
                AddedAt = member.CreatedAt,
            };
        }

        // MySQL error 1213; same check as TaskService/TimeEntryService.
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
    }
}
