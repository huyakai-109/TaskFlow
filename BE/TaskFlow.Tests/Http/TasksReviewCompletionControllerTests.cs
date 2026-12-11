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
using TaskFlow.Api.Models.Responses.TaskHistories;
using TaskFlow.Api.Models.Responses.Tasks;
using TaskFlow.Common.Constants;
using TaskFlow.Common.Constants.Messages;
using TaskFlow.Common.Enums;
using TaskFlow.DataAccess.Entities;
using TaskFlow.Tests.Fixtures;

namespace TaskFlow.Tests.Http
{
    // ADR 0010 / f11 Amendment A1: Finish review, the Done rule
    // (RequiresReviewCompleted), Step off's AlreadyFinished and the history
    // name fixes. AC34-AC44, AC48.
    [Collection(DatabaseCollection.Name)]
    public class TasksReviewCompletionControllerTests : IClassFixture<TestWebApplicationFactory>, IAsyncLifetime
    {
        private const string TestPassword = "F11A1Test@12345";

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() },
        };

        private readonly TestWebApplicationFactory _factory;
        private readonly DatabaseFixture _dbFixture;

        public TasksReviewCompletionControllerTests(TestWebApplicationFactory factory, DatabaseFixture dbFixture)
        {
            _factory = factory;
            _dbFixture = dbFixture;
        }

        public Task InitializeAsync()
        {
            return _dbFixture.ResetTablesAsync("TimeEntries", "TaskNotifications", "TaskHistories", "Tasks");
        }

        public Task DisposeAsync() => Task.CompletedTask;

        // ---- AC34: Finish review succeeds ----

        [Fact]
        public async Task FinishReview_ByTheReviewer_Succeeds_SetsCompletedAt_NotifiesTheHolder()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);
            var taken = await TakeReviewAsync(m2.Client, task.Id, task.Version);

            var finished = await FinishReviewAsync(m2.Client, task.Id, taken.Version);

            Assert.Equal(TaskWorkflowStatus.Review, finished.Status);
            Assert.Equal(m2.UserId, finished.Reviewer!.Id);
            Assert.NotNull(finished.ReviewCompletedAt);
            Assert.NotEqual(taken.Version, finished.Version);
            Assert.False(finished.CanFinishReview);
            Assert.False(finished.CanStepOffReview);
            Assert.Equal([nameof(TaskWorkflowStatus.InProgress)], finished.AllowedTransitions.Select(t => t.Status));

            await using var context = _dbFixture.CreateContext();
            var history = await context.Set<TaskHistory>().SingleAsync(h => h.TaskId == task.Id && h.Event == TaskHistoryEvent.ReviewCompleted);
            Assert.Null(history.FromValue);
            Assert.Equal(m2.UserId.ToString(), history.ToValue);
            Assert.Null(history.Reason);

            var notification = await context.Set<TaskNotification>().SingleAsync(n => n.TaskId == task.Id && n.Event == TaskNotificationEvent.ReviewCompleted);
            Assert.Equal(m1.UserId, notification.RecipientUserId);
            Assert.NotNull(notification.ActorUserId);
            Assert.Equal(m2.UserId, notification.ActorUserId);
        }

        // ---- AC35: Finish refusals, each writing nothing ----

        [Fact]
        public async Task FinishReview_Refuses_WhenNoReviewer_WritesNothing()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m3 = await CreateAuthenticatedClientAsync("Member");
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);

            await AssertFinishRejectedWithNoSideEffectsAsync(m3.Client, task.Id, task.Version, TaskControllerMS.FinishReview.NoReviewer);
        }

        [Fact]
        public async Task FinishReview_Refuses_WhenCallerIsNotTheReviewer_ForMemberAndTwoManagers_WritesNothing()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var m3 = await CreateAuthenticatedClientAsync("Member");
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var adm = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);
            var taken = await TakeReviewAsync(m2.Client, task.Id, task.Version);

            foreach (var other in new[] { m3, mgr, adm })
            {
                await AssertFinishRejectedWithNoSideEffectsAsync(other.Client, task.Id, taken.Version, TaskControllerMS.FinishReview.NotReviewer);
            }
        }

        [Fact]
        public async Task FinishReview_Refuses_WhenTaskIsNotInReview_WritesNothing()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAsync(mover.Client, m1.UserId);
            var atTodo = await MoveAsync(mover.Client, task.Id, TaskWorkflowStatus.Todo, task.Version);
            var atInProgress = await MoveAsync(m1.Client, task.Id, TaskWorkflowStatus.InProgress, atTodo.Version);

            await AssertFinishRejectedWithNoSideEffectsAsync(m1.Client, atInProgress.Id, atInProgress.Version, TaskControllerMS.FinishReview.NotInReview);
        }

        [Fact]
        public async Task FinishReview_Refuses_WhenTaskDoesNotExist()
        {
            var m2 = await CreateAuthenticatedClientAsync("Member");

            var response = await m2.Client.PutAsJsonAsync("api/v1/tasks/999999/finish-review", new { version = Guid.NewGuid() });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

            Assert.Equal(TaskControllerMS.FinishReview.NotFound, body!.ErrorCode);
        }

        [Fact]
        public async Task FinishReview_Refuses_WithStaleVersion_Conflict()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);
            var taken = await TakeReviewAsync(m2.Client, task.Id, task.Version);

            await AssertFinishRejectedWithNoSideEffectsAsync(m2.Client, task.Id, task.Version, TaskControllerMS.FinishReview.Conflict);
        }

        [Fact]
        public async Task FinishReview_Refuses_WhenAlreadyFinished_WithFreshVersion_WritesNothing()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);
            var taken = await TakeReviewAsync(m2.Client, task.Id, task.Version);
            var finished = await FinishReviewAsync(m2.Client, task.Id, taken.Version);

            await AssertFinishRejectedWithNoSideEffectsAsync(m2.Client, task.Id, finished.Version, TaskControllerMS.FinishReview.AlreadyFinished);
        }

        [Fact]
        public async Task FinishReview_Returns401_WhenAnonymous_And403_WithoutReviewTasks()
        {
            var anonymous = _factory.CreateClient();
            var anonymousResponse = await anonymous.PutAsJsonAsync("api/v1/tasks/1/finish-review", new { version = Guid.NewGuid() });
            Assert.Equal(HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);

            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var noReviewTasks = await CreateClientWithoutReviewTasksAsync();
            var task = await CreateTaskAtReviewAsync(mgr.Client, noReviewTasks);

            var response = await noReviewTasks.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/finish-review", new { version = task.Version });
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        // ---- AC36: the Done rule ----

        [Fact]
        public async Task Move_ReviewToDone_Refuses_UntilFinished_ForEveryCaller_ThenSucceeds_ForTheHolderOnly()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var m3 = await CreateAuthenticatedClientAsync("Member");
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);
            var taken = await TakeReviewAsync(m2.Client, task.Id, task.Version);

            foreach (var caller in new[] { m1, m2, mgr })
            {
                var response = await caller.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/status", new { status = "Done", version = taken.Version });
                var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
                Assert.Equal(TaskControllerMS.Move.ReviewNotFinished, body!.ErrorCode);
            }

            var finished = await FinishReviewAsync(m2.Client, task.Id, taken.Version);

            foreach (var caller in new[] { m2, mgr, await CreateAuthenticatedClientAsync("Manager"), m3 })
            {
                var response = await caller.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/status", new { status = "Done", version = finished.Version });
                var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
                Assert.Equal(TaskControllerMS.Move.ActorNotAssignee, body!.ErrorCode);
            }

            await using (var check = _dbFixture.CreateContext())
            {
                var reloaded = await check.Set<TaskItem>().SingleAsync(t => t.Id == task.Id);
                Assert.Equal(TaskWorkflowStatus.Review, reloaded.Status);
                Assert.Equal(finished.Version, reloaded.Version);
            }

            var done = await MoveAsync(m1.Client, task.Id, TaskWorkflowStatus.Done, finished.Version);

            Assert.Equal(TaskWorkflowStatus.Done, done.Status);
            Assert.Equal(m2.UserId, done.Reviewer!.Id);
            Assert.NotNull(done.ReviewCompletedAt);
            Assert.NotNull(done.CompletedAt);

            await using var context = _dbFixture.CreateContext();
            var statusChangedCount = await context.Set<TaskHistory>().CountAsync(h => h.TaskId == task.Id && h.Event == TaskHistoryEvent.StatusChanged && h.ToValue == nameof(TaskWorkflowStatus.Done));
            Assert.Equal(1, statusChangedCount);
            var doneEntry = await context.Set<TaskHistory>().SingleAsync(h => h.TaskId == task.Id && h.Event == TaskHistoryEvent.StatusChanged && h.ToValue == nameof(TaskWorkflowStatus.Done));
            Assert.Equal(m1.UserId, doneEntry.ActorUserId);

            // AC36: "no new notification" on the Done move itself - exactly
            // the one ReviewCompleted row Finish wrote earlier, none added
            // by Done.
            Assert.Equal(1, await context.Set<TaskNotification>().CountAsync(n => n.TaskId == task.Id && n.Event == TaskNotificationEvent.ReviewCompleted));
        }

        // ---- AC37: Send back after Finish ----

        [Fact]
        public async Task Move_ReviewToInProgress_AfterFinish_ClearsReviewerAndFinished_AndResubmitIsClean()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var m3 = await CreateAuthenticatedClientAsync("Member");
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);
            var taken = await TakeReviewAsync(m2.Client, task.Id, task.Version);
            var finished = await FinishReviewAsync(m2.Client, task.Id, taken.Version);

            var sentBack = await MoveAsync(m2.Client, task.Id, TaskWorkflowStatus.InProgress, finished.Version);

            Assert.Null(sentBack.Reviewer);
            Assert.Null(sentBack.ReviewCompletedAt);

            await using var context = _dbFixture.CreateContext();
            Assert.Equal(1, await context.Set<TaskNotification>().CountAsync(n => n.TaskId == task.Id && n.Event == TaskNotificationEvent.ReturnedForRework));

            var resubmitted = await MoveAsync(m1.Client, task.Id, TaskWorkflowStatus.Review, sentBack.Version);
            Assert.Null(resubmitted.Reviewer);
            Assert.Null(resubmitted.ReviewCompletedAt);

            Assert.True(await GetReviewQueueTotalAsync(m2.Client) >= 1);
            Assert.True(await GetReviewQueueTotalAsync(m3.Client) >= 1);
            Assert.Equal(0, await GetReviewQueueTotalAsync(m1.Client));
        }

        // ---- AC38: Step off ----

        [Fact]
        public async Task StepOffReview_FiveScenarios_InOrder()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var m3 = await CreateAuthenticatedClientAsync("Member");
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);

            // (1) in review, not finished: self step-off, no reason -> 200.
            var taken1 = await TakeReviewAsync(m2.Client, task.Id, task.Version);
            var steppedOff1 = await StepOffReviewAsync(m2.Client, task.Id, taken1.Version, reason: null);
            Assert.Null(steppedOff1.Reviewer);
            Assert.Null(steppedOff1.ReviewCompletedAt);

            await using (var check = _dbFixture.CreateContext())
            {
                var history = await check.Set<TaskHistory>().SingleAsync(h => h.TaskId == task.Id && h.Event == TaskHistoryEvent.ReviewSteppedOff);
                Assert.Equal(m2.UserId.ToString(), history.FromValue);
                Assert.Null(history.Reason);
                Assert.Equal(0, await check.Set<TaskNotification>().CountAsync(n => n.TaskId == task.Id && n.Event != TaskNotificationEvent.Assigned && n.Event != TaskNotificationEvent.ReviewTaken));
            }

            Assert.True(await GetReviewQueueTotalAsync(m3.Client) >= 1);

            // (2) m2 retakes and finishes, then steps off -> AlreadyFinished.
            var taken2 = await TakeReviewAsync(m2.Client, task.Id, steppedOff1.Version);
            var finished2 = await FinishReviewAsync(m2.Client, task.Id, taken2.Version);

            await using (var before = _dbFixture.CreateContext())
            {
                var historyCountBefore = await before.Set<TaskHistory>().CountAsync(h => h.TaskId == task.Id);
                var response = await m2.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/step-off-review", new { version = finished2.Version });
                var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
                Assert.Equal(TaskControllerMS.StepOffReview.AlreadyFinished, body!.ErrorCode);

                await using var after = _dbFixture.CreateContext();
                Assert.Equal(historyCountBefore, await after.Set<TaskHistory>().CountAsync(h => h.TaskId == task.Id));
            }

            // (3) m3 (not the reviewer, lacks AssignAnyone) -> NotPermitted.
            var m3Response = await m3.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/step-off-review", new { version = finished2.Version });
            var m3Body = await m3Response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.Equal(TaskControllerMS.StepOffReview.NotPermitted, m3Body!.ErrorCode);

            // (4) mgr, no reason -> ReasonRequired.
            var noReasonResponse = await mgr.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/step-off-review", new { version = finished2.Version });
            var noReasonBody = await noReasonResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.Equal(TaskControllerMS.StepOffReview.ReasonRequired, noReasonBody!.ErrorCode);

            // (5) mgr, with "wrong approval" -> 200: Manager/Admin may step a
            // reviewer off even a finished review (decision 3, revokes it).
            var steppedOff5 = await StepOffReviewAsync(mgr.Client, task.Id, finished2.Version, reason: "wrong approval");
            Assert.Null(steppedOff5.Reviewer);
            Assert.Null(steppedOff5.ReviewCompletedAt);

            await using (var check = _dbFixture.CreateContext())
            {
                var history = await check.Set<TaskHistory>().Where(h => h.TaskId == task.Id && h.Event == TaskHistoryEvent.ReviewSteppedOff).OrderByDescending(h => h.Id).FirstAsync();
                Assert.Equal(mgr.UserId, history.ActorUserId);
                Assert.Equal(m2.UserId.ToString(), history.FromValue);
                Assert.Equal("wrong approval", history.Reason);
            }

            Assert.True(await GetReviewQueueTotalAsync(m3.Client) >= 1);
        }

        // ---- AC39: Reopen clears both ----

        [Fact]
        public async Task Reopen_AfterFinishedAndDone_ClearsReviewerAndFinished()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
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

            await using var context = _dbFixture.CreateContext();
            var notification = await context.Set<TaskNotification>().SingleAsync(n => n.TaskId == task.Id && n.Event == TaskNotificationEvent.Reopened);
            Assert.Equal(m1.UserId, notification.RecipientUserId);
            Assert.NotNull(notification.ActorUserId);
            Assert.Equal(mgr.UserId, notification.ActorUserId);
        }

        // ---- AC40: reviewer deactivated after Finish does not block Done ----

        [Fact]
        public async Task FinishedReview_ReviewerDeactivatedAfterFinish_HolderCanStillMarkDone()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);
            var taken = await TakeReviewAsync(m2.Client, task.Id, task.Version);
            var finished = await FinishReviewAsync(m2.Client, task.Id, taken.Version);

            await DeactivateAsync(m2.UserId);

            var getResponse = await m1.Client.GetAsync($"api/v1/tasks/{task.Id}");
            var getBody = await getResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.Equal(m2.UserId, getBody!.Result!.Reviewer!.Id);
            Assert.NotNull(getBody.Result.ReviewCompletedAt);

            var done = await MoveAsync(m1.Client, task.Id, TaskWorkflowStatus.Done, finished.Version);
            Assert.Equal(TaskWorkflowStatus.Done, done.Status);
        }

        // ---- AC41: holder deactivated before Finish - Finish still succeeds, no notification ----

        [Fact]
        public async Task FinishReview_HolderDeactivatedBeforeFinish_Succeeds_WritesNoNotification()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);
            var taken = await TakeReviewAsync(m2.Client, task.Id, task.Version);

            await DeactivateAsync(m1.UserId);

            await using var before = _dbFixture.CreateContext();
            var notificationCountBefore = await before.Set<TaskNotification>().CountAsync(n => n.TaskId == task.Id);

            var finished = await FinishReviewAsync(m2.Client, task.Id, taken.Version);
            Assert.NotNull(finished.ReviewCompletedAt);

            await using var context = _dbFixture.CreateContext();
            Assert.Equal(notificationCountBefore, await context.Set<TaskNotification>().CountAsync(n => n.TaskId == task.Id));
        }

        // ---- AC42: queue excludes a finished review ----

        [Fact]
        public async Task ReviewQueue_ExcludesAFinishedReview()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var m3 = await CreateAuthenticatedClientAsync("Member");
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);
            var taken = await TakeReviewAsync(m2.Client, task.Id, task.Version);

            await FinishReviewAsync(m2.Client, task.Id, taken.Version);

            Assert.Equal(0, await GetReviewQueueTotalAsync(m3.Client));
        }

        // ---- AC43: per-actor flags, every row of the table ----

        [Fact]
        public async Task PerActorFlags_EveryRowOfTheTable_MatchesDetailAndBoard()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var m3 = await CreateAuthenticatedClientAsync("Member");
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);

            // no reviewer: holder [] F F F; other/mgr [] T F F.
            await AssertFlagsAsync(m1.Client, task.Id, allowed: [], canTake: false, canFinish: false, canStepOff: false);
            await AssertFlagsAsync(m3.Client, task.Id, allowed: [], canTake: true, canFinish: false, canStepOff: false);
            await AssertFlagsAsync(mgr.Client, task.Id, allowed: [], canTake: true, canFinish: false, canStepOff: false);

            var taken = await TakeReviewAsync(m2.Client, task.Id, task.Version);

            // in review: holder [] F F F; reviewer [InProgress] F T T; other
            // Member [] F F F; mgr (not reviewer) [] F F T.
            await AssertFlagsAsync(m1.Client, task.Id, allowed: [], canTake: false, canFinish: false, canStepOff: false);
            await AssertFlagsAsync(m2.Client, task.Id, allowed: [nameof(TaskWorkflowStatus.InProgress)], canTake: false, canFinish: true, canStepOff: true);
            await AssertFlagsAsync(m3.Client, task.Id, allowed: [], canTake: false, canFinish: false, canStepOff: false);
            await AssertFlagsAsync(mgr.Client, task.Id, allowed: [], canTake: false, canFinish: false, canStepOff: true);

            var finished = await FinishReviewAsync(m2.Client, task.Id, taken.Version);

            // finished: holder [Done] F F F; reviewer [InProgress] F F F;
            // other Member [] F F F; mgr (not reviewer) [] F F T.
            await AssertFlagsAsync(m1.Client, task.Id, allowed: [nameof(TaskWorkflowStatus.Done)], canTake: false, canFinish: false, canStepOff: false);
            await AssertFlagsAsync(m2.Client, task.Id, allowed: [nameof(TaskWorkflowStatus.InProgress)], canTake: false, canFinish: false, canStepOff: false);
            await AssertFlagsAsync(m3.Client, task.Id, allowed: [], canTake: false, canFinish: false, canStepOff: false);
            await AssertFlagsAsync(mgr.Client, task.Id, allowed: [], canTake: false, canFinish: false, canStepOff: true);

            var done = await MoveAsync(m1.Client, task.Id, TaskWorkflowStatus.Done, finished.Version);

            // Done: anyone [Review] iff ReopenTasks (Manager/Admin); F F F.
            await AssertFlagsAsync(mgr.Client, task.Id, allowed: [nameof(TaskWorkflowStatus.Review)], canTake: false, canFinish: false, canStepOff: false);
            await AssertFlagsAsync(m1.Client, task.Id, allowed: [], canTake: false, canFinish: false, canStepOff: false);

            var boardResponse = await m2.Client.GetAsync("api/v1/tasks/board");
            var boardBody = await boardResponse.Content.ReadFromJsonAsync<ResultRes<BoardRes>>(JsonOptions);
            Assert.True(boardResponse.IsSuccessStatusCode && boardBody!.Success, boardBody?.ErrorCode);
            var doneColumn = boardBody.Result!.Columns.Single(c => c.Status == TaskWorkflowStatus.Done);
            var boardRow = doneColumn.Items.Single(i => i.Id == done.Id);
            Assert.False(boardRow.CanFinishReview);
            Assert.False(boardRow.CanStepOffReview);
        }

        private async Task AssertFlagsAsync(HttpClient client, long taskId, string[] allowed, bool canTake, bool canFinish, bool canStepOff)
        {
            var task = await GetTaskAsync(client, taskId);
            Assert.Equal(allowed, task.AllowedTransitions.Select(t => t.Status).ToArray());
            Assert.Equal(canTake, task.CanTakeReview);
            Assert.Equal(canFinish, task.CanFinishReview);
            Assert.Equal(canStepOff, task.CanStepOffReview);
        }

        // ---- AC44: history messages, asserted verbatim ----

        [Fact]
        public async Task HistoryMessages_AreAssertedVerbatim()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member"); // holder; blank DisplayName -> falls back to UserName.
            var m2 = await CreateAuthenticatedClientAsync("Member"); // reviewer; DisplayName "Lan Tran".
            var m3 = await CreateAuthenticatedClientAsync("Member"); // null DisplayName.
            var mgr = await CreateAuthenticatedClientAsync("Manager"); // DisplayName "Huy Truong".

            await SetDisplayNameAsync(m1.UserId, "   ");
            await SetDisplayNameAsync(m2.UserId, "Lan Tran");
            await SetDisplayNameAsync(mgr.UserId, "Huy Truong");

            var task = await CreateTaskAtReviewAsync(mgr.Client, m1);
            var taken = await TakeReviewAsync(m2.Client, task.Id, task.Version);
            var finished = await FinishReviewAsync(m2.Client, task.Id, taken.Version);
            var selfSteppedOffTask = await CreateTaskAtReviewAsync(mgr.Client, m1);
            var selfTaken = await TakeReviewAsync(m2.Client, selfSteppedOffTask.Id, selfSteppedOffTask.Version);
            var selfSteppedOff = await StepOffReviewAsync(m2.Client, selfSteppedOffTask.Id, selfTaken.Version, reason: null);

            var otherSteppedOffResponse = await mgr.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/step-off-review", new { version = finished.Version, reason = "wrong approval" });
            var otherSteppedOffBody = await otherSteppedOffResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(otherSteppedOffResponse.IsSuccessStatusCode && otherSteppedOffBody!.Success, otherSteppedOffBody?.ErrorCode);

            // AssigneeChanged by mgr from m1 to m3.
            var assignTask = await CreateInProgressTaskAsync(mgr.Client, m1);
            var assignResponse = await mgr.Client.PutAsJsonAsync($"api/v1/tasks/{assignTask.Id}/assignee", new { assigneeId = m3.UserId, version = assignTask.Version });
            var assignBody = await assignResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(assignResponse.IsSuccessStatusCode && assignBody!.Success, assignBody?.ErrorCode);

            // A ReviewSteppedOff row seeded with an unresolvable FromValue.
            var unknownReviewerTask = await CreateTaskAtReviewAsync(mgr.Client, m1);
            await using (var seed = _dbFixture.CreateContext())
            {
                seed.Add(new TaskHistory
                {
                    TaskId = unknownReviewerTask.Id,
                    Event = TaskHistoryEvent.ReviewSteppedOff,
                    ActorUserId = mgr.UserId,
                    FromValue = "999999999",
                    Reason = "x",
                });
                await seed.SaveChangesAsync();
            }

            var m1Name = await GetUserNameAsync(m1.UserId);
            var m3Name = await GetUserNameAsync(m3.UserId);

            Assert.Equal("Lan Tran took the review", (await GetHistoryEntryAsync(task.Id, TaskHistoryEvent.ReviewTaken)).Message);
            Assert.Equal("Lan Tran finished the review", (await GetHistoryEntryAsync(task.Id, TaskHistoryEvent.ReviewCompleted)).Message);
            Assert.Equal("Lan Tran stepped off the review", (await GetHistoryEntryAsync(selfSteppedOffTask.Id, TaskHistoryEvent.ReviewSteppedOff)).Message);

            var mgrStepOffEntry = (await GetHistoryEntriesAsync(task.Id)).Single(h => h.Event == TaskHistoryEvent.ReviewSteppedOff);
            Assert.Equal("Huy Truong stepped Lan Tran off the review: wrong approval", mgrStepOffEntry.Message);
            Assert.Equal("Huy Truong", mgrStepOffEntry.ActorName);

            var assigneeChangedEntry = await GetHistoryEntryAsync(assignTask.Id, TaskHistoryEvent.AssigneeChanged);
            Assert.Equal($"Huy Truong reassigned the task from {m1Name} to {m3Name}", assigneeChangedEntry.Message);

            var unknownReviewerEntry = await GetHistoryEntryAsync(unknownReviewerTask.Id, TaskHistoryEvent.ReviewSteppedOff);
            Assert.Equal("Huy Truong stepped an unknown user off the review: x", unknownReviewerEntry.Message);

            var everyEntry = (await GetHistoryEntriesAsync(task.Id))
                .Concat(await GetHistoryEntriesAsync(selfSteppedOffTask.Id))
                .Concat(await GetHistoryEntriesAsync(assignTask.Id))
                .Concat(await GetHistoryEntriesAsync(unknownReviewerTask.Id))
                .ToList();
            Assert.All(everyEntry, h => Assert.DoesNotContain("Unassigned", h.Message));
            Assert.All(everyEntry.Where(h => h.ActorUserId.HasValue), h => Assert.StartsWith(h.ActorName, h.Message, StringComparison.Ordinal));
        }

        private async Task<string> GetUserNameAsync(long userId)
        {
            await using var context = _dbFixture.CreateContext();
            var user = await context.Set<User>().SingleAsync(u => u.Id == userId);
            return user.UserName!;
        }

        private async Task<TaskHistoryRes> GetHistoryEntryAsync(long taskId, TaskHistoryEvent historyEvent)
        {
            return (await GetHistoryEntriesAsync(taskId)).Single(h => h.Event == historyEvent);
        }

        private async Task<List<TaskHistoryRes>> GetHistoryEntriesAsync(long taskId)
        {
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var response = await mgr.Client.GetAsync($"api/v1/tasks/{taskId}/history?start=1&length=50");
            var body = await response.Content.ReadFromJsonAsync<PaginationResultRes<List<TaskHistoryRes>>>(JsonOptions);
            Assert.True(response.IsSuccessStatusCode && body!.Success, body?.ErrorCode);
            return body.Result!;
        }

        // ---- AC48: existing-data shapes (rows seeded directly) ----

        [Fact]
        public async Task ExistingData_ReviewWithReviewerSet_FinishedNull_CanFinishReview_ForTheReviewer()
        {
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");

            var task = await SeedReviewTaskAsync(assigneeId: m1.UserId, reviewerId: m2.UserId, reviewCompletedAt: null);

            await AssertFlagsAsync(m2.Client, task.Id, allowed: [nameof(TaskWorkflowStatus.InProgress)], canTake: false, canFinish: true, canStepOff: true);
            await AssertFlagsAsync(m1.Client, task.Id, allowed: [], canTake: false, canFinish: false, canStepOff: false);
        }

        [Fact]
        public async Task ExistingData_DoneWithReviewerSet_FinishedNull_Unchanged_ReopenClearsReviewer()
        {
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");

            var task = await SeedDoneTaskAsync(assigneeId: m1.UserId, reviewerId: m2.UserId);

            var reopenResponse = await mgr.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/reopen", new { reason = "legacy recheck", version = task.Version });
            var reopenBody = await reopenResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(reopenResponse.IsSuccessStatusCode && reopenBody!.Success, reopenBody?.ErrorCode);
            Assert.Null(reopenBody.Result!.Reviewer);
            Assert.Null(reopenBody.Result.ReviewCompletedAt);
        }

        [Fact]
        public async Task ExistingData_DoneWithNoReviewer_Unchanged()
        {
            var mgr = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");

            var task = await SeedDoneTaskAsync(assigneeId: m1.UserId, reviewerId: null);

            var getResponse = await mgr.Client.GetAsync($"api/v1/tasks/{task.Id}");
            var getBody = await getResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(getResponse.IsSuccessStatusCode && getBody!.Success, getBody?.ErrorCode);
            Assert.Null(getBody.Result!.Reviewer);
            Assert.Null(getBody.Result.ReviewCompletedAt);
        }

        // ---- Helpers ----

        private async Task<TaskDetailRes> CreateTaskAsync(HttpClient client, long? assigneeId = null)
        {
            var payload = new Dictionary<string, object?> { ["title"] = $"A1 test {Guid.NewGuid():N}" };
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

        private async Task<TaskDetailRes> SeedReviewTaskAsync(long assigneeId, long? reviewerId, DateTimeOffset? reviewCompletedAt)
        {
            await using var context = _dbFixture.CreateContext();
            var task = new TaskItem
            {
                Title = $"A1 legacy review {Guid.NewGuid():N}",
                Status = TaskWorkflowStatus.Review,
                Priority = TaskPriority.Normal,
                AssigneeId = assigneeId,
                ReviewerId = reviewerId,
                ReviewCompletedAt = reviewCompletedAt,
                Version = Guid.NewGuid(),
            };
            context.Add(task);
            await context.SaveChangesAsync();

            return new TaskDetailRes { Id = task.Id, Version = task.Version };
        }

        private async Task<TaskDetailRes> SeedDoneTaskAsync(long assigneeId, long? reviewerId)
        {
            await using var context = _dbFixture.CreateContext();
            var task = new TaskItem
            {
                Title = $"A1 legacy done {Guid.NewGuid():N}",
                Status = TaskWorkflowStatus.Done,
                Priority = TaskPriority.Normal,
                AssigneeId = assigneeId,
                ReviewerId = reviewerId,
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

        private async Task AssertFinishRejectedWithNoSideEffectsAsync(HttpClient client, long taskId, Guid version, string expectedErrorCode)
        {
            int historyCountBefore;
            int notificationCountBefore;
            await using (var before = _dbFixture.CreateContext())
            {
                historyCountBefore = await before.Set<TaskHistory>().CountAsync(h => h.TaskId == taskId);
                notificationCountBefore = await before.Set<TaskNotification>().CountAsync(n => n.TaskId == taskId);
            }

            var response = await client.PutAsJsonAsync($"api/v1/tasks/{taskId}/finish-review", new { version });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(expectedErrorCode, body!.ErrorCode);

            await using var after = _dbFixture.CreateContext();
            Assert.Equal(historyCountBefore, await after.Set<TaskHistory>().CountAsync(h => h.TaskId == taskId));
            Assert.Equal(notificationCountBefore, await after.Set<TaskNotification>().CountAsync(n => n.TaskId == taskId));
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
            var userName = $"f11a1-{Guid.NewGuid():N}";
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
