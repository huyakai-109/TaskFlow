using System.Reflection;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Common.Constants;
using TaskFlow.DataAccess.Entities;
using TaskFlow.Tests.Fixtures;

namespace TaskFlow.Tests.DataAccess
{
    // SeedTaskPermissions + AddRound2Permissions migrations: Admin and
    // Manager get all 9 Tasks permissions (the original 7 plus
    // f01-workflow.md Revision R2's PlanTasks/AssignAnyone), Member gets 5
    // (no DeleteTasks, ReopenTasks, PlanTasks or AssignAnyone).
    // ADR 0009 / f11 M2 (AddReviewTasksPermission): ReviewTasks is seeded to
    // all three roles, unlike PlanTasks/AssignAnyone/DeleteTasks/ReopenTasks
    // - so every count below grows by exactly one, and ReviewTasks is
    // asserted present regardless of expectManagerOnly.
    [Collection(DatabaseCollection.Name)]
    public class TaskPermissionSeedTests
    {
        private readonly DatabaseFixture _fixture;

        public TaskPermissionSeedTests(DatabaseFixture fixture)
        {
            _fixture = fixture;
        }

        [Theory]
        [InlineData(RolePolicies.ClaimType, "Admin")]
        [InlineData(RolePolicies.ClaimType, "Manager")]
        public async Task RoleClaims_SeedsAllTenTasksPermissions_ForAdminAndManager(string claimType, string roleName)
        {
            await AssertTasksPermissions(claimType, roleName, expectedCount: 10, expectManagerOnly: true);
        }

        [Fact]
        public async Task RoleClaims_SeedsSixTasksPermissions_ForMember_ExcludingManagerOnlyOnes()
        {
            await AssertTasksPermissions(RolePolicies.ClaimType, "Member", expectedCount: 6, expectManagerOnly: false);
        }

        // f09-reports.md AC20 / AddReportPermissions: ViewReports/
        // ExportReports seeded for Admin (16, 17) and Manager (1015, 1016),
        // appended at the end of each role's AllowedPermissions - never for
        // Member. ManageReports (legacy, dead for every role) is untouched.
        [Theory]
        [InlineData("Admin", 16, 17)]
        [InlineData("Manager", 1015, 1016)]
        public async Task RoleClaims_SeedsViewAndExportReports_ForAdminAndManager(string roleName, long viewReportsId, long exportReportsId)
        {
            await using var context = _fixture.CreateContext();

            var role = await context.Set<Role>().SingleAsync(r => r.Name == roleName);

            var viewReports = await context.Set<RoleClaim>().SingleAsync(c => c.Id == viewReportsId);
            var exportReports = await context.Set<RoleClaim>().SingleAsync(c => c.Id == exportReportsId);

            Assert.Equal(role.Id, viewReports.RoleId);
            Assert.Equal(RolePolicies.ClaimType, viewReports.ClaimType);
            Assert.Equal(Permissions.Reports.ViewReports, viewReports.ClaimValue);

            Assert.Equal(role.Id, exportReports.RoleId);
            Assert.Equal(RolePolicies.ClaimType, exportReports.ClaimType);
            Assert.Equal(Permissions.Reports.ExportReports, exportReports.ClaimValue);
        }

        [Fact]
        public async Task RoleClaims_Member_HasNeitherViewNorExportReports()
        {
            await using var context = _fixture.CreateContext();

            var role = await context.Set<Role>().SingleAsync(r => r.Name == "Member");

            var seededClaims = await context.Set<RoleClaim>()
                .Where(c => c.RoleId == role.Id && c.ClaimType == RolePolicies.ClaimType
                    && (c.ClaimValue == Permissions.Reports.ViewReports || c.ClaimValue == Permissions.Reports.ExportReports))
                .ToListAsync();

            Assert.Empty(seededClaims);
        }

        private async Task AssertTasksPermissions(string claimType, string roleName, int expectedCount, bool expectManagerOnly)
        {
            await using var context = _fixture.CreateContext();

            var role = await context.Set<Role>().SingleAsync(r => r.Name == roleName);
            var tasksPermissions = typeof(Permissions.Tasks)
                .GetFields(BindingFlags.Public | BindingFlags.Static)
                .Select(f => (string)f.GetRawConstantValue()!)
                .ToHashSet();

            var seededClaims = await context.Set<RoleClaim>()
                .Where(c => c.RoleId == role.Id && c.ClaimType == claimType && tasksPermissions.Contains(c.ClaimValue!))
                .Select(c => c.ClaimValue!)
                .ToListAsync();

            Assert.Equal(expectedCount, seededClaims.Count);
            Assert.Contains(Permissions.Tasks.ViewTasks, seededClaims);
            Assert.Contains(Permissions.Tasks.CreateTasks, seededClaims);
            Assert.Contains(Permissions.Tasks.UpdateTasks, seededClaims);
            Assert.Contains(Permissions.Tasks.MoveTasks, seededClaims);
            Assert.Contains(Permissions.Tasks.AssignTasks, seededClaims);

            // ADR 0009 / f11 M2: seeded to every role, not just Manager/Admin.
            Assert.Contains(Permissions.Tasks.ReviewTasks, seededClaims);

            if (expectManagerOnly)
            {
                Assert.Contains(Permissions.Tasks.DeleteTasks, seededClaims);
                Assert.Contains(Permissions.Tasks.ReopenTasks, seededClaims);
                Assert.Contains(Permissions.Tasks.PlanTasks, seededClaims);
                Assert.Contains(Permissions.Tasks.AssignAnyone, seededClaims);
            }
            else
            {
                Assert.DoesNotContain(Permissions.Tasks.DeleteTasks, seededClaims);
                Assert.DoesNotContain(Permissions.Tasks.ReopenTasks, seededClaims);
                Assert.DoesNotContain(Permissions.Tasks.PlanTasks, seededClaims);
                Assert.DoesNotContain(Permissions.Tasks.AssignAnyone, seededClaims);
            }
        }
    }
}
