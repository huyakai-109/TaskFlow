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

        // f12 PR1: Admin's task rows are deleted (RemoveAdminProjectPermissions);
        // see RoleClaims_Admin_HasOnlyManageUsers_WithId15 below.
        [Theory]
        [InlineData(RolePolicies.ClaimType, "Manager")]
        public async Task RoleClaims_SeedsAllTenTasksPermissions_ForManager(string claimType, string roleName)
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
        [InlineData("Manager", 1015, 1016)]
        public async Task RoleClaims_SeedsViewAndExportReports_ForManager(string roleName, long viewReportsId, long exportReportsId)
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

        // f12 §8.1: ids are fixed per row, never positional. Expected ids are the
        // spec's literal blocks: Admin keeps only 15, Manager 1001-1018 (1018
        // CreateProjects, f12 PR2 M1), Member 2001-2006.
        [Theory]
        [InlineData("Admin", new long[] { 15 })]
        [InlineData("Manager", new long[] { 1001, 1002, 1003, 1004, 1005, 1006, 1007, 1008, 1009, 1010, 1011, 1012, 1013, 1014, 1015, 1016, 1017, 1018 })]
        [InlineData("Member", new long[] { 2001, 2002, 2003, 2004, 2005, 2006 })]
        public async Task RoleClaims_UseFixedSeedIds_MatchingRolePoliciesSeededClaims(string roleName, long[] expectedIds)
        {
            await using var context = _fixture.CreateContext();

            var role = await context.Set<Role>().SingleAsync(r => r.Name == roleName);
            var rows = await context.Set<RoleClaim>()
                .Where(c => c.RoleId == role.Id)
                .Select(c => new { c.Id, c.ClaimType, c.ClaimValue })
                .ToListAsync();

            var declared = roleName switch
            {
                "Admin" => RolePolicies.Admin.SeededClaims,
                "Manager" => RolePolicies.Manager.SeededClaims,
                _ => RolePolicies.Member.SeededClaims,
            };

            Assert.Equal(expectedIds, rows.Select(r => (long)r.Id).OrderBy(id => id));
            Assert.All(rows, r => Assert.Equal(RolePolicies.ClaimType, r.ClaimType));
            Assert.Equal(
                declared.Select(c => ((long)c.Id, c.Permission)).OrderBy(c => c.Item1),
                rows.Select(r => ((long)r.Id, r.ClaimValue!)).OrderBy(c => c.Item1));
        }

        // f12 R2 / AC1: Admin is account administration only.
        [Fact]
        public async Task RoleClaims_Admin_HasOnlyManageUsers_WithId15()
        {
            await using var context = _fixture.CreateContext();

            var admin = await context.Set<Role>().SingleAsync(r => r.Name == "Admin");
            var rows = await context.Set<RoleClaim>().Where(c => c.RoleId == admin.Id).ToListAsync();

            var only = Assert.Single(rows);
            Assert.Equal(15, only.Id);
            Assert.Equal(Permissions.Users.ManageUsers, only.ClaimValue);
            Assert.Equal(new[] { Permissions.Users.ManageUsers }, RolePolicies.Admin.AllowedPermissions);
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
