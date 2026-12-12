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
using TaskFlow.Api.Models.Responses.Projects;
using TaskFlow.Api.Models.Responses.Tasks;
using TaskFlow.Common.Constants.Messages;
using TaskFlow.Common.Enums;
using TaskFlow.DataAccess.Entities;
using TaskFlow.Tests.Fixtures;

namespace TaskFlow.Tests.Http
{
    // f12 "Task search (topbar)": GET projects/{projectId}/tasks/search.
    [Collection(DatabaseCollection.Name)]
    public class TasksSearchControllerTests : IClassFixture<TestWebApplicationFactory>
    {
        private const string TestPassword = "TaskSearch@12345";
        private const long Missing = 999_999;

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() },
        };

        private readonly TestWebApplicationFactory _factory;
        private readonly DatabaseFixture _dbFixture;

        public TasksSearchControllerTests(TestWebApplicationFactory factory, DatabaseFixture dbFixture)
        {
            _factory = factory;
            _dbFixture = dbFixture;
        }

        [Fact]
        public async Task Search_MatchesTitleCaseInsensitively_AndReturnsTheLightweightShape()
        {
            var world = await BuildWorldAsync();
            var id = await InsertTaskAsync(world.A, $"Quarterly {world.Tag} Report");

            var body = await SearchAsync(world.Member, world.A, $"quarterly {world.Tag.ToLowerInvariant()}");

            var item = Assert.Single(body.Result!);
            Assert.Equal(id, item.Id);
            Assert.Equal(TaskWorkflowStatus.Todo, item.Status);
            Assert.Equal(TaskPriority.Normal, item.Priority);
            Assert.Null(item.Assignee);
            Assert.False(item.IsOverdue);
        }

        [Fact]
        public async Task Search_IncludesTheAssigneeNameInTheSameResponse()
        {
            var world = await BuildWorldAsync();
            var id = await InsertTaskAsync(world.A, $"Assigned {world.Tag}", assigneeId: world.MemberId);

            var body = await SearchAsync(world.Member, world.A, $"Assigned {world.Tag}");

            var item = Assert.Single(body.Result!);
            Assert.Equal(id, item.Id);
            Assert.Equal(world.MemberId, item.Assignee!.Id);
            Assert.False(string.IsNullOrEmpty(item.Assignee.UserName));
        }

        [Theory]
        [InlineData("#")]
        [InlineData("")]
        public async Task Search_IdQuery_PutsTheExactIdFirst_ThenTitleStartsWith_ThenContains(string prefix)
        {
            var world = await BuildWorldAsync();
            var contains = await InsertTaskAsync(world.A, "zz-contains");
            var exact = await InsertTaskAsync(world.A, $"exact-{world.Tag}");

            // Titles built from the exact task's digits: one starts with them, one contains them.
            var digits = exact.ToString();
            var startsWith = await InsertTaskAsync(world.A, $"{digits} starts");
            var inside = await InsertTaskAsync(world.A, $"abc {digits} inside");

            var body = await SearchAsync(world.Member, world.A, $"{prefix}{digits}");

            var ids = body.Result!.Select(t => t.Id).ToList();
            Assert.Equal(exact, ids[0]);
            Assert.True(ids.IndexOf(startsWith) < ids.IndexOf(inside), "starts-with ranks before contains");
            Assert.DoesNotContain(contains, ids);
        }

        [Fact]
        public async Task Search_NeverReturnsAnotherProjectsTasks_ByTitleOrById()
        {
            var world = await BuildWorldAsync();
            var inB = await InsertTaskAsync(world.B, $"shared-word {world.Tag}");
            var inA = await InsertTaskAsync(world.A, $"shared-word {world.Tag}");

            var byTitle = await SearchAsync(world.Member, world.A, $"shared-word {world.Tag}");
            var byId = await SearchAsync(world.Member, world.A, $"#{inB}");

            Assert.Equal([inA], byTitle.Result!.Select(t => t.Id).ToList());
            Assert.DoesNotContain(byId.Result!, t => t.Id == inB);
        }

        [Fact]
        public async Task Search_ExcludesSoftDeletedTasks()
        {
            var world = await BuildWorldAsync();
            var live = await InsertTaskAsync(world.A, $"gone-or-not {world.Tag} live");
            var deleted = await InsertTaskAsync(world.A, $"gone-or-not {world.Tag} deleted", isDeleted: true);

            var body = await SearchAsync(world.Member, world.A, $"gone-or-not {world.Tag}");
            var byId = await SearchAsync(world.Member, world.A, $"#{deleted}");

            Assert.Equal([live], body.Result!.Select(t => t.Id).ToList());
            Assert.DoesNotContain(byId.Result!, t => t.Id == deleted);
        }

        [Fact]
        public async Task Search_TreatsPercentAndUnderscoreAsLiterals()
        {
            var world = await BuildWorldAsync();
            var literal = await InsertTaskAsync(world.A, $"{world.Tag} 100%_done");
            await InsertTaskAsync(world.A, $"{world.Tag} 100xxdone");

            var body = await SearchAsync(world.Member, world.A, "100%_done");

            Assert.Equal([literal], body.Result!.Select(t => t.Id).ToList());
        }

        [Fact]
        public async Task Search_RespectsLimit_AndDefaultsToTen()
        {
            var world = await BuildWorldAsync();
            for (var i = 0; i < 12; i++)
            {
                await InsertTaskAsync(world.A, $"many {world.Tag} {i}");
            }

            Assert.Equal(10, (await SearchAsync(world.Member, world.A, $"many {world.Tag}")).Result!.Count);
            Assert.Equal(3, (await SearchAsync(world.Member, world.A, $"many {world.Tag}", "&limit=3")).Result!.Count);
            Assert.Equal(12, (await SearchAsync(world.Member, world.A, $"many {world.Tag}", "&limit=20")).Result!.Count);
        }

        [Theory]
        [InlineData("", "", TaskControllerMS.Search.QueryRequired)]
        [InlineData("%20%20", "", TaskControllerMS.Search.QueryRequired)]
        [InlineData("x", "&limit=0", TaskControllerMS.Search.InvalidLimit)]
        [InlineData("x", "&limit=21", TaskControllerMS.Search.InvalidLimit)]
        public async Task Search_InvalidInput_IsRefusedWithItsOwnCode(string q, string extra, string expectedCode)
        {
            var world = await BuildWorldAsync();

            var response = await world.Member.GetAsync($"api/v1/projects/{world.A}/tasks/search?q={q}{extra}");
            var body = await response.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(expectedCode, body!.ErrorCode);
        }

        [Fact]
        public async Task Search_MissingQuery_AndOverlongQuery_AreRefused()
        {
            var world = await BuildWorldAsync();

            var missing = await (await world.Member.GetAsync($"api/v1/projects/{world.A}/tasks/search")).Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions);
            Assert.Equal(TaskControllerMS.Search.QueryRequired, missing!.ErrorCode);

            var longQ = new string('a', 101);
            var tooLong = await world.Member.GetAsync($"api/v1/projects/{world.A}/tasks/search?q={longQ}");
            Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
            Assert.Equal(TaskControllerMS.Search.QueryTooLong, (await tooLong.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions))!.ErrorCode);

            var exactly100 = await world.Member.GetAsync($"api/v1/projects/{world.A}/tasks/search?q={new string('a', 100)}");
            Assert.Equal(HttpStatusCode.OK, exactly100.StatusCode);
        }

        [Fact]
        public async Task Search_NonMemberAndAdmin_GetTheMissingProjectResponse()
        {
            var world = await BuildWorldAsync();
            await InsertTaskAsync(world.A, $"secret {world.Tag}");

            foreach (var caller in new[] { world.OtherMember, world.Admin })
            {
                var actual = await caller.GetAsync($"api/v1/projects/{world.A}/tasks/search?q=secret");
                var expected = await caller.GetAsync($"api/v1/projects/{Missing}/tasks/search?q=secret");

                Assert.Equal(HttpStatusCode.BadRequest, expected.StatusCode);
                Assert.Equal(expected.StatusCode, actual.StatusCode);
                Assert.Equal(await expected.Content.ReadAsStringAsync(), await actual.Content.ReadAsStringAsync());
                Assert.Contains(ProjectControllerMS.Get.NotFound, await actual.Content.ReadAsStringAsync());
            }
        }

        [Fact]
        public async Task Search_WithoutToken_IsUnauthorized()
        {
            var response = await _factory.CreateClient().GetAsync("api/v1/projects/1/tasks/search?q=x");

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        // ---- Helpers ----

        private static async Task<ResultRes<List<TaskSearchItemRes>>> SearchAsync(HttpClient client, long projectId, string q, string extra = "")
        {
            var response = await client.GetAsync($"api/v1/projects/{projectId}/tasks/search?q={Uri.EscapeDataString(q)}{extra}");
            var body = await response.Content.ReadFromJsonAsync<ResultRes<List<TaskSearchItemRes>>>(JsonOptions);
            Assert.True(response.IsSuccessStatusCode && body!.Success, body?.ErrorCode);
            return body;
        }

        private async Task<long> InsertTaskAsync(long projectId, string title, long? assigneeId = null, bool isDeleted = false)
        {
            await using var context = _dbFixture.CreateContext();
            var task = new TaskItem
            {
                ProjectId = projectId,
                Title = title,
                Status = TaskWorkflowStatus.Todo,
                Priority = TaskPriority.Normal,
                AssigneeId = assigneeId,
                IsDeleted = isDeleted,
                Version = Guid.NewGuid(),
            };
            context.Add(task);
            await context.SaveChangesAsync();
            return task.Id;
        }

        // Project A (manager + member), project B (other manager + member), an
        // Admin. Fresh ids per test, so tests do not depend on table resets.
        private async Task<World> BuildWorldAsync()
        {
            var manager = await CreateCallerAsync("Manager");
            var member = await CreateCallerAsync("Member");
            var otherManager = await CreateCallerAsync("Manager");
            var otherMember = await CreateCallerAsync("Member");
            var admin = await CreateCallerAsync("Admin");

            var a = await CreateProjectAsync(manager.Client);
            var b = await CreateProjectAsync(otherManager.Client);
            await AddMemberAsync(manager.Client, a, member.UserId);
            await AddMemberAsync(otherManager.Client, b, otherMember.UserId);

            return new World(member.Client, otherMember.Client, admin.Client, member.UserId, a, b, Guid.NewGuid().ToString("N")[..8].ToUpperInvariant());
        }

        private static async Task<long> CreateProjectAsync(HttpClient managerClient)
        {
            var response = await managerClient.PostAsJsonAsync("api/v1/projects", new { name = $"Srch {Guid.NewGuid():N}"[..20] });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<ProjectRes>>(JsonOptions);
            Assert.True(body!.Success, body.ErrorCode);
            return body.Result!.Id;
        }

        private static async Task AddMemberAsync(HttpClient managerClient, long projectId, long userId)
        {
            var project = await managerClient.GetFromJsonAsync<ResultRes<ProjectRes>>($"api/v1/projects/{projectId}", JsonOptions);
            var response = await managerClient.PostAsJsonAsync($"api/v1/projects/{projectId}/members", new { userId, role = "Member", version = project!.Result!.Version });
            var body = await response.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions);
            Assert.True(body!.Success, body.ErrorCode);
        }

        private async Task<Caller> CreateCallerAsync(string role)
        {
            var userName = $"tsearch-{Guid.NewGuid():N}";
            long userId;
            using (var scope = _factory.Services.CreateScope())
            {
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
                var user = new User { UserName = userName, Email = $"{userName}@taskflow.test", EmailConfirmed = true, LockoutEnabled = true };
                var result = await userManager.CreateAsync(user, TestPassword);
                Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(e => e.Description)));
                userId = user.Id;
            }

            await using (var context = _dbFixture.CreateContext())
            {
                var roleEntity = await context.Set<Role>().SingleAsync(r => r.Name == role);
                context.Add(new UserRole { UserId = userId, RoleId = roleEntity.Id });
                await context.SaveChangesAsync();
            }

            var client = _factory.CreateClient();
            var login = await client.PostAsJsonAsync("api/v1/auth/login", new { deviceGuid = Guid.NewGuid(), username = userName, password = TestPassword });
            var loginBody = await login.Content.ReadFromJsonAsync<ResultRes<LoginRes>>();
            Assert.True(login.IsSuccessStatusCode, loginBody?.Error);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", loginBody!.Result!.Token);
            return new Caller(client, userId);
        }

        private sealed record Caller(HttpClient Client, long UserId);

        private sealed record World(HttpClient Member, HttpClient OtherMember, HttpClient Admin, long MemberId, long A, long B, string Tag);
    }
}
