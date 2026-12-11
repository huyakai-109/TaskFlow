using TaskFlow.DataAccess.Configurations;
using TaskFlow.DataAccess.Entities;
using TaskFlow.DataAccess.Scoping;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace TaskFlow.DataAccess.DbContexts
{
    public class MyDbContext : IdentityDbContext<User, Role, long, UserClaim, UserRole, UserLogin, RoleClaim, UserToken>
    {
        private readonly IDataScope _dataScope = NoAccessDataScope.Instance;

        public MyDbContext()
        {
        }

        public MyDbContext(DbContextOptions<MyDbContext> options)
            : base(options)
        {
        }

        // DI picks this constructor (the longest one it can satisfy) whenever
        // an IDataScope is registered; the two above fall back to
        // NoAccessDataScope, so a context without a scope reads no
        // project-owned row.
        public MyDbContext(DbContextOptions<MyDbContext> options, IDataScope dataScope)
            : base(options)
        {
            _dataScope = dataScope;
        }

        // Read by the query filters below. EF evaluates them per query against
        // the executing context instance and sends them as parameters
        // (@__ef_filter__ScopeUserId_*), so one compiled model serves every
        // caller.
        public long? ScopeUserId => _dataScope.UserId;

        public bool ScopeIsSystem => _dataScope.IsSystem;

        protected override void OnModelCreating(ModelBuilder builder)
        {
            builder.ApplyConfiguration(new UserConfiguration());
            builder.ApplyConfiguration(new UserTokenConfiguration());
            builder.ApplyConfiguration(new RoleConfiguration());
            builder.ApplyConfiguration(new UserRoleConfiguration());
            builder.ApplyConfiguration(new RoleClaimConfiguration());
            builder.ApplyConfiguration(new UserLoginConfiguration());
            builder.ApplyConfiguration(new UserClaimConfiguration());
            builder.ApplyConfiguration(new ExampleConfiguration());
            builder.ApplyConfiguration(new TaskItemConfiguration());
            builder.ApplyConfiguration(new TaskHistoryConfiguration());
            builder.ApplyConfiguration(new TaskNotificationConfiguration());
            builder.ApplyConfiguration(new TimeEntryConfiguration());
            builder.ApplyConfiguration(new ProjectConfiguration());
            builder.ApplyConfiguration(new ProjectMemberConfiguration());
            builder.ApplyConfiguration(new ProjectHistoryConfiguration());

            ApplyProjectScopeFilters(builder);
        }

        // f12 §4.2 / ADR 0011 §4: one combined filter per entity - EF Core 9
        // allows a single filter per entity, so soft delete and project
        // membership share the expression. Declared here, not in the entity
        // configurations, because they read this context instance's scope.
        // IgnoreQueryFilters() drops BOTH halves; its call sites are an
        // allow-list (IgnoreQueryFiltersAllowListTests), each re-applying
        // what it needs explicitly. TaskHistory and TaskNotification have no
        // filter: they are read only through a filtered Tasks join or after
        // IProjectAccessService has granted access.
        private void ApplyProjectScopeFilters(ModelBuilder builder)
        {
            builder.Entity<TaskItem>().HasQueryFilter(t => !t.IsDeleted
                && (ScopeIsSystem || Set<ProjectMember>().Any(pm => pm.ProjectId == t.ProjectId && pm.UserId == ScopeUserId)));

            // The nested Set<TaskItem>() applies the task filter above as well
            // (membership, and a soft-deleted task's entries stay unreachable,
            // as f11 R13 already required).
            builder.Entity<TimeEntry>().HasQueryFilter(e => !e.IsDeleted
                && (ScopeIsSystem || Set<TaskItem>().Any(t => t.Id == e.TaskId)));

            builder.Entity<Project>().HasQueryFilter(p => !p.IsDeleted
                && (ScopeIsSystem || Set<ProjectMember>().Any(pm => pm.ProjectId == p.Id && pm.UserId == ScopeUserId)));
        }
    }
}
