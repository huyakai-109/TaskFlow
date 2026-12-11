using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using TaskFlow.Api.Models.Responses.Auth;
using TaskFlow.Api.Models.Responses.Base;
using TaskFlow.Api.Models.Responses.TaskHistories;
using TaskFlow.Api.Models.Responses.Tasks;
using TaskFlow.Common.Constants;
using TaskFlow.Common.Constants.Messages;
using TaskFlow.Common.Enums;
using TaskFlow.DataAccess.Entities;
using TaskFlow.Tests.Fixtures;

namespace TaskFlow.Tests.Http
{
    // ADR 0009 / f11 Gate 1: review ownership (AC1-AC15, including AC11a/
    // AC11b and AC13's six steps in order). Bell events (AC16-AC22) are
    // NotificationsEventsControllerTests.
    [Collection(DatabaseCollection.Name)]
    public class TasksReviewControllerTests : IClassFixture<TestWebApplicationFactory>, IAsyncLifetime
    {
        private const string TestPassword = "F11ReviewTest@12345";

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() },
        };

        private readonly TestWebApplicationFactory _factory;
        private readonly DatabaseFixture _dbFixture;

        public TasksReviewControllerTests(TestWebApplicationFactory factory, DatabaseFixture dbFixture)
        {
            _factory = factory;
            _dbFixture = dbFixture;
        }

        public Task InitializeAsync()
        {
            return _dbFixture.ResetTablesAsync("TimeEntries", "TaskNotifications", "TaskHistories", "Tasks");
        }

        public Task DisposeAsync() => Task.CompletedTask;

        // ---- Take review (AC1-AC5) ----

        [Fact]
        public async Task TakeReview_Succeeds_RecordsHistoryAndNotifiesTheHolder()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAtReviewAsync(mover.Client, m1);

            var taken = await TakeReviewAsync(m2.Client, task.Id, task.Version);

            Assert.Equal(m2.UserId, taken.Reviewer!.Id);
            Assert.NotEqual(task.Version, taken.Version);

            await using var context = _dbFixture.CreateContext();
            var history = await context.Set<TaskHistory>().SingleAsync(h => h.TaskId == task.Id && h.Event == TaskHistoryEvent.ReviewTaken);
            Assert.Null(history.FromValue);
            Assert.Equal(m2.UserId.ToString(), history.ToValue);

            var notification = await context.Set<TaskNotification>().SingleAsync(n => n.TaskId == task.Id && n.Event == TaskNotificationEvent.ReviewTaken);
            Assert.Equal(m1.UserId, notification.RecipientUserId);
            Assert.Equal(m2.UserId, notification.ActorUserId);
        }

        [Fact]
        public async Task TakeReview_Refuses_WhenCallerIsTheHolder_WritesNothing()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAtReviewAsync(mover.Client, m1);

            var response = await m1.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/take-review", new { version = task.Version });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(TaskControllerMS.TakeReview.ActorIsAssignee, body!.ErrorCode);

            // Create already wrote one Assigned notification (mover != m1) -
            // the refused take-review must add no ReviewTaken row on top.
            await using var context = _dbFixture.CreateContext();
            Assert.False(await context.Set<TaskHistory>().AnyAsync(h => h.TaskId == task.Id && h.Event == TaskHistoryEvent.ReviewTaken));
            Assert.False(await context.Set<TaskNotification>().AnyAsync(n => n.TaskId == task.Id && n.Event == TaskNotificationEvent.ReviewTaken));
        }

        [Fact]
        public async Task TakeReview_Refuses_AlreadyTaken_WithFreshVersion_AndConflict_WithStaleVersion()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);

            var taken = await TakeReviewAsync(m2.Client, task.Id, task.Version);

            // Fresh version, reviewer already set -> AlreadyTaken.
            var freshResponse = await mgr.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/take-review", new { version = taken.Version });
            var freshBody = await freshResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.Equal(TaskControllerMS.TakeReview.AlreadyTaken, freshBody!.ErrorCode);

            // Stale version -> Conflict (checked before AlreadyTaken).
            var staleResponse = await mgr.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/take-review", new { version = task.Version });
            var staleBody = await staleResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.Equal(TaskControllerMS.TakeReview.Conflict, staleBody!.ErrorCode);
        }

        [Fact]
        public async Task TakeReview_Refuses_WhenTaskIsNotInReview()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAsync(mover.Client, m1.UserId);
            var atTodo = await MoveAsync(mover.Client, task.Id, TaskWorkflowStatus.Todo, task.Version);
            var atInProgress = await MoveAsync(m1.Client, task.Id, TaskWorkflowStatus.InProgress, atTodo.Version);

            var response = await m2.Client.PutAsJsonAsync($"api/v1/tasks/{atInProgress.Id}/take-review", new { version = atInProgress.Version });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

            Assert.Equal(TaskControllerMS.TakeReview.NotInReview, body!.ErrorCode);
        }

        [Fact]
        public async Task TakeReview_TwoCallersRace_SameVersion_ExactlyOneWins_AcrossManyRounds()
        {
            for (var round = 0; round < 10; round++)
            {
                var m1 = await CreateAuthenticatedClientAsync("Member");
                var m2 = await CreateAuthenticatedClientAsync("Member");
                var m3 = await CreateAuthenticatedClientAsync("Member");
                var mover = await CreateAuthenticatedClientAsync("Manager");
                var task = await CreateTaskAtReviewAsync(mover.Client, m1);

                var requestA = m2.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/take-review", new { version = task.Version });
                var requestB = m3.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/take-review", new { version = task.Version });
                await Task.WhenAll(requestA, requestB);

                var responses = new[] { await requestA, await requestB };
                Assert.All(responses, r => Assert.NotEqual(HttpStatusCode.InternalServerError, r.StatusCode));
                Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);

                var failed = responses.Single(r => r.StatusCode != HttpStatusCode.OK);
                var failedBody = await failed.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
                Assert.Equal(TaskControllerMS.TakeReview.Conflict, failedBody!.ErrorCode);

                await using var context = _dbFixture.CreateContext();
                var reloaded = await context.Set<TaskItem>().SingleAsync(t => t.Id == task.Id);
                Assert.True(reloaded.ReviewerId == m2.UserId || reloaded.ReviewerId == m3.UserId);

                Assert.Equal(1, await context.Set<TaskHistory>().CountAsync(h => h.TaskId == task.Id && h.Event == TaskHistoryEvent.ReviewTaken));
                Assert.Equal(1, await context.Set<TaskNotification>().CountAsync(n => n.TaskId == task.Id && n.Event == TaskNotificationEvent.ReviewTaken));
            }
        }

        // ---- R2: leaving Review needs the reviewer (AC6-AC9) ----

        [Fact]
        public async Task Move_Refuses_ReviewToDone_WhenNoReviewer()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);

            var response = await mgr.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/status", new { status = "Done", version = task.Version });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

            Assert.Equal(TaskControllerMS.Move.ReviewerRequired, body!.ErrorCode);
        }

        [Fact]
        public async Task Move_Refuses_ReviewToDone_WhenReviewIsNotFinished_NoRoleOverride()
        {
            // ADR 0010 / f11 Amendment A1 revision to AC7: Review->Done is
            // now ReviewNotFinished (not ActorNotReviewer) once a reviewer
            // is set but has not finished - for every caller, since the
            // reviewer no longer has a Done edge at all (ActorNotAssignee
            // covers the reviewer's own attempt, see the next test).
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var m3 = await CreateAuthenticatedClientAsync("Member");
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var adm = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);
            var taken = await TakeReviewAsync(m2.Client, task.Id, task.Version);

            foreach (var other in new[] { m1, m3, mgr, adm })
            {
                var response = await other.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/status", new { status = "Done", version = taken.Version });
                var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
                Assert.Equal(TaskControllerMS.Move.ReviewNotFinished, body!.ErrorCode);
            }
        }

        [Fact]
        public async Task Move_ReviewToDone_ByTheHolder_AfterFinish_Succeeds_KeepsReviewerAndFinished_SetsCompletedAt()
        {
            // ADR 0010 / f11 Amendment A1 revision to AC8: the reviewer
            // finishes, then the holder (not the reviewer) marks Done - the
            // reviewer's own attempt is now ActorNotAssignee.
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);
            var taken = await TakeReviewAsync(m2.Client, task.Id, task.Version);
            var finished = await FinishReviewAsync(m2.Client, task.Id, taken.Version);

            var reviewerAttempt = await m2.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/status", new { status = "Done", version = finished.Version });
            var reviewerAttemptBody = await reviewerAttempt.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.Equal(TaskControllerMS.Move.ActorNotAssignee, reviewerAttemptBody!.ErrorCode);

            var moved = await MoveAsync(m1.Client, task.Id, TaskWorkflowStatus.Done, finished.Version);

            Assert.Equal(TaskWorkflowStatus.Done, moved.Status);
            Assert.Equal(m2.UserId, moved.Reviewer!.Id);
            Assert.NotNull(moved.ReviewCompletedAt);
            Assert.NotNull(moved.CompletedAt);
        }

        [Fact]
        public async Task Move_ReviewToInProgress_ByTheReviewer_Succeeds_ClearsReviewerId_SendsReturnedForRework()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);
            var taken = await TakeReviewAsync(m2.Client, task.Id, task.Version);

            var moved = await MoveAsync(m2.Client, task.Id, TaskWorkflowStatus.InProgress, taken.Version);

            Assert.Equal(TaskWorkflowStatus.InProgress, moved.Status);
            Assert.Null(moved.Reviewer);

            await using var context = _dbFixture.CreateContext();
            var reloaded = await context.Set<TaskItem>().SingleAsync(t => t.Id == task.Id);
            Assert.Null(reloaded.ReviewerId);

            var notification = await context.Set<TaskNotification>().SingleAsync(n => n.TaskId == task.Id && n.Event == TaskNotificationEvent.ReturnedForRework);
            Assert.Equal(m1.UserId, notification.RecipientUserId);
        }

        // ---- R4 / resubmission (AC10) ----

        [Fact]
        public async Task Resubmit_AfterSentBack_HasNoReviewer_AndIsInTheReviewQueue_ForOthers_NotForTheHolder()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var m3 = await CreateAuthenticatedClientAsync("Member");
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);
            var taken = await TakeReviewAsync(m2.Client, task.Id, task.Version);
            var sentBack = await MoveAsync(m2.Client, task.Id, TaskWorkflowStatus.InProgress, taken.Version);

            var resubmitted = await MoveAsync(m1.Client, task.Id, TaskWorkflowStatus.Review, sentBack.Version);

            Assert.Null(resubmitted.Reviewer);

            var m2Queue = await GetReviewQueueTotalAsync(m2.Client);
            var m3Queue = await GetReviewQueueTotalAsync(m3.Client);
            var m1Queue = await GetReviewQueueTotalAsync(m1.Client);

            Assert.True(m2Queue >= 1);
            Assert.True(m3Queue >= 1);
            Assert.Equal(0, m1Queue);
        }

        // ---- Reopen clears the reviewer (AC11, AC11a, AC11b) ----

        [Fact]
        public async Task Reopen_LegacyDoneTask_EntersReviewWithNoReviewer_AndNotifiesTheHolder()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var legacy = await SeedLegacyDoneTaskAsync(m1.UserId);

            var response = await mgr.Client.PutAsJsonAsync($"api/v1/tasks/{legacy.Id}/reopen", new { reason = "regression", version = legacy.Version });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(response.IsSuccessStatusCode && body!.Success, body?.ErrorCode);

            Assert.Equal(TaskWorkflowStatus.Review, body.Result!.Status);
            Assert.Null(body.Result.Reviewer);

            await using var context = _dbFixture.CreateContext();
            Assert.Equal(1, await context.Set<TaskHistory>().CountAsync(h => h.TaskId == legacy.Id && h.Event == TaskHistoryEvent.Reopened));

            var notification = await context.Set<TaskNotification>().SingleAsync(n => n.TaskId == legacy.Id && n.Event == TaskNotificationEvent.Reopened);
            Assert.Equal(m1.UserId, notification.RecipientUserId);
            Assert.Equal(mgr.UserId, notification.ActorUserId);
            Assert.Equal("regression", notification.Reason);
        }

        [Fact]
        public async Task Reopen_WhenReopenerIsTheHolder_WritesNoNotification_ButDoesWriteHistory()
        {
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var legacy = await SeedLegacyDoneTaskAsync(mgr.UserId);

            await using (var before = _dbFixture.CreateContext())
            {
                Assert.Equal(0, await before.Set<TaskNotification>().CountAsync());
            }

            var response = await mgr.Client.PutAsJsonAsync($"api/v1/tasks/{legacy.Id}/reopen", new { reason = "recheck", version = legacy.Version });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(response.IsSuccessStatusCode && body!.Success, body?.ErrorCode);

            await using var context = _dbFixture.CreateContext();
            Assert.Equal(1, await context.Set<TaskHistory>().CountAsync(h => h.TaskId == legacy.Id && h.Event == TaskHistoryEvent.Reopened));
            Assert.Equal(0, await context.Set<TaskNotification>().CountAsync());
        }

        [Fact]
        public async Task Reopen_AfterTakenAndFinished_MarkedDone_ClearsReviewerAndFinished_AndReentersTheQueue()
        {
            // ADR 0010 / f11 Amendment A1 revision to AC11b: "taken and
            // approved by m2" becomes "taken and finished by m2, marked Done
            // by m1"; reopen clears both ReviewerId and ReviewCompletedAt.
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var m3 = await CreateAuthenticatedClientAsync("Member");
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);
            var taken = await TakeReviewAsync(m2.Client, task.Id, task.Version);
            var finished = await FinishReviewAsync(m2.Client, task.Id, taken.Version);
            var done = await MoveAsync(m1.Client, task.Id, TaskWorkflowStatus.Done, finished.Version);

            var response = await mgr.Client.PutAsJsonAsync($"api/v1/tasks/{done.Id}/reopen", new { reason = "missed case", version = done.Version });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(response.IsSuccessStatusCode && body!.Success, body?.ErrorCode);

            Assert.Equal(TaskWorkflowStatus.Review, body.Result!.Status);
            Assert.Null(body.Result.Reviewer);
            Assert.Null(body.Result.ReviewCompletedAt);

            var m2Queue = await GetReviewQueueTotalAsync(m2.Client);
            var m3Queue = await GetReviewQueueTotalAsync(m3.Client);
            Assert.True(m2Queue >= 1);
            Assert.True(m3Queue >= 1);

            await using var context = _dbFixture.CreateContext();
            var notification = await context.Set<TaskNotification>().SingleAsync(n => n.TaskId == task.Id && n.Event == TaskNotificationEvent.Reopened);
            Assert.Equal(m1.UserId, notification.RecipientUserId);
            Assert.Equal("missed case", notification.Reason);
        }

        // ---- Step off review (AC12, renamed from Release review - A1) ----

        [Fact]
        public async Task StepOffReview_ByTheReviewer_WithoutAReason_Succeeds_AndReentersTheQueue()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);
            var taken = await TakeReviewAsync(m2.Client, task.Id, task.Version);

            var steppedOff = await StepOffReviewAsync(m2.Client, task.Id, taken.Version, reason: null);

            Assert.Null(steppedOff.Reviewer);

            await using var context = _dbFixture.CreateContext();
            var history = await context.Set<TaskHistory>().SingleAsync(h => h.TaskId == task.Id && h.Event == TaskHistoryEvent.ReviewSteppedOff);
            Assert.Equal(m2.UserId.ToString(), history.FromValue);
            Assert.Null(history.Reason);
        }

        [Fact]
        public async Task StepOffReview_ByANonReviewerWithoutAssignAnyone_IsRefused()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var m3 = await CreateAuthenticatedClientAsync("Member");
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);
            var taken = await TakeReviewAsync(m2.Client, task.Id, task.Version);

            var response = await m3.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/step-off-review", new { version = taken.Version });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

            Assert.Equal(TaskControllerMS.StepOffReview.NotPermitted, body!.ErrorCode);
        }

        [Fact]
        public async Task StepOffReview_ByAManagerWithoutAReason_RequiresOne_ThenSucceedsWithOne()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);
            var taken = await TakeReviewAsync(m2.Client, task.Id, task.Version);

            await using var before = _dbFixture.CreateContext();
            var notificationCountBeforeStepOff = await before.Set<TaskNotification>().CountAsync(n => n.TaskId == task.Id);

            var withoutReasonResponse = await mgr.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/step-off-review", new { version = taken.Version });
            var withoutReasonBody = await withoutReasonResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.Equal(TaskControllerMS.StepOffReview.ReasonRequired, withoutReasonBody!.ErrorCode);

            var steppedOff = await StepOffReviewAsync(mgr.Client, task.Id, taken.Version, reason: "mx left");

            Assert.Null(steppedOff.Reviewer);
            await using var context = _dbFixture.CreateContext();
            var history = await context.Set<TaskHistory>().SingleAsync(h => h.TaskId == task.Id && h.Event == TaskHistoryEvent.ReviewSteppedOff);
            Assert.Equal("mx left", history.Reason);
            Assert.Equal(mgr.UserId, history.ActorUserId);

            // R3: step-off never writes a notification - count is unchanged
            // from before the step-off calls (Create's Assigned row and m2's
            // ReviewTaken row both predate it).
            Assert.Equal(notificationCountBeforeStepOff, await context.Set<TaskNotification>().CountAsync(n => n.TaskId == task.Id));
        }

        [Fact]
        public async Task StepOffReview_ByTheReviewer_AfterFinish_IsRefused_AlreadyFinished()
        {
            // ADR 0010 / f11 Amendment A1 R3: once a review is finished, the
            // reviewer may no longer step off their own review (use Send
            // back instead).
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);
            var taken = await TakeReviewAsync(m2.Client, task.Id, task.Version);
            var finished = await FinishReviewAsync(m2.Client, task.Id, taken.Version);

            await using var before = _dbFixture.CreateContext();
            var historyCountBefore = await before.Set<TaskHistory>().CountAsync(h => h.TaskId == task.Id);

            var response = await m2.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/step-off-review", new { version = finished.Version });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

            Assert.Equal(TaskControllerMS.StepOffReview.AlreadyFinished, body!.ErrorCode);

            await using var context = _dbFixture.CreateContext();
            Assert.Equal(historyCountBefore, await context.Set<TaskHistory>().CountAsync(h => h.TaskId == task.Id));
        }

        // ---- Deactivated reviewer (AC13, six steps in order) ----

        [Fact]
        public async Task DeactivatedReviewer_SixStepFlow_InOrder()
        {
            // f11 AC13's own fixture: assignee (holder) is m2; m1 is an
            // ordinary third party, neither holder nor reviewer, until it
            // takes the review at step 6.
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var mx = await CreateAuthenticatedClientAsync("Member");
            var mgr = await CreateAuthenticatedClientAsync("Manager");

            // AC44: display names so the step-off message is meaningful.
            await SetDisplayNameAsync(mgr.UserId, "Huy Truong");
            await SetDisplayNameAsync(mx.UserId, "Max Le");

            var task = await CreateTaskAtReviewAsync(mgr.Client, m2);
            var taken = await TakeReviewAsync(mx.Client, task.Id, task.Version);
            await DeactivateAsync(mx.UserId);

            // Step 1: GET reflects mx as the reviewer; GET /users shows isActive:false.
            var getResponse = await m2.Client.GetAsync($"api/v1/tasks/{task.Id}");
            var getBody = await getResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.Equal(mx.UserId, getBody!.Result!.Reviewer!.Id);
            var current = getBody.Result;

            // Step 2: m1 (neither holder nor reviewer) cannot move it out of
            // Review - the deactivated reviewer has not finished, so this is
            // now ReviewNotFinished (A1 revision to AC13 step 2, was
            // ActorNotReviewer); status/version untouched.
            var blockedResponse = await m1.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/status", new { status = "Done", version = current.Version });
            var blockedBody = await blockedResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.Equal(TaskControllerMS.Move.ReviewNotFinished, blockedBody!.ErrorCode);

            await using (var check = _dbFixture.CreateContext())
            {
                var reloaded = await check.Set<TaskItem>().SingleAsync(t => t.Id == task.Id);
                Assert.Equal(TaskWorkflowStatus.Review, reloaded.Status);
                Assert.Equal(mx.UserId, reloaded.ReviewerId);
                Assert.Equal(current.Version, reloaded.Version);
            }

            // Step 3: mgr steps off without a reason - refused.
            var noReasonResponse = await mgr.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/step-off-review", new { version = current.Version });
            var noReasonBody = await noReasonResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.Equal(TaskControllerMS.StepOffReview.ReasonRequired, noReasonBody!.ErrorCode);

            await using (var check = _dbFixture.CreateContext())
            {
                var reloaded = await check.Set<TaskItem>().SingleAsync(t => t.Id == task.Id);
                Assert.Equal(mx.UserId, reloaded.ReviewerId);
            }

            // Step 4: mgr steps off with a reason - succeeds. AC44: the
            // message is asserted verbatim.
            var steppedOff = await StepOffReviewAsync(mgr.Client, task.Id, current.Version, reason: "mx left");
            Assert.Null(steppedOff.Reviewer);

            await using (var check = _dbFixture.CreateContext())
            {
                var history = await check.Set<TaskHistory>().SingleAsync(h => h.TaskId == task.Id && h.Event == TaskHistoryEvent.ReviewSteppedOff);
                Assert.Equal(mgr.UserId, history.ActorUserId);
                Assert.Equal(mx.UserId.ToString(), history.FromValue);
                Assert.Equal("mx left", history.Reason);

                // R3: step-off never writes a notification - only Create's
                // Assigned row (mgr != m2) and mx's original ReviewTaken row,
                // both from earlier in this flow, exist for this task.
                Assert.Equal(1, await check.Set<TaskNotification>().CountAsync(n => n.TaskId == task.Id && n.Event == TaskNotificationEvent.Assigned));
                Assert.Equal(1, await check.Set<TaskNotification>().CountAsync(n => n.TaskId == task.Id && n.Event == TaskNotificationEvent.ReviewTaken));
                Assert.Equal(2, await check.Set<TaskNotification>().CountAsync(n => n.TaskId == task.Id));

                var historyResponse = await mgr.Client.GetAsync($"api/v1/tasks/{task.Id}/history?start=1&length=50");
                var historyBody = await historyResponse.Content.ReadFromJsonAsync<PaginationResultRes<List<TaskHistoryRes>>>(JsonOptions);
                Assert.True(historyResponse.IsSuccessStatusCode && historyBody!.Success, historyBody?.ErrorCode);
                var steppedOffEntry = Assert.Single(historyBody.Result!, h => h.Event == TaskHistoryEvent.ReviewSteppedOff);
                Assert.Equal("Huy Truong stepped Max Le off the review: mx left", steppedOffEntry.Message);
            }

            // Step 5: the holder (m2) still cannot take their own review.
            var holderTakeResponse = await m2.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/take-review", new { version = steppedOff.Version });
            var holderTakeBody = await holderTakeResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.Equal(TaskControllerMS.TakeReview.ActorIsAssignee, holderTakeBody!.ErrorCode);

            // Step 6: m1 takes it - succeeds, notifies m2 (the holder).
            var retaken = await TakeReviewAsync(m1.Client, task.Id, steppedOff.Version);
            Assert.Equal(m1.UserId, retaken.Reviewer!.Id);

            await using (var check = _dbFixture.CreateContext())
            {
                var history = await check.Set<TaskHistory>().SingleAsync(h => h.TaskId == task.Id && h.Event == TaskHistoryEvent.ReviewTaken && h.ToValue == m1.UserId.ToString());
                Assert.NotNull(history);
                var notification = await check.Set<TaskNotification>().SingleAsync(n => n.TaskId == task.Id && n.Event == TaskNotificationEvent.ReviewTaken && n.ActorUserId == m1.UserId);
                Assert.Equal(m2.UserId, notification.RecipientUserId);
            }
        }

        // ---- allowedTransitions by role (AC14) ----

        [Fact]
        public async Task AllowedTransitions_FromReview_OnlyOfferInProgress_ToTheReviewer_AndDone_ToTheHolder_AfterFinish()
        {
            // ADR 0010 / f11 Amendment A1 revision to AC14: the reviewer is
            // now offered only [InProgress] (never Done); the holder is
            // offered [] before Finish and [Done] after.
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var m3 = await CreateAuthenticatedClientAsync("Member");
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);
            var taken = await TakeReviewAsync(m2.Client, task.Id, task.Version);

            var reviewerViewBeforeFinish = await GetTaskAsync(m2.Client, task.Id);
            Assert.DoesNotContain(reviewerViewBeforeFinish.AllowedTransitions, t => t.Status == nameof(TaskWorkflowStatus.Done));
            Assert.Contains(reviewerViewBeforeFinish.AllowedTransitions, t => t.Status == nameof(TaskWorkflowStatus.InProgress));

            var holderViewBeforeFinish = await GetTaskAsync(m1.Client, task.Id);
            Assert.Empty(holderViewBeforeFinish.AllowedTransitions);

            var otherView = await GetTaskAsync(m3.Client, task.Id);
            Assert.Empty(otherView.AllowedTransitions);
            Assert.False(otherView.CanTakeReview);

            await FinishReviewAsync(m2.Client, task.Id, taken.Version);

            var reviewerViewAfterFinish = await GetTaskAsync(m2.Client, task.Id);
            Assert.Equal([nameof(TaskWorkflowStatus.InProgress)], reviewerViewAfterFinish.AllowedTransitions.Select(t => t.Status));

            var holderViewAfterFinish = await GetTaskAsync(m1.Client, task.Id);
            Assert.Equal([nameof(TaskWorkflowStatus.Done)], holderViewAfterFinish.AllowedTransitions.Select(t => t.Status));
        }

        // ---- Permissions and seed ids (AC15) ----

        [Fact]
        public async Task TakeReview_And_StepOffReview_Return401_WhenAnonymous()
        {
            var anonymous = _factory.CreateClient();

            var takeResponse = await anonymous.PutAsJsonAsync("api/v1/tasks/1/take-review", new { version = Guid.NewGuid() });
            var finishResponse = await anonymous.PutAsJsonAsync("api/v1/tasks/1/finish-review", new { version = Guid.NewGuid() });
            var stepOffResponse = await anonymous.PutAsJsonAsync("api/v1/tasks/1/step-off-review", new { version = Guid.NewGuid() });

            Assert.Equal(HttpStatusCode.Unauthorized, takeResponse.StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, finishResponse.StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, stepOffResponse.StatusCode);
        }

        [Fact]
        public async Task TakeReview_Returns403_WhenCallerHasNoReviewTasksPermission()
        {
            // AC15: every seeded role carries ReviewTasks after M2, so this
            // needs a crafted role with everything else a holder needs
            // (ViewTasks/CreateTasks/UpdateTasks/MoveTasks/AssignTasks) but
            // not ReviewTasks - role: null lacks those too, which would 403
            // on advancing the task to Review rather than on take-review.
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var noReviewTasks = await CreateClientWithoutReviewTasksAsync();
            var task = await CreateTaskAtReviewAsync(mgr.Client, noReviewTasks);

            var response = await noReviewTasks.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/take-review", new { version = task.Version });

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        [Fact]
        public async Task SeededReviewTasksPermission_ExistsForAllThreeRoles_WithTheirDocumentedIds()
        {
            await using var context = _dbFixture.CreateContext();
            var rows = await context.Set<RoleClaim>()
                .Where(c => c.ClaimValue == "ReviewTasks")
                .ToListAsync();

            // f12 PR1 (RemoveAdminProjectPermissions): Admin's row 18 is deleted.
            Assert.DoesNotContain(rows, c => c.RoleId == 1);
            Assert.Contains(rows, c => c.Id == 1017 && c.RoleId == 3);
            Assert.Contains(rows, c => c.Id == 2006 && c.RoleId == 4);
        }

        [Fact]
        public async Task Login_And_Refresh_Permissions_IncludeReviewTasks_ForManagerAndMember()
        {
            // AC15: asserted directly on the envelope's permissions[], for
            // both login and refresh, not just inferred from a 403/non-403
            // on some other endpoint.
            const string password = "F11ReviewTest@12345";

            // f12 PR1: Admin no longer holds ReviewTasks (only ManageUsers); its
            // absence is asserted in AdminPermissionMatrixTests.
            foreach (var role in new[] { "Manager", "Member" })
            {
                var userName = $"f11perms-{role}-{Guid.NewGuid():N}";
                long userId;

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

                    var createResult = await userManager.CreateAsync(user, password);
                    Assert.True(createResult.Succeeded, string.Join("; ", createResult.Errors.Select(e => e.Description)));
                    userId = user.Id;
                }

                await using (var context = _dbFixture.CreateContext())
                {
                    var roleEntity = await context.Set<Role>().SingleAsync(r => r.Name == role);
                    context.Add(new UserRole { UserId = userId, RoleId = roleEntity.Id });
                    await context.SaveChangesAsync();
                }

                var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { HandleCookies = false });
                var deviceGuid = Guid.NewGuid();

                var loginResponse = await client.PostAsJsonAsync("api/v1/auth/login", new { deviceGuid, username = userName, password });
                var loginBody = await loginResponse.Content.ReadFromJsonAsync<ResultRes<LoginRes>>();
                Assert.True(loginResponse.IsSuccessStatusCode && loginBody!.Success, $"login failed for {role}: {loginBody?.Error}");
                Assert.Contains(Permissions.Tasks.ReviewTasks, loginBody.Result!.Permissions);

                var refreshCookie = ExtractSetCookieValue(loginResponse, "refreshToken");
                var expiredAccessToken = MintAccessToken(userId, DateTimeOffset.UtcNow.AddMinutes(-1));

                using var refreshRequest = new HttpRequestMessage(HttpMethod.Put, "api/v1/auth/refresh")
                {
                    Content = JsonContent.Create(new { deviceGuid, token = expiredAccessToken }),
                };
                refreshRequest.Headers.Add("Cookie", $"refreshToken={refreshCookie}");

                var refreshResponse = await client.SendAsync(refreshRequest);
                var refreshBody = await refreshResponse.Content.ReadFromJsonAsync<ResultRes<RefreshTokenRes>>();
                Assert.True(refreshResponse.IsSuccessStatusCode && refreshBody!.Success, $"refresh failed for {role}: {refreshBody?.Error}");
                Assert.Contains(Permissions.Tasks.ReviewTasks, refreshBody.Result!.Permissions);
            }
        }

        private static string ExtractSetCookieValue(HttpResponseMessage response, string name)
        {
            Assert.True(response.Headers.TryGetValues("Set-Cookie", out var cookies), "expected a Set-Cookie header");
            var prefix = $"{name}=";
            var cookie = cookies!.First(c => c.StartsWith(prefix, StringComparison.Ordinal));
            var value = cookie[prefix.Length..];
            var semicolonIndex = value.IndexOf(';');
            return semicolonIndex >= 0 ? value[..semicolonIndex] : value;
        }

        // Precedent: RefreshTokenTests.MintAccessToken - mints a token with
        // the real API's own JWT secret/issuer/audience but a caller-chosen
        // (already expired) expiry, so refresh's "token expired" branch is
        // reachable without waiting on real time.
        private string MintAccessToken(long userId, DateTimeOffset expiresAt)
        {
            var configuration = _factory.Services.GetRequiredService<IConfiguration>();
            var secret = configuration.GetSection("Security:Jwt:Secret").Get<string>()!;

            var tokenDescriptor = new SecurityTokenDescriptor
            {
                Subject = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString())]),
                NotBefore = expiresAt.UtcDateTime.AddMinutes(-10),
                Expires = expiresAt.UtcDateTime,
                SigningCredentials = new SigningCredentials(
                    new SymmetricSecurityKey(Encoding.ASCII.GetBytes(secret)), SecurityAlgorithms.HmacSha512Signature),
                Audience = configuration.GetSection("Security:Jwt:Audience").Get<string>(),
                Issuer = configuration.GetSection("Security:Jwt:Issuer").Get<string>(),
            };

            var tokenHandler = new JwtSecurityTokenHandler();
            return tokenHandler.WriteToken(tokenHandler.CreateToken(tokenDescriptor));
        }

        // ---- Helpers ----

        private async Task<TaskDetailRes> CreateTaskAsync(HttpClient client, long? assigneeId = null)
        {
            var payload = new Dictionary<string, object?> { ["title"] = $"Review test {Guid.NewGuid():N}" };
            if (assigneeId.HasValue)
            {
                payload["assigneeId"] = assigneeId.Value;
            }

            var response = await client.PostAsJsonAsync("api/v1/tasks", payload);
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(body!.Success, body.Error);
            return body.Result!;
        }

        // Walks a fresh task Backlog -> Todo (mover) -> InProgress -> Review
        // (the assignee, D11 holder-only), leaving it unreviewed.
        private async Task<TaskDetailRes> CreateTaskAtReviewAsync(HttpClient mover, (HttpClient Client, long UserId) assignee)
        {
            var task = await CreateTaskAsync(mover, assignee.UserId);
            var atTodo = await MoveAsync(mover, task.Id, TaskWorkflowStatus.Todo, task.Version);
            var atInProgress = await MoveAsync(assignee.Client, task.Id, TaskWorkflowStatus.InProgress, atTodo.Version);
            return await MoveAsync(assignee.Client, task.Id, TaskWorkflowStatus.Review, atInProgress.Version);
        }

        // R7: a legacy Done task with no reviewer ever recorded - seeded
        // directly, since no reviewer existed before this migration.
        private async Task<TaskDetailRes> SeedLegacyDoneTaskAsync(long assigneeId)
        {
            await using var context = _dbFixture.CreateContext();
            var task = new TaskItem
            {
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

        private async Task DeactivateAsync(long userId)
        {
            await using var context = _dbFixture.CreateContext();
            var user = await context.Set<User>().SingleAsync(u => u.Id == userId);
            user.DeactivatedAt = DateTimeOffset.UtcNow;
            await context.SaveChangesAsync();
        }

        private async Task SetDisplayNameAsync(long userId, string displayName)
        {
            await using var context = _dbFixture.CreateContext();
            var user = await context.Set<User>().SingleAsync(u => u.Id == userId);
            user.DisplayName = displayName;
            await context.SaveChangesAsync();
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

        private async Task<TaskDetailRes> StepOffReviewAsync(HttpClient client, long id, Guid version, string? reason)
        {
            var response = await client.PutAsJsonAsync($"api/v1/tasks/{id}/step-off-review", new { version, reason });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(response.IsSuccessStatusCode && body!.Success, $"step off review failed: {body?.ErrorCode}");
            return body!.Result!;
        }

        private async Task<TaskDetailRes> GetTaskAsync(HttpClient client, long id)
        {
            var response = await client.GetAsync($"api/v1/tasks/{id}");
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(response.IsSuccessStatusCode && body!.Success, $"get failed: {body?.ErrorCode}");
            return body!.Result!;
        }

        private async Task<int> GetReviewQueueTotalAsync(HttpClient client)
        {
            var response = await client.GetAsync("api/v1/tasks?reviewQueue=true&start=1&length=1");
            var body = await response.Content.ReadFromJsonAsync<PaginationResultRes<List<TaskSummaryRes>>>(JsonOptions);
            Assert.True(response.IsSuccessStatusCode && body!.Success);
            return body!.Pagination!.TotalItems;
        }

        // AC15: every seeded role carries ReviewTasks after M2 - a caller
        // with the Member permission set minus ReviewTasks needs a crafted
        // role, seeded directly (CreateAuthenticatedClientAsync resolves any
        // role by name, so this reuses it once the role exists).
        private async Task<(HttpClient Client, long UserId)> CreateClientWithoutReviewTasksAsync()
        {
            var roleName = $"NoReviewTasks-{Guid.NewGuid():N}";

            await using (var context = _dbFixture.CreateContext())
            {
                var role = new Role { Name = roleName, NormalizedName = roleName.ToUpperInvariant(), DisplayName = roleName };
                context.Add(role);
                await context.SaveChangesAsync();

                foreach (var permission in RolePolicies.Member.AllowedPermissions.Where(p => p != Permissions.Tasks.ReviewTasks))
                {
                    context.Add(new RoleClaim { RoleId = role.Id, ClaimType = RolePolicies.ClaimType, ClaimValue = permission });
                }

                await context.SaveChangesAsync();
            }

            return await CreateAuthenticatedClientAsync(roleName);
        }

        private async Task<(HttpClient Client, long UserId)> CreateAuthenticatedClientAsync(string? role)
        {
            var userName = $"f11review-{Guid.NewGuid():N}";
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
