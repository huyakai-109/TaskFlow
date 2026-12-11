using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Api.Models.Responses.Auth;
using TaskFlow.Api.Models.Responses.Base;
using TaskFlow.Api.Models.Responses.Tasks;
using TaskFlow.Common.Constants.Messages;
using TaskFlow.DataAccess.Entities;
using TaskFlow.Tests.Fixtures;

namespace TaskFlow.Tests.Http
{
    // f12 PR2 Gate A Q10: the permission policies on project-work routes were
    // dropped, on condition that every action they gated is still gated by
    // the project-role check. One row per action the project Member role does
    // not hold (spec §4.1 matrix: delete, reopen, priority, due date, team
    // report, export): a Member of the task's project gets 403 +
    // Project.Access.Forbidden, and nothing changes.
    [Collection(DatabaseCollection.Name)]
    public class ProjectRoleForbiddenTests : IClassFixture<TestWebApplicationFactory>, IAsyncLifetime
    {
        private const string TestPassword = "F12Pr2RoleTest@12345";

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() },
        };

        private readonly TestWebApplicationFactory _factory;
        private readonly DatabaseFixture _dbFixture;

        public ProjectRoleForbiddenTests(TestWebApplicationFactory factory, DatabaseFixture dbFixture)
        {
            _factory = factory;
            _dbFixture = dbFixture;
        }

        public Task InitializeAsync()
        {
            return _dbFixture.ResetTablesAsync("TimeEntries", "TaskNotifications", "TaskHistories", "Tasks");
        }

        public Task DisposeAsync() => Task.CompletedTask;

        [Theory]
        [InlineData("DELETE", "api/v1/tasks/{id}?version={version}", null)]
        [InlineData("PUT", "api/v1/tasks/{id}/reopen", """{"reason":"Member probe","version":"{version}"}""")]
        [InlineData("PUT", "api/v1/tasks/{id}/priority", """{"priority":"High","version":"{version}"}""")]
        [InlineData("PUT", "api/v1/tasks/{id}/due-date", """{"dueDate":"2099-01-01","version":"{version}"}""")]
        public async Task ProjectMember_Gets403_OnTaskActionsTheirRoleLacks_AndTheTaskIsUnchanged(string method, string urlTemplate, string? jsonTemplate)
        {
            var manager = await CreateAuthenticatedClientAsync("Manager");
            var member = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAsync(manager.Client);

            var url = urlTemplate.Replace("{id}", task.Id.ToString()).Replace("{version}", task.Version.ToString());
            var json = jsonTemplate?.Replace("{version}", task.Version.ToString());
            var response = await member.Client.SendAsync(new HttpRequestMessage(new HttpMethod(method), url)
            {
                Content = json == null ? null : new StringContent(json, Encoding.UTF8, "application/json"),
            });
            var body = await response.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions);

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal(ProjectControllerMS.Access.Forbidden, body!.ErrorCode);

            await using var context = _dbFixture.CreateContext();
            var reloaded = await context.Set<TaskItem>().SingleAsync(t => t.Id == task.Id);
            Assert.Equal(task.Version, reloaded.Version);
        }

        [Theory]
        [InlineData("api/v1/reports/team?from=2026-11-01&to=2026-11-30")]
        [InlineData("api/v1/reports/export?from=2026-11-01&to=2026-11-30&dataset=Buckets")]
        public async Task ProjectMember_Gets403_OnReportsTheirRoleLacks(string url)
        {
            var member = await CreateAuthenticatedClientAsync("Member");

            var response = await member.Client.GetAsync(url);
            var body = await response.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions);

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal(ProjectControllerMS.Access.Forbidden, body!.ErrorCode);
        }

        // ---- Helpers ----

        private async Task<TaskDetailRes> CreateTaskAsync(HttpClient client)
        {
            var response = await client.PostAsJsonAsync("api/v1/tasks", new { title = $"Role test {Guid.NewGuid():N}", priority = "Normal" });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(body!.Success, body.ErrorCode);
            return body.Result!;
        }

        private async Task<(HttpClient Client, long UserId)> CreateAuthenticatedClientAsync(string role)
        {
            var userName = $"f12role-{Guid.NewGuid():N}";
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

            await using (var context = _dbFixture.CreateContext())
            {
                var roleEntity = await context.Set<Role>().SingleAsync(r => r.Name == role);
                context.Add(new UserRole { UserId = newUserId, RoleId = roleEntity.Id });
                await TestProjects.JoinDefaultAsync(context, newUserId, roleEntity);
                await context.SaveChangesAsync();
            }

            var client = _factory.CreateClient();
            var loginResponse = await client.PostAsJsonAsync("api/v1/auth/login", new { deviceGuid = Guid.NewGuid(), username = userName, password = TestPassword });
            var loginBody = await loginResponse.Content.ReadFromJsonAsync<ResultRes<LoginRes>>();
            Assert.True(loginResponse.IsSuccessStatusCode, $"login failed: {loginBody?.Error}");

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", loginBody!.Result!.Token);
            return (client, newUserId);
        }
    }
}
