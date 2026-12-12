using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using MySqlConnector;
using TaskFlow.DataAccess.DbContexts;
using TaskFlow.DataAccess.Migrations;
using TaskFlow.Tests.Fixtures;

namespace TaskFlow.Tests.DataAccess
{
    // f12 §8.2 / §8.3: M1 -> M2 -> M3 step by step, Up and Down, on ONE
    // scratch database, mydb_f12migration_test (approved by the user, Gate A
    // Q7, after Gate D2). It lives on the fixture's MySQL server (same
    // connection string, only the database name differs) and never touches
    // mydb or mydb_test data. Every test creates it from nothing, drops it
    // in a finally block and checks that it is gone; class cleanup drops it
    // again. Rows are inserted with raw SQL because the model is at M3 while
    // the schema is held at an earlier step.
    //
    // It also proves the two claims that were only reasoning before: M3's
    // Down (DROP FOREIGN KEY + DROP INDEX + MODIFY in one ALTER) runs on this
    // MySQL version, and M2's Down guard (a CHECK on a TEMPORARY table)
    // refuses and changes nothing.
    [Collection(DatabaseCollection.Name)]
    public class F12MigrationStepTests(DatabaseFixture fixture) : IAsyncLifetime
    {
        private const string ScratchDatabase = "mydb_f12migration_test";
        private const string M1 = "20261211141409_AddProjects";
        private const string M2 = "20261211142448_BackfillDefaultProject";
        private const string M3 = "20261211142551_RequireTaskProjectId";
        private const string ProjectIdNullable = "SELECT `IS_NULLABLE` FROM information_schema.COLUMNS WHERE `TABLE_SCHEMA` = DATABASE() AND `TABLE_NAME` = 'Tasks' AND `COLUMN_NAME` = 'ProjectId'";
        private const string ForeignKeyCount = "SELECT COUNT(*) FROM information_schema.TABLE_CONSTRAINTS WHERE `TABLE_SCHEMA` = DATABASE() AND `CONSTRAINT_NAME` = 'FK_Tasks_Projects_ProjectId'";
        private const string IndexCount = "SELECT COUNT(DISTINCT `INDEX_NAME`) FROM information_schema.STATISTICS WHERE `TABLE_SCHEMA` = DATABASE() AND `TABLE_NAME` = 'Tasks' AND `INDEX_NAME` = 'IX_Tasks_ProjectId_IsDeleted_Status'";
        private const string TaskSnapshot = "SELECT GROUP_CONCAT(CONCAT_WS('|', `Id`, `Title`, IFNULL(`ProjectId`, 'null'), IFNULL(`AssigneeId`, 'null'), IFNULL(`ReviewerId`, 'null'), `IsDeleted`, `Version`, `UpdatedAt`) ORDER BY `Id` SEPARATOR ';') FROM `Tasks`";

        public Task InitializeAsync() => Task.CompletedTask;

        public async Task DisposeAsync()
        {
            await DropScratchAsync();
            Assert.False(await ScratchExistsAsync());
        }

        // Dev shape: a Manager, a Member, a deactivated Member, an Admin, a
        // live task, a soft-deleted task and a task held and reviewed by the
        // Admin. The whole rollout chain and both rollbacks, on one database.
        [Fact]
        public async Task DevShape_FullChain_M1_Backfill_RerunIsANoOp_M3GuardRefusesThenPasses_M3Down_M2DownRefusesThenSucceeds()
        {
            try
            {
                await using var context = await CreateScratchAtAsync(M1);
                var manager = await InsertUserAsync(context, "m2-manager", 3);
                var member = await InsertUserAsync(context, "m2-member", 4);
                var deactivated = await InsertUserAsync(context, "m2-deactivated", 4, deactivated: true);
                var admin = await InsertUserAsync(context, "m2-admin", 1);
                await InsertTaskAsync(context, "live", assigneeId: member);
                await InsertTaskAsync(context, "deleted", isDeleted: true);
                await InsertTaskAsync(context, "admin-held", assigneeId: admin, reviewerId: admin);
                var tasksBefore = await ScalarAsync(context, "SELECT COUNT(*) FROM `Tasks`");

                // M2: Default, roles mapped, Admin excluded, every task moved
                // (soft-deleted included), Admin-held task untouched otherwise.
                await MigrateAsync(context, M2);

                Assert.Equal("Default", await StringAsync(context, "SELECT `Name` FROM `Projects` WHERE `Id` = 1"));
                Assert.Equal(1L, await ScalarAsync(context, "SELECT COUNT(*) FROM `Projects`"));
                Assert.Equal(1L, await ScalarAsync(context, $"SELECT `Role` FROM `ProjectMembers` WHERE `ProjectId` = 1 AND `UserId` = {manager}"));
                Assert.Equal(2L, await ScalarAsync(context, $"SELECT `Role` FROM `ProjectMembers` WHERE `ProjectId` = 1 AND `UserId` = {member}"));
                Assert.Equal(2L, await ScalarAsync(context, $"SELECT `Role` FROM `ProjectMembers` WHERE `ProjectId` = 1 AND `UserId` = {deactivated}"));
                Assert.Equal(0L, await ScalarAsync(context, $"SELECT COUNT(*) FROM `ProjectMembers` WHERE `UserId` = {admin}"));
                Assert.Equal(0L, await ScalarAsync(context, "SELECT COUNT(*) FROM `Tasks` WHERE `ProjectId` IS NULL"));
                Assert.Equal(tasksBefore, await ScalarAsync(context, "SELECT COUNT(*) FROM `Tasks` WHERE `ProjectId` = 1"));
                Assert.Equal(1L, await ScalarAsync(context, "SELECT COUNT(*) FROM `Tasks` WHERE `ProjectId` = 1 AND `IsDeleted` = 1"));
                Assert.Equal(1L, await ScalarAsync(context, $"SELECT COUNT(*) FROM `Tasks` WHERE `Title` = 'admin-held' AND `AssigneeId` = {admin} AND `ReviewerId` = {admin}"));
                Assert.Equal(1L, await ScalarAsync(context, "SELECT COUNT(*) FROM `ProjectHistories` WHERE `ProjectId` = 1 AND `Event` = 1 AND `ActorUserId` IS NULL AND `ToValue` = 'Default'"));

                // M2 a second time (its own Up SQL, statement by statement):
                // 0 rows changed, nothing different afterwards.
                var afterFirstRun = await StateAsync(context);
                var rerunRows = 0;
                foreach (var operation in new BackfillDefaultProject().UpOperations.OfType<SqlOperation>())
                {
                    rerunRows += await context.Database.ExecuteSqlRawAsync(operation.Sql);
                }

                Assert.Equal(0, rerunRows);
                Assert.Equal(afterFirstRun, await StateAsync(context));

                // M3 with a NULL-ProjectId row: the guard refuses and the
                // table is left exactly as it was.
                await InsertTaskAsync(context, "orphan");
                var tableBefore = await ShowCreateTasksAsync(context);
                var rowsBefore = await StringAsync(context, TaskSnapshot);

                var refused = await Assert.ThrowsAsync<MySqlException>(() => MigrateAsync(context, M3));

                Assert.Contains("F12 M3: 1 tasks have no project", refused.Message);
                Assert.Equal(tableBefore, await ShowCreateTasksAsync(context));
                Assert.Equal(rowsBefore, await StringAsync(context, TaskSnapshot));
                Assert.Equal(0L, await ScalarAsync(context, $"SELECT COUNT(*) FROM `__EFMigrationsHistory` WHERE `MigrationId` = '{M3}'"));

                // Fix the row, then M3 passes: NOT NULL, FK and index in place.
                await context.Database.ExecuteSqlRawAsync("UPDATE `Tasks` SET `ProjectId` = 1 WHERE `ProjectId` IS NULL");
                await MigrateAsync(context, M3);

                Assert.Equal("NO", await StringAsync(context, ProjectIdNullable));
                Assert.Equal(1L, await ScalarAsync(context, ForeignKeyCount));
                Assert.Equal(1L, await ScalarAsync(context, IndexCount));

                // M3 Down: the one ALTER (DROP FOREIGN KEY + DROP INDEX +
                // MODIFY) runs on this server; values stay.
                await MigrateAsync(context, M2);

                Assert.Equal("YES", await StringAsync(context, ProjectIdNullable));
                Assert.Equal(0L, await ScalarAsync(context, ForeignKeyCount));
                Assert.Equal(0L, await ScalarAsync(context, IndexCount));
                Assert.Equal(0L, await ScalarAsync(context, "SELECT COUNT(*) FROM `Tasks` WHERE `ProjectId` IS NULL"));

                // M2 Down while a second project exists: the CHECK on the
                // TEMPORARY table refuses, and nothing changes.
                await context.Database.ExecuteSqlRawAsync(
                    "INSERT INTO `Projects` (`Name`, `Version`, `IsDeleted`, `CreatedBy`, `CreatedAt`, `UpdatedBy`, `UpdatedAt`) VALUES ('Other', UUID(), 0, 0, UTC_TIMESTAMP(6), 0, UTC_TIMESTAMP(6))");
                var beforeRefusal = await StateAsync(context);

                var downRefused = await Assert.ThrowsAsync<MySqlException>(() => MigrateAsync(context, M1));

                Assert.Contains("F12_M2_down_refused_projects_in_use", downRefused.Message);
                Assert.Equal(beforeRefusal, await StateAsync(context));
                Assert.Equal(1L, await ScalarAsync(context, $"SELECT COUNT(*) FROM `__EFMigrationsHistory` WHERE `MigrationId` = '{M2}'"));

                // Only Default left: M2 Down succeeds and undoes the backfill.
                await context.Database.ExecuteSqlRawAsync("DELETE FROM `Projects` WHERE `Id` <> 1");
                await MigrateAsync(context, M1);

                Assert.Equal(0L, await ScalarAsync(context, "SELECT COUNT(*) FROM `Projects`"));
                Assert.Equal(0L, await ScalarAsync(context, "SELECT COUNT(*) FROM `ProjectMembers`"));
                Assert.Equal(0L, await ScalarAsync(context, "SELECT COUNT(*) FROM `ProjectHistories`"));
                Assert.Equal(tasksBefore + 1, await ScalarAsync(context, "SELECT COUNT(*) FROM `Tasks` WHERE `ProjectId` IS NULL"));
                Assert.Equal(0L, await ScalarAsync(context, $"SELECT COUNT(*) FROM `__EFMigrationsHistory` WHERE `MigrationId` = '{M2}'"));
            }
            finally
            {
                await DropScratchAsync();
                Assert.False(await ScratchExistsAsync());
            }
        }

        // Empty shape (no task, no Manager/Member user; only what the
        // migrations seed): M2 creates nothing (Q18), M3 and both Downs pass.
        [Fact]
        public async Task EmptyShape_M2CreatesNothing_M3Passes_AndBothDownsSucceed()
        {
            try
            {
                await using var context = await CreateScratchAtAsync(M1);

                await MigrateAsync(context, M2);

                Assert.Equal(0L, await ScalarAsync(context, "SELECT COUNT(*) FROM `Projects`"));
                Assert.Equal(0L, await ScalarAsync(context, "SELECT COUNT(*) FROM `ProjectMembers`"));
                Assert.Equal(0L, await ScalarAsync(context, "SELECT COUNT(*) FROM `ProjectHistories`"));

                await MigrateAsync(context, M3);
                Assert.Equal("NO", await StringAsync(context, ProjectIdNullable));

                await MigrateAsync(context, M1);
                Assert.Equal("YES", await StringAsync(context, ProjectIdNullable));
                Assert.Equal(0L, await ScalarAsync(context, ForeignKeyCount));
            }
            finally
            {
                await DropScratchAsync();
                Assert.False(await ScratchExistsAsync());
            }
        }

        // A user holding Admin AND Manager is excluded (D6: lowest role is
        // Admin); a plain Member alongside still makes Default exist.
        [Fact]
        public async Task AdminPlusManagerShape_TheUserIsNotBackfilled()
        {
            try
            {
                await using var context = await CreateScratchAtAsync(M1);
                var adminAndManager = await InsertUserAsync(context, "m2-admin-manager", 1, extraRoleId: 3);
                var plainMember = await InsertUserAsync(context, "m2-plain-member", 4);

                await MigrateAsync(context, M2);

                Assert.Equal(0L, await ScalarAsync(context, $"SELECT COUNT(*) FROM `ProjectMembers` WHERE `UserId` = {adminAndManager}"));
                Assert.Equal(1L, await ScalarAsync(context, $"SELECT COUNT(*) FROM `ProjectMembers` WHERE `UserId` = {plainMember} AND `ProjectId` = 1"));
            }
            finally
            {
                await DropScratchAsync();
                Assert.False(await ScratchExistsAsync());
            }
        }

        // ---- Helpers ----

        // The fixture's connection with only the database name replaced.
        // Refuses anything but the one approved scratch name.
        private string ScratchConnectionString()
        {
            var builder = new MySqlConnectionStringBuilder(fixture.ConnectionString) { Database = ScratchDatabase, Pooling = false };
            var fixtureName = new MySqlConnectionStringBuilder(fixture.ConnectionString).Database;
            if (!builder.Database.EndsWith("_test", StringComparison.OrdinalIgnoreCase)
                || string.Equals(builder.Database, fixtureName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(builder.Database, "mydb", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("The F12 scratch database must end in '_test' and must be neither mydb nor the fixture's database.");
            }

            return builder.ConnectionString;
        }

        private MyDbContext CreateScratchContext() =>
            new(new DbContextOptionsBuilder<MyDbContext>()
                .UseMySql(ScratchConnectionString(), new MySqlServerVersion(new Version(8, 4, 0)))
                .Options, SystemDataScope.Instance);

        private async Task<MyDbContext> CreateScratchAtAsync(string target)
        {
            var context = CreateScratchContext();
            await context.Database.EnsureDeletedAsync();
            await MigrateAsync(context, target);

            // One open session for the whole test: LAST_INSERT_ID() and the
            // raw inserts must share it (pooling is off).
            await context.Database.OpenConnectionAsync();
            return context;
        }

        private async Task DropScratchAsync()
        {
            await using var context = CreateScratchContext();
            await context.Database.EnsureDeletedAsync();
        }

        // Asked on the fixture's own connection (mydb_test), read-only.
        private async Task<bool> ScratchExistsAsync()
        {
            await using var connection = new MySqlConnection(fixture.ConnectionString);
            await connection.OpenAsync();
            await using var command = new MySqlCommand("SELECT COUNT(*) FROM information_schema.SCHEMATA WHERE `SCHEMA_NAME` = @name", connection);
            command.Parameters.AddWithValue("@name", ScratchDatabase);
            return Convert.ToInt64(await command.ExecuteScalarAsync()) > 0;
        }

        private static Task MigrateAsync(MyDbContext context, string target) =>
            context.GetService<IMigrator>().MigrateAsync(target);

        private static async Task<string> StateAsync(MyDbContext context)
        {
            var projects = await StringAsync(context, "SELECT GROUP_CONCAT(CONCAT_WS('|', `Id`, `Name`, `Version`) ORDER BY `Id`) FROM `Projects`");
            var members = await StringAsync(context, "SELECT GROUP_CONCAT(CONCAT_WS('|', `ProjectId`, `UserId`, `Role`) ORDER BY `Id`) FROM `ProjectMembers`");
            var histories = await StringAsync(context, "SELECT GROUP_CONCAT(CONCAT_WS('|', `ProjectId`, `Event`, IFNULL(`ActorUserId`, 'null'), IFNULL(`ToValue`, 'null')) ORDER BY `Id`) FROM `ProjectHistories`");
            var tasks = await StringAsync(context, TaskSnapshot);
            return $"{projects}#{members}#{histories}#{tasks}";
        }

        private static async Task<string> ShowCreateTasksAsync(MyDbContext context)
        {
            var connection = await OpenAsync(context);
            await using var command = connection.CreateCommand();
            command.CommandText = "SHOW CREATE TABLE `Tasks`";
            await using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            return reader.GetString(1);
        }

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

        private static Task InsertTaskAsync(MyDbContext context, string title, bool isDeleted = false, long? assigneeId = null, long? reviewerId = null) =>
            context.Database.ExecuteSqlInterpolatedAsync($@"
                INSERT INTO `Tasks` (`Title`, `Status`, `Priority`, `IsOverdue`, `IsDeleted`, `AssigneeId`, `ReviewerId`, `Version`, `CreatedBy`, `CreatedAt`, `UpdatedBy`, `UpdatedAt`)
                VALUES ({title}, 0, 1, 0, {isDeleted}, {assigneeId}, {reviewerId}, UUID(), 0, UTC_TIMESTAMP(6), 0, UTC_TIMESTAMP(6))");

        private static async Task<long> ScalarAsync(MyDbContext context, string sql) =>
            Convert.ToInt64(await ReadScalarAsync(context, sql));

        private static async Task<string?> StringAsync(MyDbContext context, string sql)
        {
            var value = await ReadScalarAsync(context, sql);
            return value is DBNull ? null : value as string ?? (value is byte[] bytes ? System.Text.Encoding.UTF8.GetString(bytes) : value?.ToString());
        }

        private static async Task<object?> ReadScalarAsync(MyDbContext context, string sql)
        {
            var connection = await OpenAsync(context);
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            return await command.ExecuteScalarAsync();
        }

        private static async Task<System.Data.Common.DbConnection> OpenAsync(MyDbContext context)
        {
            var connection = context.Database.GetDbConnection();
            if (connection.State != System.Data.ConnectionState.Open)
            {
                await connection.OpenAsync();
            }

            return connection;
        }
    }
}
