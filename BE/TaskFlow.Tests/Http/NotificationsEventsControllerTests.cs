using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using TaskFlow.Api.Models.Responses.Auth;
using TaskFlow.Api.Models.Responses.Base;
using TaskFlow.Api.Models.Responses.Notifications;
using TaskFlow.Api.Models.Responses.Tasks;
using TaskFlow.Common.Constants;
using TaskFlow.Common.Constants.Messages;
using TaskFlow.Common.Enums;
using TaskFlow.DataAccess.Entities;
using TaskFlow.Tests.Fixtures;

namespace TaskFlow.Tests.Http
{
    // ADR 0009 / f11 Gate 1 bell events: Assigned/Reopened/ReviewTaken (AC16-
    // AC19), the derived review queue and reviewerId filter (AC20-AC21), and
    // the legacy ReturnedForRework regression (AC22).
    [Collection(DatabaseCollection.Name)]
    public class NotificationsEventsControllerTests : IClassFixture<TestWebApplicationFactory>, IAsyncLifetime
    {
        private const string TestPassword = "F11EventsTest@12345";

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() },
        };

        private readonly TestWebApplicationFactory _factory;
        private readonly DatabaseFixture _dbFixture;

        public NotificationsEventsControllerTests(TestWebApplicationFactory factory, DatabaseFixture dbFixture)
        {
            _factory = factory;
            _dbFixture = dbFixture;
        }

        public Task InitializeAsync()
        {
            return _dbFixture.ResetTablesAsync("TimeEntries", "TaskNotifications", "TaskHistories", "Tasks");
        }

        public Task DisposeAsync() => Task.CompletedTask;

        // ---- Assigned (AC16.1-AC16.4, AC17) ----

        [Fact]
        public async Task Assign_ToADifferentUser_NotifiesTheNewAssignee_NotTheOldOne()
        {
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m3 = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateInProgressTaskAsync(mgr.Client, m1);

            await AssignAsync(mgr.Client, task.Id, m3.UserId, task.Version);

            // Create already wrote one Assigned notification to m1 (mgr !=
            // m1) - filter by recipient to isolate the reassignment's own row.
            await using var context = _dbFixture.CreateContext();
            var notification = await context.Set<TaskNotification>().SingleAsync(n => n.TaskId == task.Id && n.Event == TaskNotificationEvent.Assigned && n.RecipientUserId == m3.UserId);
            Assert.Equal(mgr.UserId, notification.ActorUserId);
        }

        [Fact]
        public async Task Assign_ToSelf_WritesNoNotification()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAsync(m1.Client);

            await AssignAsync(m1.Client, task.Id, m1.UserId, task.Version);

            await using var context = _dbFixture.CreateContext();
            Assert.Equal(0, await context.Set<TaskNotification>().CountAsync(n => n.TaskId == task.Id));
        }

        [Fact]
        public async Task Assign_ToTheCurrentAssignee_NoOp_WritesNoNotification()
        {
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            // Create already wrote one Assigned notification (mgr != m1) -
            // capture that baseline before the no-op re-assign under test.
            var task = await CreateTaskAsync(mgr.Client, m1.UserId);

            await using var before = _dbFixture.CreateContext();
            var countBefore = await before.Set<TaskNotification>().CountAsync(n => n.TaskId == task.Id);

            await AssignAsync(mgr.Client, task.Id, m1.UserId, task.Version);

            await using var context = _dbFixture.CreateContext();
            Assert.Equal(countBefore, await context.Set<TaskNotification>().CountAsync(n => n.TaskId == task.Id));
        }

        [Fact]
        public async Task Create_WithAnAssignee_NotifiesThem()
        {
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var m2 = await CreateAuthenticatedClientAsync("Member");

            var task = await CreateTaskAsync(mgr.Client, m2.UserId);

            await using var context = _dbFixture.CreateContext();
            var notification = await context.Set<TaskNotification>().SingleAsync(n => n.TaskId == task.Id && n.Event == TaskNotificationEvent.Assigned);
            Assert.Equal(m2.UserId, notification.RecipientUserId);
            Assert.Equal(mgr.UserId, notification.ActorUserId);
        }

        [Fact]
        public async Task Create_AssignedToSelf_WritesNoNotification()
        {
            var mgr = await CreateAuthenticatedClientAsync("Manager");

            var task = await CreateTaskAsync(mgr.Client, mgr.UserId);

            await using var context = _dbFixture.CreateContext();
            Assert.Equal(0, await context.Set<TaskNotification>().CountAsync(n => n.TaskId == task.Id));
        }

        [Fact]
        public async Task EachNewEvent_RecordsANonNullActor()
        {
            // R14: every new stored event names the acting user - unlike
            // legacy ReturnedForRework rows, which may carry a null actor.
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");

            var assignedTask = await CreateTaskAsync(mgr.Client, m1.UserId);

            var legacy = await SeedLegacyDoneTaskAsync(m1.UserId);
            var reopenResponse = await mgr.Client.PutAsJsonAsync($"api/v1/tasks/{legacy.Id}/reopen", new { reason = "check again", version = legacy.Version });
            var reopenBody = await reopenResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(reopenResponse.IsSuccessStatusCode && reopenBody!.Success, reopenBody?.ErrorCode);

            var reviewTask = await CreateTaskAtReviewAsync(mgr.Client, m1);
            await TakeReviewAsync(m2.Client, reviewTask.Id, reviewTask.Version);

            await using var context = _dbFixture.CreateContext();

            var assignedNotification = await context.Set<TaskNotification>().SingleAsync(n => n.TaskId == assignedTask.Id && n.Event == TaskNotificationEvent.Assigned);
            Assert.NotNull(assignedNotification.ActorUserId);
            Assert.Equal(mgr.UserId, assignedNotification.ActorUserId);

            var reopenedNotification = await context.Set<TaskNotification>().SingleAsync(n => n.TaskId == legacy.Id && n.Event == TaskNotificationEvent.Reopened);
            Assert.NotNull(reopenedNotification.ActorUserId);
            Assert.Equal(mgr.UserId, reopenedNotification.ActorUserId);

            var reviewTakenNotification = await context.Set<TaskNotification>().SingleAsync(n => n.TaskId == reviewTask.Id && n.Event == TaskNotificationEvent.ReviewTaken);
            Assert.NotNull(reviewTakenNotification.ActorUserId);
            Assert.Equal(m2.UserId, reviewTakenNotification.ActorUserId);
        }

        // ---- Deactivated recipient (AC18) ----

        [Fact]
        public async Task Reopen_WhenTheHolderIsDeactivated_WritesNoNotification_ButStillSucceeds()
        {
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var holder = await CreateAuthenticatedClientAsync("Member");
            var legacy = await SeedLegacyDoneTaskAsync(holder.UserId);

            await using (var context = _dbFixture.CreateContext())
            {
                var user = await context.Set<User>().SingleAsync(u => u.Id == holder.UserId);
                user.DeactivatedAt = DateTimeOffset.UtcNow;
                await context.SaveChangesAsync();
            }

            var response = await mgr.Client.PutAsJsonAsync($"api/v1/tasks/{legacy.Id}/reopen", new { reason = "still needs a look", version = legacy.Version });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

            Assert.True(response.IsSuccessStatusCode && body!.Success, body?.ErrorCode);
            Assert.Equal(TaskWorkflowStatus.Review, body.Result!.Status);

            await using var assertContext = _dbFixture.CreateContext();
            Assert.Equal(0, await assertContext.Set<TaskNotification>().CountAsync(n => n.TaskId == legacy.Id));
        }

        // ---- Same-commit guarantee (AC19) ----

        [Fact]
        public async Task TakeReview_RealDatabaseFailure_ThroughHttp_WritesNoNotification_AndNoTaskChange()
        {
            // Precedent: TasksMoveControllerTests.Move_RealDatabaseFailure_...
            // "doomed" never creates a task, so its row can be hard-deleted;
            // the JWT stays valid (bearer auth doesn't re-query Users per
            // request), so the new ReviewTaken history row's ActorUserId FK
            // violates on write - same mechanism, now exercised on TakeReview.
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var holder = await CreateAuthenticatedClientAsync("Member");
            var doomed = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAtReviewAsync(mgr.Client, holder);

            // f12 PR2 (Gate D1 decision): ProjectMembers.UserId (ON DELETE
            // RESTRICT) blocks the hard delete, and removing the membership
            // first would turn the request into a not-found before it writes.
            // So the user row alone is deleted with foreign-key checks off on
            // ONE explicit connection opened here (mydb_test only - the
            // fixture refuses any other database). The same connection turns
            // the checks back on and removes the dangling membership row in
            // the finally block below. Never copy this into production code
            // or a shared fixture.
            Assert.EndsWith("_test", new MySqlConnectionStringBuilder(_dbFixture.ConnectionString).Database, StringComparison.OrdinalIgnoreCase);
            await using var fkOffConnection = new MySqlConnection(_dbFixture.ConnectionString);
            await fkOffConnection.OpenAsync();
            await ExecuteAsync(fkOffConnection, "DELETE FROM `UserRoles` WHERE `UserId` = @id", doomed.UserId);
            await ExecuteAsync(fkOffConnection, "DELETE FROM `UserTokens` WHERE `UserId` = @id", doomed.UserId);
            try
            {
                await ExecuteAsync(fkOffConnection, "SET FOREIGN_KEY_CHECKS = 0");
                await ExecuteAsync(fkOffConnection, "DELETE FROM `Users` WHERE `Id` = @id", doomed.UserId);

                var response = await doomed.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/take-review", new { version = task.Version });
                var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

                Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
                Assert.Equal(TaskControllerMS.TakeReview.Exception, body!.ErrorCode);
            }
            finally
            {
                try
                {
                    await ExecuteAsync(fkOffConnection, "DELETE FROM `ProjectMembers` WHERE `UserId` = @id", doomed.UserId);
                }
                finally
                {
                    await ExecuteAsync(fkOffConnection, "SET FOREIGN_KEY_CHECKS = 1");
                }
            }

            // No orphan membership row is left behind (any user, not only doomed).
            await using (var orphanCheck = new MySqlCommand("SELECT COUNT(*) FROM `ProjectMembers` pm LEFT JOIN `Users` u ON u.`Id` = pm.`UserId` WHERE u.`Id` IS NULL", fkOffConnection))
            {
                Assert.Equal(0L, Convert.ToInt64(await orphanCheck.ExecuteScalarAsync()));
            }

            // Create already wrote one Assigned notification for this task
            // (mgr != holder) - the FK failure under test must add no
            // ReviewTaken row on top of it (AC19's actual same-commit claim).
            await using var assertContext = _dbFixture.CreateContext();
            Assert.Equal(0, await assertContext.Set<TaskNotification>().CountAsync(n => n.TaskId == task.Id && n.Event == TaskNotificationEvent.ReviewTaken));
            var reloaded = await assertContext.Set<TaskItem>().SingleAsync(t => t.Id == task.Id);
            Assert.Null(reloaded.ReviewerId);
            Assert.Equal(task.Version, reloaded.Version);
        }

        // ---- The derived review queue (AC20) ----

        [Fact]
        public async Task ReviewQueue_CountsUnreviewedReviewTasks_NotHeldByTheCaller()
        {
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var m3 = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);

            Assert.Equal(1, await GetReviewQueueTotalAsync(m3.Client));
            Assert.Equal(1, await GetReviewQueueTotalAsync(m2.Client));

            // The holder never sees their own task in the queue.
            Assert.Equal(0, await GetReviewQueueTotalAsync(m1.Client));
        }

        [Fact]
        public async Task ReviewQueue_ExcludesATaskWhoseReviewerHasAlreadyTakenIt()
        {
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var m3 = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);
            await TakeReviewAsync(m2.Client, task.Id, task.Version);

            Assert.Equal(0, await GetReviewQueueTotalAsync(m3.Client));
        }

        [Fact]
        public async Task ReviewQueue_IsEmpty_WhenCallerHasReviewTasksInNoProject()
        {
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            await CreateTaskAtReviewAsync(mgr.Client, m1);

            // AC15/AC20. f12 PR2: ReviewTasks comes from a project role and
            // both roles hold it, so the caller without it is one in no
            // project. GET tasks is cross-project and needs no policy any more,
            // so this reaches R15's own filter (empty, not a 403).
            var nonMember = await CreateAuthenticatedClientAsync(null);

            Assert.Equal(0, await GetReviewQueueTotalAsync(nonMember.Client));
        }

        [Fact]
        public async Task ReviewQueue_WithAnotherStatus_ReturnsEmpty()
        {
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            await CreateTaskAtReviewAsync(mgr.Client, m1);
            var m3 = await CreateAuthenticatedClientAsync("Member");

            var response = await m3.Client.GetAsync("api/v1/tasks?reviewQueue=true&status=Todo&start=1&length=1");
            var body = await response.Content.ReadFromJsonAsync<PaginationResultRes<List<TaskSummaryRes>>>(JsonOptions);

            Assert.True(response.IsSuccessStatusCode && body!.Success);
            Assert.Equal(0, body.Pagination!.TotalItems);
        }

        // ---- reviewerId filter (AC21) ----

        [Fact]
        public async Task GetList_FilteredByReviewerId_ReturnsOnlyThatReviewersReviewTasks()
        {
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var otherAssignee = await CreateAuthenticatedClientAsync("Member");
            var taskReviewedByM2 = await CreateTaskAtReviewAsync(mgr.Client, m1);
            await TakeReviewAsync(m2.Client, taskReviewedByM2.Id, taskReviewedByM2.Version);
            var taskNotReviewed = await CreateTaskAtReviewAsync(mgr.Client, otherAssignee);

            var response = await mgr.Client.GetAsync($"api/v1/tasks?status=Review&reviewerId={m2.UserId}&start=1&length=50");
            var body = await response.Content.ReadFromJsonAsync<PaginationResultRes<List<TaskSummaryRes>>>(JsonOptions);

            Assert.True(response.IsSuccessStatusCode && body!.Success);
            Assert.Single(body.Result!, t => t.Id == taskReviewedByM2.Id);
            Assert.DoesNotContain(body.Result!, t => t.Id == taskNotReviewed.Id);
        }

        // ---- ReviewCompleted notification + ActorUserId on every event (AC45) ----

        [Fact]
        public async Task FinishReview_NotifiesTheHolder_WithTheReviewerAsActor()
        {
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);
            var taken = await TakeReviewAsync(m2.Client, task.Id, task.Version);

            await FinishReviewAsync(m2.Client, task.Id, taken.Version);

            await using var context = _dbFixture.CreateContext();
            var notification = await context.Set<TaskNotification>().SingleAsync(n => n.TaskId == task.Id && n.Event == TaskNotificationEvent.ReviewCompleted);
            Assert.Equal(m1.UserId, notification.RecipientUserId);
            Assert.NotNull(notification.ActorUserId);
            Assert.Equal(m2.UserId, notification.ActorUserId);
        }

        [Fact]
        public async Task EveryNewStoredEvent_RecordsANonNullActor_EqualToTheCaller()
        {
            // AC45: Assigned (assign + create), Reopened, ReviewTaken and
            // ReviewCompleted all carry ActorUserId NotNull == the caller,
            // checked in the DB.
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var m3 = await CreateAuthenticatedClientAsync("Member");

            var assignedByCreate = await CreateTaskAsync(mgr.Client, m1.UserId);

            var assignTarget = await CreateInProgressTaskAsync(mgr.Client, m1);
            await AssignAsync(mgr.Client, assignTarget.Id, m3.UserId, assignTarget.Version);

            var legacy = await SeedLegacyDoneTaskAsync(m1.UserId);
            var reopenResponse = await mgr.Client.PutAsJsonAsync($"api/v1/tasks/{legacy.Id}/reopen", new { reason = "check again", version = legacy.Version });
            var reopenBody = await reopenResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(reopenResponse.IsSuccessStatusCode && reopenBody!.Success, reopenBody?.ErrorCode);

            var reviewTask = await CreateTaskAtReviewAsync(mgr.Client, m1);
            var taken = await TakeReviewAsync(m2.Client, reviewTask.Id, reviewTask.Version);
            await FinishReviewAsync(m2.Client, reviewTask.Id, taken.Version);

            await using var context = _dbFixture.CreateContext();

            var assignedByCreateNotification = await context.Set<TaskNotification>().SingleAsync(n => n.TaskId == assignedByCreate.Id && n.Event == TaskNotificationEvent.Assigned);
            Assert.NotNull(assignedByCreateNotification.ActorUserId);
            Assert.Equal(mgr.UserId, assignedByCreateNotification.ActorUserId);

            var assignedByAssignNotification = await context.Set<TaskNotification>().SingleAsync(n => n.TaskId == assignTarget.Id && n.Event == TaskNotificationEvent.Assigned && n.RecipientUserId == m3.UserId);
            Assert.NotNull(assignedByAssignNotification.ActorUserId);
            Assert.Equal(mgr.UserId, assignedByAssignNotification.ActorUserId);

            var reopenedNotification = await context.Set<TaskNotification>().SingleAsync(n => n.TaskId == legacy.Id && n.Event == TaskNotificationEvent.Reopened);
            Assert.NotNull(reopenedNotification.ActorUserId);
            Assert.Equal(mgr.UserId, reopenedNotification.ActorUserId);

            var reviewTakenNotification = await context.Set<TaskNotification>().SingleAsync(n => n.TaskId == reviewTask.Id && n.Event == TaskNotificationEvent.ReviewTaken);
            Assert.NotNull(reviewTakenNotification.ActorUserId);
            Assert.Equal(m2.UserId, reviewTakenNotification.ActorUserId);

            var reviewCompletedNotification = await context.Set<TaskNotification>().SingleAsync(n => n.TaskId == reviewTask.Id && n.Event == TaskNotificationEvent.ReviewCompleted);
            Assert.NotNull(reviewCompletedNotification.ActorUserId);
            Assert.Equal(m2.UserId, reviewCompletedNotification.ActorUserId);
        }

        // ---- Queue excludes a finished review (AC42) ----

        [Fact]
        public async Task ReviewQueue_ExcludesAFinishedReview_AndStepOffReturnsItToTheQueue()
        {
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var m3 = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);
            var taken = await TakeReviewAsync(m2.Client, task.Id, task.Version);
            var finished = await FinishReviewAsync(m2.Client, task.Id, taken.Version);

            Assert.Equal(0, await GetReviewQueueTotalAsync(m3.Client));

            var steppedOffResponse = await mgr.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/step-off-review", new { version = finished.Version, reason = "wrong approval" });
            var steppedOffBody = await steppedOffResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(steppedOffResponse.IsSuccessStatusCode && steppedOffBody!.Success, steppedOffBody?.ErrorCode);

            Assert.Equal(1, await GetReviewQueueTotalAsync(m3.Client));
        }

        // ---- Legacy regression (AC22) ----

        [Fact]
        public async Task GetList_LegacyReturnedForReworkRow_WithNullReason_StillRenders()
        {
            var caller = await CreateAuthenticatedClientAsync("Member");
            await using var context = _dbFixture.CreateContext();
            var task = new TaskItem
            {
                ProjectId = ProjectConstants.DefaultProjectId,
                Title = $"Legacy notification fixture {Guid.NewGuid():N}",
                Status = TaskWorkflowStatus.InProgress,
                Priority = TaskPriority.Normal,
                Version = Guid.NewGuid(),
            };
            context.Add(task);
            await context.SaveChangesAsync();

            context.Add(new TaskNotification
            {
                RecipientUserId = caller.UserId,
                TaskId = task.Id,
                Event = TaskNotificationEvent.ReturnedForRework,
                ActorUserId = null,
                Reason = null,
            });
            await context.SaveChangesAsync();

            var response = await caller.Client.GetAsync("api/v1/notifications");
            var body = await response.Content.ReadFromJsonAsync<PaginationResultRes<List<NotificationRes>>>(JsonOptions);

            Assert.True(response.IsSuccessStatusCode && body!.Success);
            var row = Assert.Single(body.Result!);
            Assert.Equal(TaskNotificationEvent.ReturnedForRework, row.Event);
            Assert.Null(row.Reason);
            Assert.Null(row.Actor);
        }

        // ---- Helpers ----

        private async Task<TaskDetailRes> CreateTaskAsync(HttpClient client, long? assigneeId = null)
        {
            var payload = new Dictionary<string, object?> { ["title"] = $"Events test {Guid.NewGuid():N}" };
            if (assigneeId.HasValue)
            {
                payload["assigneeId"] = assigneeId.Value;
            }

            var response = await client.PostAsJsonAsync("api/v1/tasks", payload);
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(body!.Success, body.Error);
            return body.Result!;
        }

        private async Task<TaskDetailRes> CreateInProgressTaskAsync(HttpClient mover, (HttpClient Client, long UserId) assignee)
        {
            var task = await CreateTaskAsync(mover, assignee.UserId);
            var atTodo = await MoveAsync(mover, task.Id, TaskWorkflowStatus.Todo, task.Version);
            return await MoveAsync(assignee.Client, task.Id, TaskWorkflowStatus.InProgress, atTodo.Version);
        }

        private async Task<TaskDetailRes> CreateTaskAtReviewAsync(HttpClient mover, (HttpClient Client, long UserId) assignee)
        {
            var atInProgress = await CreateInProgressTaskAsync(mover, assignee);
            return await MoveAsync(assignee.Client, atInProgress.Id, TaskWorkflowStatus.Review, atInProgress.Version);
        }

        private async Task<TaskDetailRes> SeedLegacyDoneTaskAsync(long assigneeId)
        {
            await using var context = _dbFixture.CreateContext();
            var task = new TaskItem
            {
                ProjectId = ProjectConstants.DefaultProjectId,
                Title = $"Legacy done {Guid.NewGuid():N}",
                Status = TaskWorkflowStatus.Done,
                Priority = TaskPriority.Normal,
                AssigneeId = assigneeId,
                CompletedAt = DateTimeOffset.UtcNow.AddDays(-30),
                Version = Guid.NewGuid(),
            };
            context.Add(task);
            await context.SaveChangesAsync();

            return new TaskDetailRes { Id = task.Id, Version = task.Version };
        }

        private async Task<TaskDetailRes> MoveAsync(HttpClient client, long id, TaskWorkflowStatus status, Guid version)
        {
            var response = await client.PutAsJsonAsync($"api/v1/tasks/{id}/status", new { status = status.ToString(), version });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(response.IsSuccessStatusCode && body!.Success, $"move to {status} failed: {body?.ErrorCode}");
            return body!.Result!;
        }

        private async Task<TaskDetailRes> AssignAsync(HttpClient client, long id, long? assigneeId, Guid version)
        {
            var response = await client.PutAsJsonAsync($"api/v1/tasks/{id}/assignee", new { assigneeId, version });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(response.IsSuccessStatusCode && body!.Success, $"assign failed: {body?.ErrorCode}");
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

        private async Task<int> GetReviewQueueTotalAsync(HttpClient client)
        {
            var response = await client.GetAsync("api/v1/tasks?reviewQueue=true&start=1&length=1");
            var body = await response.Content.ReadFromJsonAsync<PaginationResultRes<List<TaskSummaryRes>>>(JsonOptions);
            Assert.True(response.IsSuccessStatusCode && body!.Success);
            return body!.Pagination!.TotalItems;
        }

        private async Task<(HttpClient Client, long UserId)> CreateAuthenticatedClientAsync(string? role)
        {
            var userName = $"f11events-{Guid.NewGuid():N}";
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

        // Only for the real-database-failure test above: runs one statement on
        // the explicit connection that test opened (parameterised).
        private static async Task ExecuteAsync(MySqlConnection connection, string sql, long? id = null)
        {
            await using var command = new MySqlCommand(sql, connection);
            if (id.HasValue)
            {
                command.Parameters.AddWithValue("@id", id.Value);
            }

            await command.ExecuteNonQueryAsync();
        }
    }
}
