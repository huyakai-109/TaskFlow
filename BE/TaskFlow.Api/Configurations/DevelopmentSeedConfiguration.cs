using TaskFlow.Common.Constants;
using TaskFlow.Common.Enums;
using TaskFlow.DataAccess.Entities;
using TaskFlow.DataAccess.Scoping;
using TaskFlow.Repositories.UoW;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace TaskFlow.Api.Configurations
{
    // Development-only dev users (CLAUDE.md -> Decided before F01 -> Q-U Users).
    // Never seeded by migration, never run outside the Development environment.
    public static class DevelopmentSeedConfiguration
    {
        private static readonly (string UserName, string Email, string RoleName, ProjectRole ProjectRole)[] DevUsers =
        [
            ("member1", "member1@taskflow.local", RolePolicies.Member.Name, ProjectRole.Member),
            ("member2", "member2@taskflow.local", RolePolicies.Member.Name, ProjectRole.Member),
            ("manager1", "manager1@taskflow.local", RolePolicies.Manager.Name, ProjectRole.Manager),
        ];

        public static async Task SeedDevelopmentUsersAsync(this WebApplication app)
        {
            var password = app.Configuration.GetSection(ConfigKeys.DevSeed.Password).Get<string>();
            if (string.IsNullOrEmpty(password))
            {
                throw new InvalidOperationException(
                    $"Development user seeding requires '{ConfigKeys.DevSeed.Password}' to be configured.");
            }

            using var scope = app.Services.CreateScope();

            // f12 §4.2: no request here - the seed reads and writes Projects as
            // the system scope.
            scope.ServiceProvider.GetRequiredService<IDataScopeOverride>().RunAsSystem();

            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            await EnsureDefaultProjectAsync(unitOfWork);

            foreach (var devUser in DevUsers)
            {
                var existingUser = await userManager.FindByNameAsync(devUser.UserName);
                if (existingUser != null)
                {
                    continue;
                }

                var user = new User
                {
                    UserName = devUser.UserName,
                    Email = devUser.Email,
                    EmailConfirmed = true,
                    LockoutEnabled = true,
                };

                var createResult = await userManager.CreateAsync(user, password);
                if (!createResult.Succeeded)
                {
                    var errors = string.Join("; ", createResult.Errors.Select(e => e.Description));
                    throw new InvalidOperationException($"Failed to seed development user '{devUser.UserName}': {errors}");
                }

                var roleRepo = await unitOfWork.GetRepository<Role>().QueryAll();
                var role = await roleRepo.SingleAsync(r => r.Name == devUser.RoleName);

                await unitOfWork.GetRepository<UserRole>().Add(new UserRole
                {
                    UserId = user.Id,
                    RoleId = role.Id,
                });

                // f12 Gate A Q1: a newly seeded dev user joins Default with the
                // project role matching their system role (M2's mapping). An
                // existing user is left alone, so a removal made through the API
                // is not undone on the next start.
                await unitOfWork.GetRepository<ProjectMember>().Add(new ProjectMember
                {
                    ProjectId = ProjectConstants.DefaultProjectId,
                    UserId = user.Id,
                    Role = devUser.ProjectRole,
                });

                await unitOfWork.SaveChanges();
            }
        }

        // f12 Gate A Q1: the dev seed creates project 1 if M2 did not (a fresh
        // database with no tasks and no Manager/Member users). Same shape as
        // M2's backfill: the fixed id, the Default name, and a system Created
        // history row carrying the name in ToValue (spec §6).
        private static async Task EnsureDefaultProjectAsync(IUnitOfWork unitOfWork)
        {
            // IgnoreQueryFilters allow-list entry: system scope, and a soft-deleted
            // project 1 must also count as existing (its id is still taken).
            var exists = await unitOfWork.DbContext.Set<Project>()
                .IgnoreQueryFilters()
                .AnyAsync(p => p.Id == ProjectConstants.DefaultProjectId);
            if (exists)
            {
                return;
            }

            await unitOfWork.GetRepository<Project>().Add(new Project
            {
                Id = ProjectConstants.DefaultProjectId,
                Name = ProjectConstants.DefaultProjectName,
                Version = Guid.NewGuid(),
            });

            await unitOfWork.GetRepository<ProjectHistory>().Add(new ProjectHistory
            {
                ProjectId = ProjectConstants.DefaultProjectId,
                Event = ProjectHistoryEvent.Created,
                ActorUserId = null,
                ToValue = ProjectConstants.DefaultProjectName,
            });

            await unitOfWork.SaveChanges();
        }
    }
}
