using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Api.Models.Responses.Auth;
using TaskFlow.Api.Models.Responses.Base;
using TaskFlow.Api.Models.Responses.Tasks;
using TaskFlow.Common.Constants.Messages;
using TaskFlow.Common.Enums;
using TaskFlow.DataAccess.Entities;
using TaskFlow.Tests.Fixtures;

namespace TaskFlow.Tests.Http
{
    // Slice 1.1: POST /tasks and GET /tasks/{id}. Exercises F01 AC18 (Backlog),
    // AC24, AC26, and F04 AC1 (plus the DB-level substance of AC17/AC21, since
    // the history read endpoint itself lands in slice 1.4).
    [Collection(DatabaseCollection.Name)]
    public class TasksControllerTests : IClassFixture<TestWebApplicationFactory>, IAsyncLifetime
    {
        private const string TestPassword = "Slice1Test@12345";

        // Program.cs registers JsonStringEnumConverter globally for the real
        // app; HttpClient's ReadFromJsonAsync doesn't pick that up on its own,
        // so responses carrying an enum (Status, Priority) need it mirrored here.
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() },
        };

        private readonly TestWebApplicationFactory _factory;
        private readonly DatabaseFixture _dbFixture;

        public TasksControllerTests(TestWebApplicationFactory factory, DatabaseFixture dbFixture)
        {
            _factory = factory;
            _dbFixture = dbFixture;
        }

        public Task InitializeAsync()
        {
            // Never reset Users/UserRoles/UserTokens here: they hold the
            // migration-seeded admin and other tests' fixtures within the same
            // shared "mydb_test" database (DatabaseCollection runs serially).
            // Each test below creates its own uniquely-named user instead.
            return _dbFixture.ResetTablesAsync("TimeEntries", "TaskHistories", "TaskNotifications", "Tasks");
        }

        public Task DisposeAsync() => Task.CompletedTask;

        [Fact]
        public async Task Create_ReturnsBacklogTask_WithOneCreatedHistoryEntry_WhenRequestIsValid()
        {
            // Arrange
            var (client, userId) = await CreateAuthenticatedClientAsync("Member");

            // Act - f01-workflow.md Revision R2, D13: a Member omits
            // priority/dueDate entirely; the task defaults to Normal.
            var response = await client.PostAsJsonAsync("api/v1/tasks", new
            {
                title = "Fix the login redirect",
            });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

            // Assert - response shape (F01 AC18 Backlog case)
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(body!.Success);
            Assert.Equal(TaskWorkflowStatus.Backlog, body.Result!.Status);
            Assert.NotEqual(Guid.Empty, body.Result.Version);
            var allowed = Assert.Single(body.Result.AllowedTransitions);
            Assert.Equal("Todo", allowed.Status);
            Assert.Equal("Move", allowed.Operation);

            // Assert - F04 AC1/AC17/AC21 (DB-level): exactly one Created entry,
            // its structured fields correct.
            await using var context = _dbFixture.CreateContext();
            var historyEntries = await context.Set<TaskHistory>()
                .Where(h => h.TaskId == body.Result.Id)
                .ToListAsync();

            var entry = Assert.Single(historyEntries);
            Assert.Equal(TaskHistoryEvent.Created, entry.Event);
            Assert.Equal(userId, entry.ActorUserId);
            Assert.Null(entry.FromValue);
            Assert.Null(entry.ToValue);
        }

        [Fact]
        public async Task Create_Refuses_WhenDueDateIsInThePast()
        {
            // Arrange - Manager/Admin (PlanTasks) may supply a due date at all.
            var (client, _) = await CreateAuthenticatedClientAsync("Manager");

            // Act
            var response = await client.PostAsJsonAsync("api/v1/tasks", new
            {
                title = "Backdated task",
                priority = "Normal",
                dueDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)),
            });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

            // Assert
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.False(body!.Success);
            Assert.Equal(TaskControllerMS.Create.DueDateInPast, body.ErrorCode);

            await using var context = _dbFixture.CreateContext();
            Assert.False(await context.Set<TaskFlow.DataAccess.Entities.TaskItem>().AnyAsync(t => t.Title == "Backdated task"));
        }

        [Fact]
        public async Task Create_Refuses_WhenAssigneeDoesNotExist()
        {
            // Arrange - Manager (PlanTasks, AssignAnyone) so priority and a
            // third-party assigneeId are both permitted, isolating the
            // AssigneeNotFound check under test.
            var (client, _) = await CreateAuthenticatedClientAsync("Manager");

            // Act
            var response = await client.PostAsJsonAsync("api/v1/tasks", new
            {
                title = "Assign to nobody",
                priority = "Normal",
                assigneeId = 999_999,
            });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

            // Assert
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.False(body!.Success);
            Assert.Equal(TaskControllerMS.Create.AssigneeNotFound, body.ErrorCode);
        }

        [Fact]
        public async Task Create_ReturnsShapeError_WhenPriorityIsOutOfRange()
        {
            // Arrange
            var (client, _) = await CreateAuthenticatedClientAsync("Member");

            using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/tasks")
            {
                Content = JsonContent.Create(new { title = "Bad priority", priority = 999 })
            };

            // Act
            var response = await client.SendAsync(request);
            var body = await response.Content.ReadFromJsonAsync<ExecutionRes>();

            // Assert - AC15-style: refused at the boundary, before any business rule.
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.False(body!.Success);
            Assert.NotEmpty(body.Validates!);
        }

        [Fact]
        public async Task Create_Refuses_WhenMemberSuppliesPriority()
        {
            // f01-workflow.md Revision R2, D13/AC35: refused, not silently
            // dropped, and nothing is created.
            var (client, _) = await CreateAuthenticatedClientAsync("Member");

            var response = await client.PostAsJsonAsync("api/v1/tasks", new { title = "Member sets priority", priority = "Urgent" });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(TaskControllerMS.Create.PlanningNotPermitted, body!.ErrorCode);

            await using var context = _dbFixture.CreateContext();
            Assert.False(await context.Set<TaskFlow.DataAccess.Entities.TaskItem>().AnyAsync(t => t.Title == "Member sets priority"));
        }

        [Fact]
        public async Task Create_Refuses_WhenMemberSuppliesDueDate()
        {
            // AC35
            var (client, _) = await CreateAuthenticatedClientAsync("Member");

            var response = await client.PostAsJsonAsync("api/v1/tasks", new { title = "Member sets due date", dueDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(5)) });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(TaskControllerMS.Create.PlanningNotPermitted, body!.ErrorCode);
        }

        [Fact]
        public async Task Create_Allows_WhenMemberOmitsPlanningFields_DefaultsToNormalWithNoDueDate()
        {
            // AC35 happy path
            var (client, _) = await CreateAuthenticatedClientAsync("Member");

            var response = await client.PostAsJsonAsync("api/v1/tasks", new { title = "Member plain create" });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

            Assert.True(response.IsSuccessStatusCode && body!.Success, body?.ErrorCode);
            Assert.Equal(TaskPriority.Normal, body.Result!.Priority);
            Assert.Null(body.Result.DueDate);
        }

        [Fact]
        public async Task Create_Allows_WhenManagerSuppliesPriorityAndDueDate()
        {
            // Regression: Manager/Admin (PlanTasks) are unaffected.
            var (client, _) = await CreateAuthenticatedClientAsync("Manager");

            var response = await client.PostAsJsonAsync("api/v1/tasks", new
            {
                title = "Manager plans ahead",
                priority = "Urgent",
                dueDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(5)),
            });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

            Assert.True(response.IsSuccessStatusCode && body!.Success, body?.ErrorCode);
            Assert.Equal(TaskPriority.Urgent, body.Result!.Priority);
        }

        [Fact]
        public async Task Create_Refuses_WhenMemberAssignsToSomeoneElse()
        {
            // D12: AssignTasks (every role) on create covers self/null only.
            var (client, _) = await CreateAuthenticatedClientAsync("Member");
            var (_, otherUserId) = await CreateAuthenticatedClientAsync("Member");

            var response = await client.PostAsJsonAsync("api/v1/tasks", new { title = "Assign to someone else", assigneeId = otherUserId });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(TaskControllerMS.Create.AssigneeNotPermitted, body!.ErrorCode);
        }

        [Fact]
        public async Task Create_Allows_WhenMemberAssignsToSelf()
        {
            var (client, userId) = await CreateAuthenticatedClientAsync("Member");

            var response = await client.PostAsJsonAsync("api/v1/tasks", new { title = "Self-assigned task", assigneeId = userId });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

            Assert.True(response.IsSuccessStatusCode && body!.Success, body?.ErrorCode);
            Assert.Equal(userId, body.Result!.Assignee!.Id);
        }

        [Fact]
        public async Task Create_Refuses_WhenCallerIsNotAMemberOfDefault()
        {
            // Arrange - a user in no role is in no project (f12 PR2: CreateTasks
            // is a project-role permission; the compat create is Default's).
            var (client, _) = await CreateAuthenticatedClientAsync(role: null);

            // Act
            var response = await client.PostAsJsonAsync("api/v1/tasks", new { title = "Should be forbidden", priority = "Normal" });
            var body = await response.Content.ReadFromJsonAsync<ExecutionRes>();

            // Assert (AC25; f12 Gate A Q3/Q10: not-found instead of 403)
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(TaskControllerMS.Create.ProjectNotFound, body!.ErrorCode);
        }

        [Fact]
        public async Task Create_Refuses_WhenCallerIsUnauthenticated()
        {
            // Arrange
            var client = _factory.CreateClient();

            // Act
            var response = await client.PostAsJsonAsync("api/v1/tasks", new { title = "Should be unauthorised" });

            // Assert (AC26-equivalent for Create)
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        [Fact]
        public async Task Get_ReturnsTaskDetail_WithAllowedTransitions()
        {
            // Arrange
            var (client, _) = await CreateAuthenticatedClientAsync("Manager");
            var createResponse = await client.PostAsJsonAsync("api/v1/tasks", new { title = "Readable task", priority = "High" });
            var created = (await createResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions))!.Result!;

            // Act
            var response = await client.GetAsync($"api/v1/tasks/{created.Id}");
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

            // Assert
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(body!.Success);
            Assert.Equal(created.Id, body.Result!.Id);
            Assert.Equal(TaskPriority.High, body.Result.Priority);
            var allowed = Assert.Single(body.Result.AllowedTransitions);
            Assert.Equal("Todo", allowed.Status);
        }

        [Fact]
        public async Task Get_ReportsCanAssignOthers_TrueForManagers_FalseForMember()
        {
            // f01-workflow.md Revision R2 wire changes: canAssignOthers on
            // the detail shape (caller holds AssignAnyone, status not in
            // {Review, Done}).
            var (manager, _) = await CreateAuthenticatedClientAsync("Manager");
            var (admin, _) = await CreateAuthenticatedClientAsync("Manager");
            var (member, _) = await CreateAuthenticatedClientAsync("Member");

            var createResponse = await manager.PostAsJsonAsync("api/v1/tasks", new { title = "Shared task for canAssignOthers" });
            var created = (await createResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions))!.Result!;

            var managerBody = (await (await manager.GetAsync($"api/v1/tasks/{created.Id}")).Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions))!;
            Assert.True(managerBody.Result!.CanAssignOthers);

            var adminBody = (await (await admin.GetAsync($"api/v1/tasks/{created.Id}")).Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions))!;
            Assert.True(adminBody.Result!.CanAssignOthers);

            var memberBody = (await (await member.GetAsync($"api/v1/tasks/{created.Id}")).Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions))!;
            Assert.False(memberBody.Result!.CanAssignOthers);
        }

        [Fact]
        public async Task Get_Refuses_WhenTaskDoesNotExist()
        {
            // Arrange
            var (client, _) = await CreateAuthenticatedClientAsync("Member");

            // Act
            var response = await client.GetAsync("api/v1/tasks/999999");
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

            // Assert (AC24)
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(TaskControllerMS.Get.NotFound, body!.ErrorCode);
        }

        [Fact]
        public async Task Get_Refuses_WhenTaskIsSoftDeleted()
        {
            // Arrange
            var (client, _) = await CreateAuthenticatedClientAsync("Member");
            var createResponse = await client.PostAsJsonAsync("api/v1/tasks", new { title = "Will be deleted" });
            var created = (await createResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions))!.Result!;

            await using (var context = _dbFixture.CreateContext())
            {
                var entity = await context.Set<TaskFlow.DataAccess.Entities.TaskItem>().IgnoreQueryFilters().SingleAsync(t => t.Id == created.Id);
                entity.IsDeleted = true;
                await context.SaveChangesAsync();
            }

            // Act (AC24: soft-deleted included)
            var response = await client.GetAsync($"api/v1/tasks/{created.Id}");
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

            // Assert
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(TaskControllerMS.Get.NotFound, body!.ErrorCode);
        }

        [Fact]
        public async Task Get_Refuses_WhenCallerIsUnauthenticated()
        {
            // Arrange
            var client = _factory.CreateClient();

            // Act
            var response = await client.GetAsync("api/v1/tasks/1");

            // Assert (AC26)
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        [Fact]
        public async Task Get_Refuses_WhenCallerIsNotAProjectMember()
        {
            // Arrange
            var (client, _) = await CreateAuthenticatedClientAsync(role: null);

            // Act
            var response = await client.GetAsync("api/v1/tasks/1");
            var body = await response.Content.ReadFromJsonAsync<ExecutionRes>();

            // Assert (F04 AC14 / F01 AC25-equivalent for reads; f12 Gate A
            // Q10: a non-member gets the not-found, not a 403)
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(TaskControllerMS.Get.NotFound, body!.ErrorCode);
        }

        private async Task<(HttpClient Client, long UserId)> CreateAuthenticatedClientAsync(string? role)
        {
            var userName = $"slice11-{Guid.NewGuid():N}";
            long newUserId;

            using (var scope = _factory.Services.CreateScope())
            {
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
                var user = new User
                {
                    UserName = userName,
                    Email = $"{userName}@taskflow.test",
                    EmailConfirmed = true,
                    LockoutEnabled = true,
                };

                var createResult = await userManager.CreateAsync(user, TestPassword);
                Assert.True(createResult.Succeeded, string.Join("; ", createResult.Errors.Select(e => e.Description)));
                newUserId = user.Id;
            }

            // AddDefaultIdentity<User>() registers no IRoleStore, so UserManager
            // can't assign roles; AuthService reads permissions straight out of
            // UserRoles/Roles/RoleClaims instead (AuthService.GetRolePolicyPermissions),
            // so a role is granted the same way here: a direct UserRoles row.
            if (role != null)
            {
                await using var context = _dbFixture.CreateContext();
                var roleEntity = await context.Set<Role>().SingleAsync(r => r.Name == role);
                context.Add(new UserRole { UserId = newUserId, RoleId = roleEntity.Id });
                await TestProjects.JoinDefaultAsync(context, newUserId, roleEntity);
                await context.SaveChangesAsync();
            }

            var client = _factory.CreateClient();
            var deviceGuid = Guid.NewGuid();
            var loginResponse = await client.PostAsJsonAsync("api/v1/auth/login", new { deviceGuid, username = userName, password = TestPassword });
            var loginBody = await loginResponse.Content.ReadFromJsonAsync<ResultRes<LoginRes>>();

            Assert.True(loginResponse.IsSuccessStatusCode, $"login failed: {loginBody?.Error}");

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", loginBody!.Result!.Token);

            return (client, newUserId);
        }
    }
}
