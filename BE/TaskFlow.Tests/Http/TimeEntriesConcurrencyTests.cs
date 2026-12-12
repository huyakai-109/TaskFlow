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
using TaskFlow.Api.Models.Responses.TimeEntries;
using TaskFlow.Common.Constants.Messages;
using TaskFlow.Common.Enums;
using TaskFlow.Common.Helpers;
using TaskFlow.DataAccess.Entities;
using TaskFlow.Tests.Fixtures;

namespace TaskFlow.Tests.Http
{
    // ADR 0009 / f11 Gate 2 AC27: the daily-cap guard (R10) under real
    // concurrency - two POSTs of 500 minutes each via Task.WhenAll, 10 rounds
    // against real mydb_test, reset between rounds. Exactly one 200 per
    // round; the loser gets DailyLimitExceeded or Create.Conflict, never 500;
    // the DB sum never exceeds 960.
    [Collection(DatabaseCollection.Name)]
    public class TimeEntriesConcurrencyTests : IClassFixture<TestWebApplicationFactory>, IAsyncLifetime
    {
        private const string TestPassword = "F11TimeLogConcTest@12345";
        private const string TimeZone = "Asia/Ho_Chi_Minh";
        private const int Rounds = 10;

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() },
        };

        private readonly TestWebApplicationFactory _factory;
        private readonly DatabaseFixture _dbFixture;

        public TimeEntriesConcurrencyTests(TestWebApplicationFactory factory, DatabaseFixture dbFixture)
        {
            _factory = factory;
            _dbFixture = dbFixture;
        }

        public Task InitializeAsync()
        {
            return _dbFixture.ResetTablesAsync("TimeEntries", "TaskNotifications", "TaskHistories", "Tasks");
        }

        public Task DisposeAsync() => Task.CompletedTask;

        [Fact]
        public async Task TwoCallersRace_500MinutesEach_ExactlyOneWins_SumNeverExceeds960_AcrossManyRounds()
        {
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAtInProgressAsync(mover.Client, m1);
            var today = TodayInZone();

            for (var round = 0; round < Rounds; round++)
            {
                await _dbFixture.ResetTablesAsync("TimeEntries");

                var callA = m1.Client.PostAsJsonAsync(
                    $"api/v1/tasks/{task.Id}/time-entries",
                    new { kind = "Work", minutes = 500, workedOn = today });
                var callB = m1.Client.PostAsJsonAsync(
                    $"api/v1/tasks/{task.Id}/time-entries",
                    new { kind = "Work", minutes = 500, workedOn = today });
                await Task.WhenAll(callA, callB);

                var responseA = await callA;
                var responseB = await callB;

                Assert.All(new[] { responseA, responseB }, r => Assert.NotEqual(HttpStatusCode.InternalServerError, r.StatusCode));
                Assert.Single(new[] { responseA, responseB }, r => r.StatusCode == HttpStatusCode.OK);

                var failed = responseA.StatusCode == HttpStatusCode.OK ? responseB : responseA;
                var failedBody = await failed.Content.ReadFromJsonAsync<ResultRes<TimeEntryRes>>(JsonOptions);
                Assert.True(
                    failedBody!.ErrorCode == TimeEntryControllerMS.Create.DailyLimitExceeded
                    || failedBody.ErrorCode == TimeEntryControllerMS.Create.Conflict,
                    $"unexpected error code: {failedBody.ErrorCode}");

                await using var context = _dbFixture.CreateContext();
                var sum = await context.Set<TimeEntry>().Where(e => e.UserId == m1.UserId && e.WorkedOn == today).SumAsync(e => e.Minutes);
                Assert.True(sum <= 960, $"daily sum {sum} exceeded 960 in round {round}");
            }
        }

        // ---- Helpers ----

        private DateOnly TodayInZone()
        {
            return DateTimeHelper.GetDtOffset().ToDateInZone(TimeZone);
        }

        private async Task<TaskDetailRes> CreateTaskAsync(HttpClient client, long? assigneeId = null)
        {
            var payload = new Dictionary<string, object?> { ["title"] = $"Time log conc test {Guid.NewGuid():N}" };
            if (assigneeId.HasValue)
            {
                payload["assigneeId"] = assigneeId.Value;
            }

            var response = await client.PostAsJsonAsync("api/v1/tasks", payload);
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(body!.Success, body.Error);
            return body.Result!;
        }

        private async Task<TaskDetailRes> CreateTaskAtInProgressAsync(HttpClient mover, (HttpClient Client, long UserId) assignee)
        {
            var task = await CreateTaskAsync(mover, assignee.UserId);
            var atTodo = await MoveAsync(mover, task.Id, TaskWorkflowStatus.Todo, task.Version);
            return await MoveAsync(assignee.Client, task.Id, TaskWorkflowStatus.InProgress, atTodo.Version);
        }

        private async Task<TaskDetailRes> MoveAsync(HttpClient client, long id, TaskWorkflowStatus status, Guid version)
        {
            var response = await client.PutAsJsonAsync($"api/v1/tasks/{id}/status", new { status = status.ToString(), version });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(response.IsSuccessStatusCode && body!.Success, $"move to {status} failed: {body?.ErrorCode}");
            return body!.Result!;
        }

        private async Task<(HttpClient Client, long UserId)> CreateAuthenticatedClientAsync(string? role)
        {
            var userName = $"f11timelogconc-{Guid.NewGuid():N}";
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
