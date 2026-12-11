using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using MySqlConnector;
using TaskFlow.DataAccess.DbContexts;
using TaskFlow.Tests.Fixtures;

namespace TaskFlow.Tests.DataAccess
{
    // f12 §8.2 / PR2 Gate C: M1 -> M2 -> M3 step by step, Up and Down, on a
    // SCRATCH database - never mydb, never mydb_test (whose fixture always
    // migrates to the latest). Every test is skipped until the user approves
    // the scratch database (Gate A Q7, on hold). Remove the Skip only when told.
    //
    // The scratch database comes from "F12Scratch:ConnectionString"
    // (appsettings.Testing.json or the environment); its name must end in
    // "_test" and differ from the fixture's database. Rows are inserted with
    // raw SQL because the model is at M3 while the schema is held at M1.
    [Collection(DatabaseCollection.Name)]
    public class F12MigrationStepTests(DatabaseFixture fixture)
    {
        private const string SkipReason = "Awaiting scratch-database approval";
        private const string M1 = "20261211141409_AddProjects";
        private const string M2 = "20261211142448_BackfillDefaultProject";
        private const string M3 = "20261211142551_RequireTaskProjectId";

        [Fact(Skip = SkipReason)]
        public async Task M2_Up_AdminOnly_CreatesNoProjectAndNoMembers()
        {
            await using var context = await ResetScratchToAsync(M1);

            await MigrateAsync(context, M2);

            Assert.Equal(0L, await ScalarAsync(context, "SELECT COUNT(*) FROM `Projects`"));
            Assert.Equal(0L, await ScalarAsync(context, "SELECT COUNT(*) FROM `ProjectMembers`"));
            Assert.Equal(0L, await ScalarAsync(context, "SELECT COUNT(*) FROM `ProjectHistories`"));
        }

        [Fact(Skip = SkipReason)]
        public async Task M2_Up_DevShape_CreatesDefault_MapsRoles_BackfillsEveryTask_WritesOneCreatedRow()
        {
            await using var context = await ResetScratchToAsync(M1);
            var manager = await InsertUserAsync(context, "m2-manager", 3);
            var member = await InsertUserAsync(context, "m2-member", 4);
            var deactivated = await InsertUserAsync(context, "m2-deactivated", 4, deactivated: true);
            await InsertTaskAsync(context, "live");
            await InsertTaskAsync(context, "deleted", isDeleted: true);

            await MigrateAsync(context, M2);

            Assert.Equal("Default", await StringAsync(context, "SELECT `Name` FROM `Projects` WHERE `Id` = 1"));
            Assert.Equal(1L, await ScalarAsync(context, $"SELECT `Role` FROM `ProjectMembers` WHERE `ProjectId` = 1 AND `UserId` = {manager}"));
            Assert.Equal(2L, await ScalarAsync(context, $"SELECT `Role` FROM `ProjectMembers` WHERE `ProjectId` = 1 AND `UserId` = {member}"));
            Assert.Equal(2L, await ScalarAsync(context, $"SELECT `Role` FROM `ProjectMembers` WHERE `ProjectId` = 1 AND `UserId` = {deactivated}"));
            Assert.Equal(0L, await ScalarAsync(context, "SELECT COUNT(*) FROM `Tasks` WHERE `ProjectId` IS NULL"));
            Assert.Equal(1L, await ScalarAsync(context, "SELECT COUNT(*) FROM `ProjectHistories` WHERE `ProjectId` = 1 AND `Event` = 1 AND `ActorUserId` IS NULL AND `ToValue` = 'Default'"));
        }

        [Fact(Skip = SkipReason)]
        public async Task M2_Up_UserHoldingAdminAndAnotherRole_IsExcluded()
        {
            await using var context = await ResetScratchToAsync(M1);
            var adminAndManager = await InsertUserAsync(context, "m2-admin-manager", 1, extraRoleId: 3);
            await InsertUserAsync(context, "m2-plain-member", 4);

            await MigrateAsync(context, M2);

            Assert.Equal(0L, await ScalarAsync(context, $"SELECT COUNT(*) FROM `ProjectMembers` WHERE `UserId` = {adminAndManager}"));
        }

        [Fact(Skip = SkipReason)]
        public async Task M2_Down_RefusesWhileAnotherProjectExists_AndChangesNothing()
        {
            await using var context = await ResetScratchToAsync(M1);
            await InsertUserAsync(context, "m2-down-member", 4);
            await MigrateAsync(context, M2);
            await context.Database.ExecuteSqlRawAsync(
                "INSERT INTO `Projects` (`Name`, `Version`, `IsDeleted`, `CreatedBy`, `CreatedAt`, `UpdatedBy`, `UpdatedAt`) VALUES ('Other', UUID(), 0, 0, UTC_TIMESTAMP(6), 0, UTC_TIMESTAMP(6))");

            var refused = await Assert.ThrowsAsync<MySqlException>(() => MigrateAsync(context, M1));

            Assert.Contains("F12_M2_down_refused_projects_in_use", refused.Message);
            Assert.Equal(2L, await ScalarAsync(context, "SELECT COUNT(*) FROM `Projects`"));
            Assert.Equal(1L, await ScalarAsync(context, $"SELECT COUNT(*) FROM `__EFMigrationsHistory` WHERE `MigrationId` = '{M2}'"));
        }

        [Fact(Skip = SkipReason)]
        public async Task M3_Up_RefusesWhileATaskHasNoProject()
        {
            await using var context = await ResetScratchToAsync(M2);
            await InsertTaskAsync(context, "orphan");

            var refused = await Assert.ThrowsAsync<MySqlException>(() => MigrateAsync(context, M3));

            Assert.Contains("F12 M3: 1 tasks have no project", refused.Message);
            Assert.Equal("YES", await StringAsync(context, "SELECT `IS_NULLABLE` FROM information_schema.COLUMNS WHERE `TABLE_SCHEMA` = DATABASE() AND `TABLE_NAME` = 'Tasks' AND `COLUMN_NAME` = 'ProjectId'"));
        }

        [Fact(Skip = SkipReason)]
        public async Task M3_Down_DropsForeignKeyAndIndex_AndMakesColumnNullable_InOneAlter()
        {
            await using var context = await ResetScratchToAsync(M3);

            await MigrateAsync(context, M2);

            Assert.Equal("YES", await StringAsync(context, "SELECT `IS_NULLABLE` FROM information_schema.COLUMNS WHERE `TABLE_SCHEMA` = DATABASE() AND `TABLE_NAME` = 'Tasks' AND `COLUMN_NAME` = 'ProjectId'"));
            Assert.Equal(0L, await ScalarAsync(context, "SELECT COUNT(*) FROM information_schema.TABLE_CONSTRAINTS WHERE `TABLE_SCHEMA` = DATABASE() AND `CONSTRAINT_NAME` = 'FK_Tasks_Projects_ProjectId'"));
            Assert.Equal(0L, await ScalarAsync(context, "SELECT COUNT(*) FROM information_schema.STATISTICS WHERE `TABLE_SCHEMA` = DATABASE() AND `INDEX_NAME` = 'IX_Tasks_ProjectId_IsDeleted_Status'"));
        }

        // ---- Helpers ----

        private async Task<MyDbContext> ResetScratchToAsync(string target)
        {
            var connectionString = ScratchConnectionString();
            var context = new MyDbContext(new DbContextOptionsBuilder<MyDbContext>()
                .UseMySql(connectionString, new MySqlServerVersion(new Version(8, 4, 0)))
                .Options, SystemDataScope.Instance);

            await context.Database.EnsureDeletedAsync();
            await MigrateAsync(context, target);
            return context;
        }

        private string ScratchConnectionString()
        {
            var configuration = new ConfigurationBuilder()
                .SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile("appsettings.Testing.json", optional: false)
                .AddEnvironmentVariables()
                .Build();

            var connectionString = configuration["F12Scratch:ConnectionString"]
                ?? throw new InvalidOperationException("F12Scratch:ConnectionString is not configured.");

            var scratchName = new MySqlConnectionStringBuilder(connectionString).Database;
            var fixtureName = new MySqlConnectionStringBuilder(fixture.ConnectionString).Database;
            if (string.IsNullOrEmpty(scratchName)
                || !scratchName.EndsWith("_test", StringComparison.OrdinalIgnoreCase)
                || string.Equals(scratchName, fixtureName, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("The F12 scratch database must end in '_test' and must not be the fixture's database.");
            }

            return connectionString;
        }

        private static Task MigrateAsync(MyDbContext context, string target) =>
            context.GetService<IMigrator>().MigrateAsync(target);

        private static async Task<long> InsertUserAsync(MyDbContext context, string userName, long roleId, long? extraRoleId = null, bool deactivated = false)
        {
            await context.Database.ExecuteSqlInterpolatedAsync($@"
                INSERT INTO `Users` (`UserName`, `NormalizedUserName`, `EmailConfirmed`, `PhoneNumberConfirmed`, `TwoFactorEnabled`, `LockoutEnabled`, `AccessFailedCount`, `MustChangePassword`, `IsDeleted`, `DeactivatedAt`, `CreatedBy`, `CreatedAt`, `UpdatedBy`, `UpdatedAt`)
                VALUES ({userName}, {userName.ToUpperInvariant()}, 1, 0, 0, 1, 0, 0, 0, {(deactivated ? DateTimeOffset.UtcNow : null)}, 0, UTC_TIMESTAMP(6), 0, UTC_TIMESTAMP(6))");
            var userId = await ScalarAsync(context, "SELECT LAST_INSERT_ID()");

            foreach (var role in new[] { roleId }.Concat(extraRoleId.HasValue ? [extraRoleId.Value] : Array.Empty<long>()))
            {
                await context.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO `UserRoles` (`UserId`, `RoleId`, `CreatedBy`, `CreatedAt`, `UpdatedBy`, `UpdatedAt`) VALUES ({userId}, {role}, 0, UTC_TIMESTAMP(6), 0, UTC_TIMESTAMP(6))");
            }

            return userId;
        }

        private static Task InsertTaskAsync(MyDbContext context, string title, bool isDeleted = false) =>
            context.Database.ExecuteSqlInterpolatedAsync($@"
                INSERT INTO `Tasks` (`Title`, `Status`, `Priority`, `IsOverdue`, `IsDeleted`, `Version`, `CreatedBy`, `CreatedAt`, `UpdatedBy`, `UpdatedAt`)
                VALUES ({title}, 0, 1, 0, {isDeleted}, UUID(), 0, UTC_TIMESTAMP(6), 0, UTC_TIMESTAMP(6))");

        private static async Task<long> ScalarAsync(MyDbContext context, string sql)
        {
            var value = await ReadScalarAsync(context, sql);
            return Convert.ToInt64(value);
        }

        private static async Task<string?> StringAsync(MyDbContext context, string sql)
        {
            var value = await ReadScalarAsync(context, sql);
            return value as string;
        }

        private static async Task<object?> ReadScalarAsync(MyDbContext context, string sql)
        {
            var connection = context.Database.GetDbConnection();
            if (connection.State != System.Data.ConnectionState.Open)
            {
                await connection.OpenAsync();
            }

            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            return await command.ExecuteScalarAsync();
        }
    }
}
