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
    // ADR 0010 / f11 Amendment A1 AC46: each row seeds a fresh task per
    // round (holder m1, reviewer m2 already taken the review), races two
    // calls with the same version via Task.WhenAll, 10 rounds against real
    // mydb_test. Exactly one 200 per round; the loser gets its operation's
    // own Conflict code; never 500, never two 200s.
    [Collection(DatabaseCollection.Name)]
    public class TasksReviewConcurrencyTests : IClassFixture<TestWebApplicationFactory>, IAsyncLifetime
    {
        private const string TestPassword = "F11A1ConcTest@12345";
        private const int Rounds = 10;

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() },
        };

        private readonly TestWebApplicationFactory _factory;
        private readonly DatabaseFixture _dbFixture;

        public TasksReviewConcurrencyTests(TestWebApplicationFactory factory, DatabaseFixture dbFixture)
        {
            _factory = factory;
            _dbFixture = dbFixture;
        }

        public Task InitializeAsync()
        {
            return _dbFixture.ResetTablesAsync("TimeEntries", "TaskNotifications", "TaskHistories", "Tasks");
        }

        public Task DisposeAsync() => Task.CompletedTask;

        // ---- C1: in review - m2 Finish vs m2 Step off ----

        [Fact]
        public async Task C1_FinishVsSelfStepOff_ExactlyOneWins_EachRound()
        {
            var reviewCompletedCount = 0;
            var reviewSteppedOffCount = 0;

            for (var round = 0; round < Rounds; round++)
            {
                var (mgr, m1, m2, task) = await SeedInReviewAsync();

                var callA = m2.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/finish-review", new { version = task.Version });
                var callB = m2.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/step-off-review", new { version = task.Version });
                await Task.WhenAll(callA, callB);

                var responseA = await callA;
                var responseB = await callB;

                await AssertExactlyOneWinsAsync(
                    responseA, TaskControllerMS.FinishReview.Conflict,
                    responseB, TaskControllerMS.StepOffReview.Conflict);

                if (responseA.StatusCode == HttpStatusCode.OK)
                {
                    reviewCompletedCount++;
                }
                else
                {
                    reviewSteppedOffCount++;
                }

                await AssertInvariantHoldsAsync(task.Id);
            }

            await using var context = _dbFixture.CreateContext();
            Assert.Equal(Rounds, await context.Set<TaskHistory>().CountAsync(h => h.Event == TaskHistoryEvent.ReviewCompleted || h.Event == TaskHistoryEvent.ReviewSteppedOff));
            Assert.Equal(reviewCompletedCount, await context.Set<TaskHistory>().CountAsync(h => h.Event == TaskHistoryEvent.ReviewCompleted));
            Assert.Equal(reviewCompletedCount, await context.Set<TaskNotification>().CountAsync(n => n.Event == TaskNotificationEvent.ReviewCompleted));
            Assert.Equal(reviewSteppedOffCount, await context.Set<TaskHistory>().CountAsync(h => h.Event == TaskHistoryEvent.ReviewSteppedOff));
        }

        // ---- C2: in review - m2 Finish vs m2 Send back ----

        [Fact]
        public async Task C2_FinishVsSendBack_ExactlyOneWins_EachRound()
        {
            var reviewCompletedCount = 0;
            var returnedForReworkCount = 0;

            for (var round = 0; round < Rounds; round++)
            {
                var (mgr, m1, m2, task) = await SeedInReviewAsync();

                var callA = m2.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/finish-review", new { version = task.Version });
                var callB = m2.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/status", new { status = "InProgress", version = task.Version });
                await Task.WhenAll(callA, callB);

                var responseA = await callA;
                var responseB = await callB;

                await AssertExactlyOneWinsAsync(
                    responseA, TaskControllerMS.FinishReview.Conflict,
                    responseB, TaskControllerMS.Move.Conflict);

                if (responseA.StatusCode == HttpStatusCode.OK)
                {
                    reviewCompletedCount++;
                }
                else
                {
                    returnedForReworkCount++;
                }

                await AssertInvariantHoldsAsync(task.Id);
            }

            await using var context = _dbFixture.CreateContext();
            Assert.Equal(reviewCompletedCount, await context.Set<TaskHistory>().CountAsync(h => h.Event == TaskHistoryEvent.ReviewCompleted));
            Assert.Equal(returnedForReworkCount, await context.Set<TaskNotification>().CountAsync(n => n.Event == TaskNotificationEvent.ReturnedForRework));
        }

        // ---- C3: in review - m2 Finish vs mgr Step off "race" ----

        [Fact]
        public async Task C3_FinishVsManagerStepOff_ExactlyOneWins_EachRound()
        {
            var reviewCompletedCount = 0;
            var reviewSteppedOffCount = 0;

            for (var round = 0; round < Rounds; round++)
            {
                var (mgr, m1, m2, task) = await SeedInReviewAsync();

                var callA = m2.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/finish-review", new { version = task.Version });
                var callB = mgr.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/step-off-review", new { version = task.Version, reason = "race" });
                await Task.WhenAll(callA, callB);

                var responseA = await callA;
                var responseB = await callB;

                await AssertExactlyOneWinsAsync(
                    responseA, TaskControllerMS.FinishReview.Conflict,
                    responseB, TaskControllerMS.StepOffReview.Conflict);

                if (responseA.StatusCode == HttpStatusCode.OK)
                {
                    reviewCompletedCount++;
                }
                else
                {
                    reviewSteppedOffCount++;
                }

                await AssertInvariantHoldsAsync(task.Id);
            }

            await using var context = _dbFixture.CreateContext();
            Assert.Equal(reviewCompletedCount, await context.Set<TaskHistory>().CountAsync(h => h.Event == TaskHistoryEvent.ReviewCompleted));
            Assert.Equal(reviewCompletedCount, await context.Set<TaskNotification>().CountAsync(n => n.Event == TaskNotificationEvent.ReviewCompleted));
            Assert.Equal(reviewSteppedOffCount, await context.Set<TaskHistory>().CountAsync(h => h.Event == TaskHistoryEvent.ReviewSteppedOff));
        }

        // ---- C4: finished - m1 Mark Done vs m2 Send back ----

        [Fact]
        public async Task C4_MarkDoneVsSendBack_ExactlyOneWins_EachRound()
        {
            var returnedForReworkCount = 0;

            for (var round = 0; round < Rounds; round++)
            {
                var (mgr, m1, m2, task) = await SeedFinishedAsync();

                var callA = m1.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/status", new { status = "Done", version = task.Version });
                var callB = m2.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/status", new { status = "InProgress", version = task.Version });
                await Task.WhenAll(callA, callB);

                var responseA = await callA;
                var responseB = await callB;

                // Both operations are Move, so both losers share Move.Conflict.
                await AssertExactlyOneWinsAsync(
                    responseA, TaskControllerMS.Move.Conflict,
                    responseB, TaskControllerMS.Move.Conflict);

                if (responseA.StatusCode != HttpStatusCode.OK)
                {
                    returnedForReworkCount++;

                    await using var check = _dbFixture.CreateContext();
                    var reloaded = await check.Set<TaskItem>().SingleAsync(t => t.Id == task.Id);
                    Assert.Equal(TaskWorkflowStatus.InProgress, reloaded.Status);
                    Assert.Null(reloaded.ReviewerId);
                    Assert.Null(reloaded.ReviewCompletedAt);
                }
                else
                {
                    await using var check = _dbFixture.CreateContext();
                    var reloaded = await check.Set<TaskItem>().SingleAsync(t => t.Id == task.Id);
                    Assert.Equal(TaskWorkflowStatus.Done, reloaded.Status);
                    Assert.Equal(m2.UserId, reloaded.ReviewerId);
                    Assert.NotNull(reloaded.ReviewCompletedAt);
                }

                await AssertInvariantHoldsAsync(task.Id);
            }

            await using var context = _dbFixture.CreateContext();
            Assert.Equal(returnedForReworkCount, await context.Set<TaskNotification>().CountAsync(n => n.Event == TaskNotificationEvent.ReturnedForRework));

            // C4: SeedFinishedAsync's own Finish step wrote exactly one
            // ReviewCompleted notification per round (Rounds total); neither
            // racer (Mark Done / Send back) adds another on top.
            Assert.Equal(Rounds, await context.Set<TaskNotification>().CountAsync(n => n.Event == TaskNotificationEvent.ReviewCompleted));
        }

        // ---- C5: finished - m1 Mark Done vs mgr Step off "revoke" ----

        [Fact]
        public async Task C5_MarkDoneVsManagerStepOff_ExactlyOneWins_EachRound()
        {
            var doneCount = 0;
            var reviewSteppedOffCount = 0;

            for (var round = 0; round < Rounds; round++)
            {
                var (mgr, m1, m2, task) = await SeedFinishedAsync();

                var callA = m1.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/status", new { status = "Done", version = task.Version });
                var callB = mgr.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/step-off-review", new { version = task.Version, reason = "revoke" });
                await Task.WhenAll(callA, callB);

                var responseA = await callA;
                var responseB = await callB;

                await AssertExactlyOneWinsAsync(
                    responseA, TaskControllerMS.Move.Conflict,
                    responseB, TaskControllerMS.StepOffReview.Conflict);

                if (responseA.StatusCode == HttpStatusCode.OK)
                {
                    doneCount++;
                }
                else
                {
                    reviewSteppedOffCount++;
                }

                await AssertInvariantHoldsAsync(task.Id);
            }

            await using var context = _dbFixture.CreateContext();
            Assert.Equal(doneCount, await context.Set<TaskItem>().IgnoreQueryFilters().CountAsync(t => t.Status == TaskWorkflowStatus.Done));
            Assert.Equal(reviewSteppedOffCount, await context.Set<TaskHistory>().CountAsync(h => h.Event == TaskHistoryEvent.ReviewSteppedOff && h.Reason == "revoke"));
        }

        // ---- Sequential follow-ups with a fresh version (AC46) ----

        [Fact]
        public async Task SequentialFollowUps_AfterARace_UseTheFreshVersion()
        {
            // Finish after a step-off win -> NoReviewer.
            {
                var (mgr, m1, m2, task) = await SeedInReviewAsync();
                var stepOffResponse = await m2.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/step-off-review", new { version = task.Version });
                var stepOffBody = await stepOffResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
                Assert.True(stepOffResponse.IsSuccessStatusCode && stepOffBody!.Success, stepOffBody?.ErrorCode);

                var finishResponse = await m2.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/finish-review", new { version = stepOffBody.Result!.Version });
                var finishBody = await finishResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
                Assert.Equal(TaskControllerMS.FinishReview.NoReviewer, finishBody!.ErrorCode);
            }

            // Self step-off after a Finish win -> AlreadyFinished.
            {
                var (mgr, m1, m2, task) = await SeedInReviewAsync();
                var finishResponse = await m2.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/finish-review", new { version = task.Version });
                var finishBody = await finishResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
                Assert.True(finishResponse.IsSuccessStatusCode && finishBody!.Success, finishBody?.ErrorCode);

                var stepOffResponse = await m2.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/step-off-review", new { version = finishBody.Result!.Version });
                var stepOffBody = await stepOffResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
                Assert.Equal(TaskControllerMS.StepOffReview.AlreadyFinished, stepOffBody!.ErrorCode);
            }

            // Done after a send-back win -> InvalidTransition (task is back in InProgress).
            {
                var (mgr, m1, m2, task) = await SeedFinishedAsync();
                var sendBackResponse = await m2.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/status", new { status = "InProgress", version = task.Version });
                var sendBackBody = await sendBackResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
                Assert.True(sendBackResponse.IsSuccessStatusCode && sendBackBody!.Success, sendBackBody?.ErrorCode);

                // The task is now InProgress (send back cleared both fields),
                // and Move has no InProgress->Done edge at all.
                var doneResponse = await m1.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/status", new { status = "Done", version = sendBackBody.Result!.Version });
                var doneBody = await doneResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
                Assert.Equal(TaskControllerMS.Move.InvalidTransition, doneBody!.ErrorCode);
            }

            // Send back after a Done win -> InvalidTransition (task is Done).
            {
                var (mgr, m1, m2, task) = await SeedFinishedAsync();
                var doneResponse = await m1.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/status", new { status = "Done", version = task.Version });
                var doneBody = await doneResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
                Assert.True(doneResponse.IsSuccessStatusCode && doneBody!.Success, doneBody?.ErrorCode);

                var sendBackResponse = await m2.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/status", new { status = "InProgress", version = doneBody.Result!.Version });
                var sendBackBody = await sendBackResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
                Assert.Equal(TaskControllerMS.Move.InvalidTransition, sendBackBody!.ErrorCode);
            }
        }

        // ---- Helpers ----

        private async Task AssertExactlyOneWinsAsync(HttpResponseMessage responseA, string conflictCodeA, HttpResponseMessage responseB, string conflictCodeB)
        {
            Assert.NotEqual(HttpStatusCode.InternalServerError, responseA.StatusCode);
            Assert.NotEqual(HttpStatusCode.InternalServerError, responseB.StatusCode);

            var statuses = new[] { responseA.StatusCode, responseB.StatusCode };
            Assert.Single(statuses, s => s == HttpStatusCode.OK);

            if (responseA.StatusCode == HttpStatusCode.OK)
            {
                var lostBody = await responseB.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
                Assert.Equal(conflictCodeB, lostBody!.ErrorCode);
            }
            else
            {
                var lostBody = await responseA.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
                Assert.Equal(conflictCodeA, lostBody!.ErrorCode);
            }
        }

        // R5(c): ReviewCompletedAt != null => ReviewerId != null && Status in {Review, Done}.
        private async Task AssertInvariantHoldsAsync(long taskId)
        {
            await using var context = _dbFixture.CreateContext();
            var task = await context.Set<TaskItem>().SingleAsync(t => t.Id == taskId);
            if (task.ReviewCompletedAt.HasValue)
            {
                Assert.NotNull(task.ReviewerId);
                Assert.True(task.Status is TaskWorkflowStatus.Review or TaskWorkflowStatus.Done);
            }
        }

        private async Task<((HttpClient Client, long UserId) Mgr, (HttpClient Client, long UserId) M1, (HttpClient Client, long UserId) M2, TaskDetailRes Task)> SeedInReviewAsync()
        {
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");

            var task = await CreateTaskAsync(mgr.Client, m1.UserId);
            var atTodo = await MoveAsync(mgr.Client, task.Id, TaskWorkflowStatus.Todo, task.Version);
            var atInProgress = await MoveAsync(m1.Client, task.Id, TaskWorkflowStatus.InProgress, atTodo.Version);
            var atReview = await MoveAsync(m1.Client, task.Id, TaskWorkflowStatus.Review, atInProgress.Version);
            var taken = await TakeReviewAsync(m2.Client, atReview.Id, atReview.Version);

            return (mgr, m1, m2, taken);
        }

        private async Task<((HttpClient Client, long UserId) Mgr, (HttpClient Client, long UserId) M1, (HttpClient Client, long UserId) M2, TaskDetailRes Task)> SeedFinishedAsync()
        {
            var (mgr, m1, m2, atReview) = await SeedInReviewAsync();
            var finished = await FinishReviewAsync(m2.Client, atReview.Id, atReview.Version);

            return (mgr, m1, m2, finished);
        }

        private async Task<TaskDetailRes> CreateTaskAsync(HttpClient client, long assigneeId)
        {
            var payload = new Dictionary<string, object?> { ["title"] = $"A1 conc {Guid.NewGuid():N}", ["assigneeId"] = assigneeId };
            var response = await client.PostAsJsonAsync("api/v1/tasks", payload);
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(body!.Success, body.Error);
            return body.Result!;
        }

        private async Task<TaskDetailRes> MoveAsync(HttpClient client, long id, TaskWorkflowStatus status, Guid version)
        {
            var response = await client.PutAsJsonAsync($"api/v1/tasks/{id}/status", new { status = status.ToString(), version });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(response.IsSuccessStatusCode && body!.Success, $"move to {status} failed: {body?.ErrorCode}");
            return body!.Result!;
        }

        private async Task<TaskDetailRes> TakeReviewAsync(HttpClient client, long id, Guid version)
        {
            var response = await client.PutAsJsonAsync($"api/v1/tasks/{id}/take-review", new { version });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(response.IsSuccessStatusCode && body!.Success, $"take review failed: {body?.ErrorCode}");
            return body!.Result!;
        }

        private async Task<TaskDetailRes> FinishReviewAsync(HttpClient client, long id, Guid version)
        {
            var response = await client.PutAsJsonAsync($"api/v1/tasks/{id}/finish-review", new { version });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(response.IsSuccessStatusCode && body!.Success, $"finish review failed: {body?.ErrorCode}");
            return body!.Result!;
        }

        private async Task<(HttpClient Client, long UserId)> CreateAuthenticatedClientAsync(string role)
        {
            var userName = $"f11a1conc-{Guid.NewGuid():N}";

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

                await using var context = _dbFixture.CreateContext();
                var roleEntity = await context.Set<Role>().SingleAsync(r => r.Name == role);
                context.Add(new UserRole { UserId = user.Id, RoleId = roleEntity.Id });
                await TestProjects.JoinDefaultAsync(context, user.Id, roleEntity);
                await context.SaveChangesAsync();

                var client = _factory.CreateClient();
                var deviceGuid = Guid.NewGuid();
                var loginResponse = await client.PostAsJsonAsync("api/v1/auth/login", new { deviceGuid, username = userName, password = TestPassword });
                var loginBody = await loginResponse.Content.ReadFromJsonAsync<ResultRes<LoginRes>>();

                Assert.True(loginResponse.IsSuccessStatusCode, $"login failed: {loginBody?.Error}");

                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", loginBody!.Result!.Token);

                return (client, user.Id);
            }
        }
    }
}
