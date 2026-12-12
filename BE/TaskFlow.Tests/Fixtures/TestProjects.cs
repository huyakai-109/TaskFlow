using Microsoft.EntityFrameworkCore;
using TaskFlow.Common.Constants;
using TaskFlow.Common.Enums;
using TaskFlow.DataAccess.DbContexts;
using TaskFlow.DataAccess.Entities;

namespace TaskFlow.Tests.Fixtures
{
    // f12 PR2 Gate D1: tests written before projects existed run in the
    // Default project. The fixture keeps project 1 in place across resets,
    // and every helper that grants a system role also joins the user to
    // Default with the project role M2 would have given them.
    public static class TestProjects
    {
        public static async Task EnsureDefaultAsync(MyDbContext context)
        {
            var exists = await context.Set<Project>()
                .IgnoreQueryFilters()
                .AnyAsync(p => p.Id == ProjectConstants.DefaultProjectId);
            if (exists)
            {
                return;
            }

            context.Add(new Project
            {
                Id = ProjectConstants.DefaultProjectId,
                Name = ProjectConstants.DefaultProjectName,
                Version = Guid.NewGuid(),
            });
            await context.SaveChangesAsync();
        }

        // M2's mapping: system Manager -> project Manager; Admin -> no row
        // (R9); any other role (Member, or a crafted test role) -> Member.
        // Staged only - the caller's own SaveChangesAsync commits it with the
        // UserRole row. Idempotent for a user who already has a row.
        public static async Task JoinDefaultAsync(MyDbContext context, long userId, Role role)
        {
            if (role.Id == RolePolicies.Admin.Id)
            {
                return;
            }

            var alreadyStaged = context.Set<ProjectMember>().Local
                .Any(m => m.ProjectId == ProjectConstants.DefaultProjectId && m.UserId == userId);
            var alreadyStored = await context.Set<ProjectMember>()
                .AnyAsync(m => m.ProjectId == ProjectConstants.DefaultProjectId && m.UserId == userId);
            if (alreadyStaged || alreadyStored)
            {
                return;
            }

            context.Add(new ProjectMember
            {
                ProjectId = ProjectConstants.DefaultProjectId,
                UserId = userId,
                Role = role.Id == RolePolicies.Manager.Id ? ProjectRole.Manager : ProjectRole.Member,
            });
        }

        public static async Task AddMemberAsync(MyDbContext context, long projectId, long userId, ProjectRole role)
        {
            context.Add(new ProjectMember { ProjectId = projectId, UserId = userId, Role = role });
            await context.SaveChangesAsync();
        }
    }
}
