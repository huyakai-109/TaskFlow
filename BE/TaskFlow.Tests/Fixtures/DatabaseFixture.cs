using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using MySqlConnector;
using TaskFlow.Common.Constants;
using TaskFlow.DataAccess.DbContexts;

namespace TaskFlow.Tests.Fixtures
{
    // Guards every test run against the real "mydb": this fixture may only
    // migrate and clean a database whose name ends with "_test".
    //
    // The single migrator for "mydb_test": every test class that touches the
    // database - directly, or indirectly by booting a TestWebApplicationFactory
    // host - must carry [Collection(DatabaseCollection.Name)] so it shares this
    // one instance and runs serially with every other class in the collection.
    // xUnit constructs a collection fixture once, before any test in that
    // collection runs, so InitializeAsync's migration always completes first.
    // Program.cs skips its own startup migration under the "Testing"
    // environment for the same reason: two migrators racing to CREATE DATABASE
    // concurrently is what broke CI ("Can't create database 'mydb_test';
    // database exists") - a class left out of this collection (or an app host
    // that migrates on its own) reintroduces that race.
    public class DatabaseFixture : IAsyncLifetime
    {
        private static readonly MySqlServerVersion ServerVersion = new(new Version(8, 4, 0));

        public string ConnectionString { get; }

        public DatabaseFixture()
        {
            var configuration = new ConfigurationBuilder()
                .SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile("appsettings.Testing.json", optional: false)
                .AddEnvironmentVariables()
                .Build();

            ConnectionString = configuration.GetSection(ConfigKeys.Databases.MainDb).Value
                ?? throw new InvalidOperationException("Test database connection string is not configured.");

            EnsureTestDatabase(ConnectionString);
        }

        public async Task InitializeAsync()
        {
            await using var context = CreateContext();
            await context.Database.MigrateAsync();
            await TestProjects.EnsureDefaultAsync(context);
        }

        public Task DisposeAsync()
        {
            return Task.CompletedTask;
        }

        // f12 PR2 Gate D2: the interceptor overload lets a race test act at an
        // exact point between two commands of the code under test
        // (CommandHookInterceptor), with no sleeps.
        public MyDbContext CreateContext(params IInterceptor[] interceptors)
        {
            var options = new DbContextOptionsBuilder<MyDbContext>()
                .UseMySql(ConnectionString, ServerVersion)
                .AddInterceptors(interceptors)
                .Options;

            return new MyDbContext(options, SystemDataScope.Instance);
        }

        // Deletes rows from the given tables so tests don't depend on run order
        // or on data left behind by another test.
        public async Task ResetTablesAsync(params string[] tableNames)
        {
            EnsureTestDatabase(ConnectionString);

            await using var context = CreateContext();
            foreach (var tableName in tableNames)
            {
                // Table names come only from hardcoded literals passed by tests in this
                // project, never from external input, so string composition is safe here;
                // identifiers can't be passed as SQL parameters.
#pragma warning disable EF1002
                await context.Database.ExecuteSqlRawAsync($"DELETE FROM `{tableName}`");
#pragma warning restore EF1002
            }

            // f12 PR2: a reset that clears Tasks also clears every project
            // except Default (its members and history too), so projects a test
            // created do not leak into the next one. Default and its members
            // stay: users are never reset, and their membership goes with them.
            if (tableNames.Contains("Tasks"))
            {
                var defaultId = ProjectConstants.DefaultProjectId;
                await context.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM `ProjectHistories` WHERE `ProjectId` <> {defaultId}");
                await context.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM `ProjectMembers` WHERE `ProjectId` <> {defaultId}");
                await context.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM `Projects` WHERE `Id` <> {defaultId}");
                await TestProjects.EnsureDefaultAsync(context);
            }
        }

        private static void EnsureTestDatabase(string connectionString)
        {
            var databaseName = new MySqlConnectionStringBuilder(connectionString).Database;

            if (string.IsNullOrEmpty(databaseName) || !databaseName.EndsWith("_test", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"Refusing to migrate or clean database '{databaseName}': the test fixture only operates " +
                    "on a database whose name ends with '_test'. This guard protects 'mydb' from test runs.");
            }
        }
    }

    [CollectionDefinition(Name)]
    public class DatabaseCollection : ICollectionFixture<DatabaseFixture>
    {
        public const string Name = "Database";
    }
}
