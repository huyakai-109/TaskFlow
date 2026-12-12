using TaskFlow.BusinessLogic.Dtos.Projects;
using TaskFlow.Common.Constants;
using TaskFlow.DataAccess.Entities;
using TaskFlow.Repositories.UoW;
using Microsoft.EntityFrameworkCore;

namespace TaskFlow.BusinessLogic.Services
{
    // f12 §4.1 / ADR 0011 §4: the one central "caller -> project -> role"
    // check. Every service method that touches a project-owned row starts
    // here. null always becomes the operation's existing *.NotFound code -
    // never a separate "forbidden" code - so a non-member's response is
    // byte-identical to a missing id's (R14).
    public interface IProjectAccessService
    {
        // null when the project is missing or deleted, the caller is not a
        // member, or the caller is a system Admin (R2).
        Task<ProjectAccess?> ForProject(long projectId, long userId);

        // Same, for the project owning the task. includeDeleted is only for
        // reading a soft-deleted task's history (F04 AC20).
        Task<ProjectAccess?> ForTask(long taskId, long userId, bool includeDeleted = false);

        // Every project the caller belongs to, keyed by project id. Empty for
        // a system Admin. Feeds cross-project reads (GET tasks, the bell).
        Task<IReadOnlyDictionary<long, ProjectAccess>> ForMyProjects(long userId);
    }

    // Scoped: results are cached for the request, membership cannot change
    // inside one request.
    //
    // IgnoreQueryFilters allow-list entry (f12 §4.2): this service is the
    // grant decision itself, so it must not depend on whatever data scope
    // the context carries (a hub invocation, a job). It drops the filters
    // and re-applies every condition explicitly: task and project not
    // deleted (unless includeDeleted for the task), a ProjectMembers row for
    // this user, and the user is not a system Admin.
    public class ProjectAccessService(IUnitOfWork unitOfWork) : IProjectAccessService
    {
        private readonly Dictionary<long, bool> _isAdmin = new();
        private readonly Dictionary<(long ProjectId, long UserId), ProjectAccess?> _byProject = new();
        private readonly Dictionary<(long TaskId, long UserId, bool IncludeDeleted), ProjectAccess?> _byTask = new();
        private readonly Dictionary<long, IReadOnlyDictionary<long, ProjectAccess>> _myProjects = new();

        public async Task<ProjectAccess?> ForProject(long projectId, long userId)
        {
            if (_byProject.TryGetValue((projectId, userId), out var cached))
            {
                return cached;
            }

            ProjectAccess? access = null;
            if (!await IsAdmin(userId))
            {
                var context = unitOfWork.DbContext;
                var row = await (
                    from pm in context.Set<ProjectMember>()
                    join p in context.Set<Project>().IgnoreQueryFilters() on pm.ProjectId equals p.Id
                    where pm.ProjectId == projectId && pm.UserId == userId && !p.IsDeleted
                    select new { pm.ProjectId, pm.Role })
                    .AsNoTracking()
                    .FirstOrDefaultAsync();

                access = row == null ? null : new ProjectAccess(row.ProjectId, row.Role);
            }

            _byProject[(projectId, userId)] = access;
            return access;
        }

        public async Task<ProjectAccess?> ForTask(long taskId, long userId, bool includeDeleted = false)
        {
            if (_byTask.TryGetValue((taskId, userId, includeDeleted), out var cached))
            {
                return cached;
            }

            ProjectAccess? access = null;
            if (!await IsAdmin(userId))
            {
                var context = unitOfWork.DbContext;
                var row = await (
                    from t in context.Set<TaskItem>().IgnoreQueryFilters()
                    join p in context.Set<Project>().IgnoreQueryFilters() on t.ProjectId equals p.Id
                    join pm in context.Set<ProjectMember>() on t.ProjectId equals pm.ProjectId
                    where t.Id == taskId
                        && (includeDeleted || !t.IsDeleted)
                        && !p.IsDeleted
                        && pm.UserId == userId
                    select new { t.ProjectId, pm.Role })
                    .AsNoTracking()
                    .FirstOrDefaultAsync();

                access = row == null ? null : new ProjectAccess(row.ProjectId, row.Role);
            }

            _byTask[(taskId, userId, includeDeleted)] = access;
            return access;
        }

        public async Task<IReadOnlyDictionary<long, ProjectAccess>> ForMyProjects(long userId)
        {
            if (_myProjects.TryGetValue(userId, out var cached))
            {
                return cached;
            }

            var result = new Dictionary<long, ProjectAccess>();
            if (!await IsAdmin(userId))
            {
                var context = unitOfWork.DbContext;
                var rows = await (
                    from pm in context.Set<ProjectMember>()
                    join p in context.Set<Project>().IgnoreQueryFilters() on pm.ProjectId equals p.Id
                    where pm.UserId == userId && !p.IsDeleted
                    select new { pm.ProjectId, pm.Role })
                    .AsNoTracking()
                    .ToListAsync();

                foreach (var row in rows)
                {
                    result[row.ProjectId] = new ProjectAccess(row.ProjectId, row.Role);
                }
            }

            _myProjects[userId] = result;
            return result;
        }

        // R2: read from UserRoles, not the token, so a stale token cannot
        // bypass it. Admin is excluded even if a membership row exists.
        private async Task<bool> IsAdmin(long userId)
        {
            if (_isAdmin.TryGetValue(userId, out var cached))
            {
                return cached;
            }

            var isAdmin = await unitOfWork.DbContext.Set<UserRole>()
                .AnyAsync(ur => ur.UserId == userId && ur.RoleId == RolePolicies.Admin.Id);

            _isAdmin[userId] = isAdmin;
            return isAdmin;
        }
    }
}
