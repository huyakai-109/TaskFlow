using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Microsoft.Extensions.Logging.Abstractions;
using TaskFlow.Api.Models.Responses.Auth;
using TaskFlow.Api.Models.Responses.Base;
using TaskFlow.Api.Models.Responses.Tasks;
using TaskFlow.BusinessLogic.Dtos.Tasks;
using TaskFlow.BusinessLogic.Services;
using TaskFlow.Common.Constants;
using TaskFlow.Common.Constants.Messages;
using TaskFlow.Common.Enums;
using TaskFlow.DataAccess.Entities;
using TaskFlow.Repositories.UoW;
using TaskFlow.Tests.Fixtures;

namespace TaskFlow.Tests.Http
{
    // Slice 1.2: PUT /tasks/{id}/status. Exercises F01 AC1-5, AC7-16, AC20,
    // AC25, AC27-31 and F04 AC2, AC7, AC10-14, AC18 (f01-workflow.md,
    // f04-audit.md Technical contract). AC27 (invalid transition beats
    // capacity) and the capacity half of AC2 are NOT VERIFIED here - F02's
    // capacity guard does not exist yet.
    [Collection(DatabaseCollection.Name)]
    public class TasksMoveControllerTests : IClassFixture<TestWebApplicationFactory>, IAsyncLifetime
    {
        private const string TestPassword = "Slice1Test@12345";

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() },
        };

        private readonly TestWebApplicationFactory _factory;
        private readonly DatabaseFixture _dbFixture;

        public TasksMoveControllerTests(TestWebApplicationFactory factory, DatabaseFixture dbFixture)
        {
            _factory = factory;
            _dbFixture = dbFixture;
        }

        public Task InitializeAsync()
        {
            return _dbFixture.ResetTablesAsync("TimeEntries", "TaskNotifications", "TaskHistories", "Tasks");
        }

        public Task DisposeAsync() => Task.CompletedTask;

        // ---- Happy path (AC1-5, F04 AC2, AC7) ----

        [Fact]
        public async Task Move_AdvancesBacklogToTodo_AndRecordsStatusChangedEntry()
        {
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAsync(mover.Client);

            var moved = await MoveAsync(mover.Client, task.Id, TaskWorkflowStatus.Todo, task.Version);

            Assert.Equal(TaskWorkflowStatus.Todo, moved.Status);
            Assert.NotEqual(task.Version, moved.Version);

            await using var context = _dbFixture.CreateContext();
            var entry = await context.Set<TaskHistory>().SingleAsync(h => h.TaskId == task.Id && h.Event == TaskHistoryEvent.StatusChanged);
            Assert.Equal(mover.UserId, entry.ActorUserId);
            Assert.Equal(nameof(TaskWorkflowStatus.Backlog), entry.FromValue);
            Assert.Equal(nameof(TaskWorkflowStatus.Todo), entry.ToValue);
        }

        [Fact]
        public async Task Move_AdvancesTodoToInProgress_WhenMovedByItsAssignee()
        {
            // f01-workflow.md Revision R2, D11: holder-only - only the
            // assignee may Start a Todo task (AC2 rewritten).
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var assignee = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAsync(mover.Client, assignee.UserId);
            var atTodo = await MoveAsync(mover.Client, task.Id, TaskWorkflowStatus.Todo, task.Version);

            var moved = await MoveAsync(assignee.Client, task.Id, TaskWorkflowStatus.InProgress, atTodo.Version);

            Assert.Equal(TaskWorkflowStatus.InProgress, moved.Status);

            await using var context = _dbFixture.CreateContext();
            var entry = await context.Set<TaskHistory>().SingleAsync(h => h.TaskId == task.Id && h.Event == TaskHistoryEvent.StatusChanged
                && h.ToValue == nameof(TaskWorkflowStatus.InProgress));
            Assert.Equal(assignee.UserId, entry.ActorUserId);
            Assert.Equal(nameof(TaskWorkflowStatus.Todo), entry.FromValue);
        }

        [Fact]
        public async Task Move_Refuses_TodoToInProgress_WhenMovedBySomeoneOtherThanTheAssignee()
        {
            // D11, AC2b: no role bypasses holder-only, including Manager/Admin.
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var assignee = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAsync(mover.Client, assignee.UserId);
            var atTodo = await MoveAsync(mover.Client, task.Id, TaskWorkflowStatus.Todo, task.Version);

            await AssertRejectedWithNoSideEffectsAsync(mover.Client, task.Id, TaskWorkflowStatus.InProgress, atTodo.Version, TaskControllerMS.Move.ActorNotAssignee);
        }

        [Fact]
        public async Task Move_AdvancesInProgressToReview_WhenMovedByItsAssignee_AfterTakeover()
        {
            // D11/D12, AC3c: B takes over A's InProgress task, then B (now
            // the assignee) may submit it to Review.
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var original = await CreateAuthenticatedClientAsync("Member");
            var taker = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAsync(mover.Client, original.UserId);
            var atTodo = await MoveAsync(mover.Client, task.Id, TaskWorkflowStatus.Todo, task.Version);
            var atInProgress = await MoveAsync(original.Client, task.Id, TaskWorkflowStatus.InProgress, atTodo.Version);

            var takenOver = await AssignAsync(taker.Client, task.Id, taker.UserId, atInProgress.Version);
            var moved = await MoveAsync(taker.Client, task.Id, TaskWorkflowStatus.Review, takenOver.Version);

            Assert.Equal(TaskWorkflowStatus.Review, moved.Status);
        }

        [Fact]
        public async Task Move_Refuses_InProgressToReview_WhenMovedBySomeoneOtherThanTheAssignee_EvenAManager()
        {
            // D11, AC3b: no role, including a second Manager, bypasses holder-only
            // (f12 PR1: Admin has no task access any more).
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var assignee = await CreateAuthenticatedClientAsync("Member");
            var admin = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAsync(mover.Client, assignee.UserId);
            var atTodo = await MoveAsync(mover.Client, task.Id, TaskWorkflowStatus.Todo, task.Version);
            var atInProgress = await MoveAsync(assignee.Client, task.Id, TaskWorkflowStatus.InProgress, atTodo.Version);

            await AssertRejectedWithNoSideEffectsAsync(admin.Client, task.Id, TaskWorkflowStatus.Review, atInProgress.Version, TaskControllerMS.Move.ActorNotAssignee);
        }

        [Fact]
        public async Task Move_Refuses_TodoToInProgress_WhenUnassigned_RegardlessOfCaller()
        {
            // D11, AC2c: an unassigned task still returns the unchanged
            // AssigneeRequired code, not ActorNotAssignee.
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAsync(mover.Client);
            var atTodo = await MoveAsync(mover.Client, task.Id, TaskWorkflowStatus.Todo, task.Version);

            await AssertRejectedWithNoSideEffectsAsync(mover.Client, task.Id, TaskWorkflowStatus.InProgress, atTodo.Version, TaskControllerMS.Move.AssigneeRequired);
        }

        [Fact]
        public async Task AllowedTransitions_OffersRequiresTakeover_OnAnUnassignedTodoTask_ForACallerWithAssignTasks()
        {
            // D11/AC2c: the allowedTransitions entry for the take-over flow.
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAsync(mover.Client);
            var atTodo = await MoveAsync(mover.Client, task.Id, TaskWorkflowStatus.Todo, task.Version);

            var entry = atTodo.AllowedTransitions.Single(t => t.Status == nameof(TaskWorkflowStatus.InProgress));
            Assert.True(entry.RequiresTakeover);
        }

        [Fact]
        public async Task AllowedTransitions_OfferNoReview_ForTheCurrentAssignee_OfAnInProgressTask_ButDoOfferItForSomeoneElse_WhoCanTakeOver()
        {
            // AC32: InProgress task held by A, read by B - no Review in the
            // list, canTakeOver is true.
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var assignee = await CreateAuthenticatedClientAsync("Member");
            var other = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAsync(mover.Client, assignee.UserId);
            var atTodo = await MoveAsync(mover.Client, task.Id, TaskWorkflowStatus.Todo, task.Version);
            await MoveAsync(assignee.Client, task.Id, TaskWorkflowStatus.InProgress, atTodo.Version);

            var getResponse = await other.Client.GetAsync($"api/v1/tasks/{task.Id}");
            var getBody = await getResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

            Assert.DoesNotContain(getBody!.Result!.AllowedTransitions, t => t.Status == nameof(TaskWorkflowStatus.Review));
            Assert.True(getBody.Result!.CanTakeOver);
        }

        [Fact]
        public async Task Move_AdvancesInProgressToReview()
        {
            // D11: holder-only - submitted by the assignee.
            var (task, _, _, assigneeClient) = await AdvanceToStatusAsync(TaskWorkflowStatus.InProgress);

            var moved = await MoveAsync(assigneeClient, task.Id, TaskWorkflowStatus.Review, task.Version);

            Assert.Equal(TaskWorkflowStatus.Review, moved.Status);
        }

        [Fact]
        public async Task Move_ReviewToDone_ByTheHolder_AfterFinish_SetsCompletedAtAndClearsOverdue()
        {
            // ADR 0010 / f11 Amendment A1: leaving Review->Done now needs
            // the task's reviewer to finish, and the holder (not the
            // reviewer) performs the move.
            var (task, _, _, assigneeClient) = await AdvanceToStatusAsync(TaskWorkflowStatus.Review);
            var reviewer = await CreateAuthenticatedClientAsync("Manager");
            var taken = await TakeReviewAsync(reviewer.Client, task.Id, task.Version);
            var finished = await FinishReviewAsync(reviewer.Client, task.Id, taken.Version);

            var moved = await MoveAsync(assigneeClient, task.Id, TaskWorkflowStatus.Done, finished.Version);

            Assert.Equal(TaskWorkflowStatus.Done, moved.Status);
            Assert.NotNull(moved.CompletedAt);
            Assert.False(moved.IsOverdue);
        }

        [Fact]
        public async Task Move_ReviewToInProgress_ByNonAssignee_NotifiesTheAssignee()
        {
            // ADR 0009 / f11 R2: the sender-back must take the review first.
            var (task, _, assigneeId, _) = await AdvanceToStatusAsync(TaskWorkflowStatus.Review);
            var nonAssigneeMover = await CreateAuthenticatedClientAsync("Manager");
            var taken = await TakeReviewAsync(nonAssigneeMover.Client, task.Id, task.Version);

            var moved = await MoveAsync(nonAssigneeMover.Client, task.Id, TaskWorkflowStatus.InProgress, taken.Version);

            Assert.Equal(TaskWorkflowStatus.InProgress, moved.Status);

            // f11 R14 also wrote a ReviewTaken notification for the take-review
            // step above (same recipient) - filter by event, not Single().
            await using var context = _dbFixture.CreateContext();
            var notification = await context.Set<TaskNotification>().SingleAsync(n => n.TaskId == task.Id && n.Event == TaskNotificationEvent.ReturnedForRework);
            Assert.Equal(assigneeId, notification.RecipientUserId);
            Assert.Equal(TaskNotificationEvent.ReturnedForRework, notification.Event);
            Assert.False(notification.IsRead);
            // f06-notification-history.md AC7: the actor who sent it back is recorded.
            Assert.Equal(nonAssigneeMover.UserId, notification.ActorUserId);
        }

        [Fact]
        public async Task Move_ThreeStagesInOneDay_WriteThreeSeparateHistoryEntries_InOrder()
        {
            // F02 AC11: InProgress now requires an assignee, so this task is
            // pre-assigned - the behaviour under test is the history trail,
            // not the assignee rule.
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var assignee = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAsync(mover.Client, assignee.UserId);

            var atTodo = await MoveAsync(mover.Client, task.Id, TaskWorkflowStatus.Todo, task.Version);

            // D11: holder-only - the remaining two moves are the assignee's.
            var atInProgress = await MoveAsync(assignee.Client, task.Id, TaskWorkflowStatus.InProgress, atTodo.Version);
            await MoveAsync(assignee.Client, task.Id, TaskWorkflowStatus.Review, atInProgress.Version);

            await using var context = _dbFixture.CreateContext();
            var entries = await context.Set<TaskHistory>()
                .Where(h => h.TaskId == task.Id && h.Event == TaskHistoryEvent.StatusChanged)
                .OrderBy(h => h.CreatedAt).ThenBy(h => h.Id)
                .ToListAsync();

            Assert.Equal(3, entries.Count);
            Assert.Equal((nameof(TaskWorkflowStatus.Backlog), nameof(TaskWorkflowStatus.Todo)), (entries[0].FromValue, entries[0].ToValue));
            Assert.Equal((nameof(TaskWorkflowStatus.Todo), nameof(TaskWorkflowStatus.InProgress)), (entries[1].FromValue, entries[1].ToValue));
            Assert.Equal((nameof(TaskWorkflowStatus.InProgress), nameof(TaskWorkflowStatus.Review)), (entries[2].FromValue, entries[2].ToValue));
        }

        // ---- Rejected moves (AC7-14, AC20); each asserts F04 AC11 - no entry, no notification, task untouched ----

        [Fact]
        public async Task Move_Refuses_BacklogToInProgress()
        {
            var (task, mover, _, _) = await AdvanceToStatusAsync(TaskWorkflowStatus.Backlog);
            await AssertRejectedWithNoSideEffectsAsync(mover, task.Id, TaskWorkflowStatus.InProgress, task.Version, TaskControllerMS.Move.InvalidTransition);
        }

        [Fact]
        public async Task Move_Refuses_BacklogToReview()
        {
            var (task, mover, _, _) = await AdvanceToStatusAsync(TaskWorkflowStatus.Backlog);
            await AssertRejectedWithNoSideEffectsAsync(mover, task.Id, TaskWorkflowStatus.Review, task.Version, TaskControllerMS.Move.InvalidTransition);
        }

        [Fact]
        public async Task Move_Refuses_BacklogToDone()
        {
            var (task, mover, _, _) = await AdvanceToStatusAsync(TaskWorkflowStatus.Backlog);
            await AssertRejectedWithNoSideEffectsAsync(mover, task.Id, TaskWorkflowStatus.Done, task.Version, TaskControllerMS.Move.InvalidTransition);
        }

        [Fact]
        public async Task Move_Refuses_TodoToReview()
        {
            var (task, mover, _, _) = await AdvanceToStatusAsync(TaskWorkflowStatus.Todo);
            await AssertRejectedWithNoSideEffectsAsync(mover, task.Id, TaskWorkflowStatus.Review, task.Version, TaskControllerMS.Move.InvalidTransition);
        }

        [Fact]
        public async Task Move_Refuses_TodoToDone()
        {
            var (task, mover, _, _) = await AdvanceToStatusAsync(TaskWorkflowStatus.Todo);
            await AssertRejectedWithNoSideEffectsAsync(mover, task.Id, TaskWorkflowStatus.Done, task.Version, TaskControllerMS.Move.InvalidTransition);
        }

        [Fact]
        public async Task Move_Refuses_InProgressToTodo()
        {
            var (task, mover, _, _) = await AdvanceToStatusAsync(TaskWorkflowStatus.InProgress);
            await AssertRejectedWithNoSideEffectsAsync(mover, task.Id, TaskWorkflowStatus.Todo, task.Version, TaskControllerMS.Move.InvalidTransition);
        }

        [Fact]
        public async Task Move_Refuses_InProgressToBacklog()
        {
            var (task, mover, _, _) = await AdvanceToStatusAsync(TaskWorkflowStatus.InProgress);
            await AssertRejectedWithNoSideEffectsAsync(mover, task.Id, TaskWorkflowStatus.Backlog, task.Version, TaskControllerMS.Move.InvalidTransition);
        }

        [Fact]
        public async Task Move_Refuses_InProgressToDone_CannotSkipReview()
        {
            var (task, mover, _, _) = await AdvanceToStatusAsync(TaskWorkflowStatus.InProgress);
            await AssertRejectedWithNoSideEffectsAsync(mover, task.Id, TaskWorkflowStatus.Done, task.Version, TaskControllerMS.Move.InvalidTransition);
        }

        [Fact]
        public async Task Move_Refuses_ReviewToTodo()
        {
            var (task, _, _, _) = await AdvanceToStatusAsync(TaskWorkflowStatus.Review);
            var nonAssigneeMover = await CreateAuthenticatedClientAsync("Manager");
            await AssertRejectedWithNoSideEffectsAsync(nonAssigneeMover.Client, task.Id, TaskWorkflowStatus.Todo, task.Version, TaskControllerMS.Move.InvalidTransition);
        }

        [Fact]
        public async Task Move_Refuses_ReviewToBacklog()
        {
            var (task, _, _, _) = await AdvanceToStatusAsync(TaskWorkflowStatus.Review);
            var nonAssigneeMover = await CreateAuthenticatedClientAsync("Manager");
            await AssertRejectedWithNoSideEffectsAsync(nonAssigneeMover.Client, task.Id, TaskWorkflowStatus.Backlog, task.Version, TaskControllerMS.Move.InvalidTransition);
        }

        [Fact]
        public async Task Move_Refuses_DoneToAnyStatus_ThroughTheMoveOperation()
        {
            var (task, _, _, _) = await AdvanceToStatusAsync(TaskWorkflowStatus.Done);
            var someCaller = await CreateAuthenticatedClientAsync("Manager");

            // Reopen (Done -> Review) exists only on the reopen operation's
            // table (slice 1.3); through /status it must be InvalidTransition.
            await AssertRejectedWithNoSideEffectsAsync(someCaller.Client, task.Id, TaskWorkflowStatus.Review, task.Version, TaskControllerMS.Move.InvalidTransition);
        }

        [Theory]
        [InlineData(TaskWorkflowStatus.Backlog)]
        [InlineData(TaskWorkflowStatus.Todo)]
        [InlineData(TaskWorkflowStatus.InProgress)]
        public async Task Move_Refuses_SameStatus(TaskWorkflowStatus status)
        {
            var (task, mover, _, _) = await AdvanceToStatusAsync(status);
            await AssertRejectedWithNoSideEffectsAsync(mover, task.Id, status, task.Version, TaskControllerMS.Move.SameStatus);
        }

        [Fact]
        public async Task Move_Refuses_SameStatus_WhenAlreadyDone()
        {
            var (task, _, _, _) = await AdvanceToStatusAsync(TaskWorkflowStatus.Done);
            var someCaller = await CreateAuthenticatedClientAsync("Manager");
            await AssertRejectedWithNoSideEffectsAsync(someCaller.Client, task.Id, TaskWorkflowStatus.Done, task.Version, TaskControllerMS.Move.SameStatus);
        }

        // ---- The actor rule, D5 (AC16, AC28) ----

        [Fact]
        public async Task Move_Refuses_ReviewToDone_ByTheAssignee_WhenNoReviewerYet()
        {
            // ADR 0010 / f11 Amendment A1: Review->Done is no longer
            // ActorMustNotBeAssignee - the holder's own attempt is now
            // refused only because no reviewer has been set yet
            // (ReviewerRequired), not because they are the assignee.
            var (task, _, _, assigneeClient) = await AdvanceToStatusAsync(TaskWorkflowStatus.Review);
            await AssertRejectedWithNoSideEffectsAsync(assigneeClient, task.Id, TaskWorkflowStatus.Done, task.Version, TaskControllerMS.Move.ReviewerRequired);
        }

        [Fact]
        public async Task Move_Refuses_ReviewToInProgress_WhenActorIsTheAssignee()
        {
            var (task, _, _, assigneeClient) = await AdvanceToStatusAsync(TaskWorkflowStatus.Review);
            await AssertRejectedWithNoSideEffectsAsync(assigneeClient, task.Id, TaskWorkflowStatus.InProgress, task.Version, TaskControllerMS.Move.ActorIsAssignee);
        }

        [Fact]
        public async Task Move_Refuses_ReviewToBacklog_WithInvalidTransitionCode_EvenWhenActorIsTheAssignee()
        {
            // AC28 (D3): transition validity is checked before the actor rule,
            // so an invalid move by the assignee still returns InvalidTransition.
            var (task, _, _, assigneeClient) = await AdvanceToStatusAsync(TaskWorkflowStatus.Review);
            await AssertRejectedWithNoSideEffectsAsync(assigneeClient, task.Id, TaskWorkflowStatus.Backlog, task.Version, TaskControllerMS.Move.InvalidTransition);
        }

        // ---- Shape (AC15) ----

        [Fact]
        public async Task Move_ReturnsShapeError_WhenStatusIsAnUnknownString()
        {
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAsync(mover.Client);

            using var request = new HttpRequestMessage(HttpMethod.Put, $"api/v1/tasks/{task.Id}/status")
            {
                Content = JsonContent.Create(new { status = "Bogus", version = task.Version }),
            };
            var response = await mover.Client.SendAsync(request);
            var body = await response.Content.ReadFromJsonAsync<ExecutionRes>();

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.False(body!.Success);
        }

        [Fact]
        public async Task Move_ReturnsShapeError_WhenStatusIsOutOfRange()
        {
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAsync(mover.Client);

            using var request = new HttpRequestMessage(HttpMethod.Put, $"api/v1/tasks/{task.Id}/status")
            {
                Content = JsonContent.Create(new { status = 99, version = task.Version }),
            };
            var response = await mover.Client.SendAsync(request);
            var body = await response.Content.ReadFromJsonAsync<ExecutionRes>();

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.False(body!.Success);
            Assert.NotEmpty(body.Validates!);
        }

        // ---- Existence, permission, authentication (AC24-equivalent, AC25, AC26) ----

        [Fact]
        public async Task Move_Refuses_WhenTaskDoesNotExist()
        {
            var mover = await CreateAuthenticatedClientAsync("Manager");

            var response = await mover.Client.PutAsJsonAsync("api/v1/tasks/999999/status", new { status = "Todo", version = Guid.NewGuid() });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(TaskControllerMS.Move.NotFound, body!.ErrorCode);
        }

        [Fact]
        // f12 PR2 (Gate A Q10): a caller in no role is in no project - the
        // task's not-found instead of 403 (R14).
        public async Task Move_Refuses_WhenCallerIsNotAProjectMember()
        {
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAsync(mover.Client);
            var noPermissionCaller = await CreateAuthenticatedClientAsync(role: null);

            var response = await noPermissionCaller.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/status", new { status = "Todo", version = task.Version });
            var body = await response.Content.ReadFromJsonAsync<ExecutionRes>();

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(TaskControllerMS.Move.NotFound, body!.ErrorCode);

            // F04 AC14: no entry written, no actor recorded anywhere.
            await using var context = _dbFixture.CreateContext();
            Assert.False(await context.Set<TaskHistory>().AnyAsync(h => h.TaskId == task.Id && h.Event == TaskHistoryEvent.StatusChanged));
            var reloaded = await context.Set<TaskItem>().SingleAsync(t => t.Id == task.Id);
            Assert.Equal(TaskWorkflowStatus.Backlog, reloaded.Status);
        }

        [Fact]
        public async Task Move_Refuses_WhenCallerIsUnauthenticated()
        {
            var client = _factory.CreateClient();

            var response = await client.PutAsJsonAsync("api/v1/tasks/1/status", new { status = "Todo", version = Guid.NewGuid() });

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        // ---- Concurrency, the gate (AC29, AC30, AC31) ----

        [Fact]
        public async Task Move_StaleVersion_IsRefusedWithConflict()
        {
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAsync(mover.Client);
            var staleVersion = task.Version;

            // Bump the version with a real move; staleVersion no longer matches.
            await MoveAsync(mover.Client, task.Id, TaskWorkflowStatus.Todo, task.Version);

            await AssertRejectedWithNoSideEffectsAsync(mover.Client, task.Id, TaskWorkflowStatus.InProgress, staleVersion, TaskControllerMS.Move.Conflict);
        }

        [Fact]
        public async Task Move_TwoRacingSaveChanges_OnSeparateConnections_ThrowsConcurrencyException_ServiceTranslatesToConflict()
        {
            // AC29's actual mechanism, independent of the explicit version
            // check in TaskService.Move (which never fires here: both scopes
            // read the same original Version before either writes). Two real
            // MySQL connections (two MyDbContext instances), not mocked.
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var assignee = await CreateAuthenticatedClientAsync("Member");
            var created = await CreateTaskAsync(mover.Client, assignee.UserId);
            var atTodo = await MoveAsync(mover.Client, created.Id, TaskWorkflowStatus.Todo, created.Version);

            var configuration = _factory.Services.GetRequiredService<IConfiguration>();

            await using var contextA = _dbFixture.CreateContext();
            await using var contextB = _dbFixture.CreateContext();
            var serviceA = TestServices.CreateTaskService(configuration, contextA);
            var serviceB = TestServices.CreateTaskService(configuration, contextB);

            var moveDto = new TaskMoveReqDto { Status = TaskWorkflowStatus.InProgress, Version = atTodo.Version };

            // D11: holder-only - both racing writers act as the assignee.
            var taskA = serviceA.Move(created.Id, moveDto, assignee.UserId);
            var taskB = serviceB.Move(created.Id, moveDto, assignee.UserId);
            await Task.WhenAll(taskA, taskB);

            var outcomes = new[] { await taskA, await taskB };
            Assert.Single(outcomes, o => o.ErrorCode == string.Empty);
            Assert.Single(outcomes, o => o.ErrorCode == TaskControllerMS.Move.Conflict);

            await using var assertContext = _dbFixture.CreateContext();
            var finalTask = await assertContext.Set<TaskItem>().SingleAsync(t => t.Id == created.Id);
            Assert.Equal(TaskWorkflowStatus.InProgress, finalTask.Status);

            // AC31/F04 AC10: exactly one StatusChanged entry for the winner,
            // none for the loser.
            var statusChangedCount = await assertContext.Set<TaskHistory>()
                .CountAsync(h => h.TaskId == created.Id && h.Event == TaskHistoryEvent.StatusChanged && h.ToValue == nameof(TaskWorkflowStatus.InProgress));
            Assert.Equal(1, statusChangedCount);

            // This move is Todo -> InProgress, not Review -> InProgress, so
            // neither racer raises one. ADR 0009 / f11 R14: Create already
            // wrote one Assigned notification (mover != assignee) before
            // either race started - that pre-existing row is the only one.
            Assert.Equal(1, await assertContext.Set<TaskNotification>().CountAsync(n => n.TaskId == created.Id && n.Event == TaskNotificationEvent.Assigned));
            Assert.Equal(0, await assertContext.Set<TaskNotification>().CountAsync(n => n.TaskId == created.Id && n.Event != TaskNotificationEvent.Assigned));
        }

        [Fact]
        public async Task Move_TwoConcurrentHttpRequests_ExactlyOneSucceeds_TaskAdvancesExactlyOneStep()
        {
            // AC29 (rewritten): two requests by the assignee (two tabs).
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var assignee = await CreateAuthenticatedClientAsync("Member");
            var created = await CreateTaskAsync(mover.Client, assignee.UserId);
            var atTodo = await MoveAsync(mover.Client, created.Id, TaskWorkflowStatus.Todo, created.Version);

            var payload = new { status = "InProgress", version = atTodo.Version };

            var task1 = assignee.Client.PutAsJsonAsync($"api/v1/tasks/{created.Id}/status", payload);
            var task2 = assignee.Client.PutAsJsonAsync($"api/v1/tasks/{created.Id}/status", payload);
            await Task.WhenAll(task1, task2);

            var responses = new[] { await task1, await task2 };
            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.BadRequest);

            var conflictResponse = responses.Single(r => r.StatusCode == HttpStatusCode.BadRequest);
            var conflictBody = await conflictResponse.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.Equal(TaskControllerMS.Move.Conflict, conflictBody!.ErrorCode);

            await using var context = _dbFixture.CreateContext();
            var finalTask = await context.Set<TaskItem>().SingleAsync(t => t.Id == created.Id);
            Assert.Equal(TaskWorkflowStatus.InProgress, finalTask.Status);
        }

        [Fact]
        public async Task Move_OtherDbUpdateException_IsNotTreatedAsConflict()
        {
            // IsDeadlock's filter matches MySQL error 1213 only. A different
            // DbUpdateException - here, an FK violation on
            // TaskHistories.ActorUserId caused by an actor id that doesn't
            // exist - must propagate uncaught, so the controller's generic
            // catch maps it to Task.Move.Exception (500), not Task.Move.Conflict.
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAsync(mover.Client);

            var configuration = _factory.Services.GetRequiredService<IConfiguration>();
            await using var context = _dbFixture.CreateContext();
            var service = TestServices.CreateTaskService(configuration, context, new GrantAllProjectAccess());

            const long nonExistentActorUserId = 999_999_999;
            var moveDto = new TaskMoveReqDto { Status = TaskWorkflowStatus.Todo, Version = task.Version };

            var thrown = await Assert.ThrowsAsync<DbUpdateException>(
                () => service.Move(task.Id, moveDto, nonExistentActorUserId));

            Assert.False(thrown is DbUpdateConcurrencyException);
        }

        [Fact]
        public async Task Move_RealDatabaseFailure_ThroughHttp_ReturnsExceptionCode_NotConflict()
        {
            // End-to-end counterpart to Move_OtherDbUpdateException_IsNotTreatedAsConflict:
            // a genuine FK violation reached through the real HTTP pipeline
            // (not a direct service call) still surfaces as Task.Move.Exception
            // (500), confirming TasksController's generic catch - not IsDeadlock -
            // handles it. "doomed" never creates a task (so no existing history
            // row references it yet, and its row can be hard-deleted), then
            // moves this task: the JWT stays valid after its user row is gone
            // (bearer auth doesn't re-query Users per request), so the new
            // StatusChanged entry's ActorUserId FK violates on write.
            var creator = await CreateAuthenticatedClientAsync("Member");
            var doomed = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAsync(creator.Client);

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

                var response = await doomed.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/status", new { status = "Todo", version = task.Version });
                var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

                Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
                Assert.Equal(TaskControllerMS.Move.Exception, body!.ErrorCode);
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
        }

        // ---- F02 capacity guard on Move (slice 3.1, f02-capacity.md Technical contract) ----

        [Fact]
        public async Task Move_AllowsThirdTask_WhenAssigneeHasExactlyTwoInProgress()
        {
            // AC1
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var assignee = await CreateAuthenticatedClientAsync("Member");
            for (var i = 0; i < 2; i++)
            {
                await CreateInProgressTaskAsync(mover.Client, assignee);
            }

            var third = await CreateTaskAsync(mover.Client, assignee.UserId);
            var atTodo = await MoveAsync(mover.Client, third.Id, TaskWorkflowStatus.Todo, third.Version);

            var moved = await MoveAsync(assignee.Client, third.Id, TaskWorkflowStatus.InProgress, atTodo.Version);

            Assert.Equal(TaskWorkflowStatus.InProgress, moved.Status);
            Assert.Equal(3, await CountActiveInProgressAsync(assignee.UserId));
        }

        [Fact]
        public async Task Move_Refuses_FourthTask_WhenAssigneeHasThreeInProgress_NamesAssigneeAndLimit_AndWritesNoHistory()
        {
            // AC2, AC22 (distinct code), F04 AC11 (no entry, task untouched)
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var assignee = await CreateAuthenticatedClientAsync("Member");
            for (var i = 0; i < 3; i++)
            {
                await CreateInProgressTaskAsync(mover.Client, assignee);
            }

            var fourth = await CreateTaskAsync(mover.Client, assignee.UserId);
            var atTodo = await MoveAsync(mover.Client, fourth.Id, TaskWorkflowStatus.Todo, fourth.Version);

            string assigneeUserName;
            await using (var context = _dbFixture.CreateContext())
            {
                assigneeUserName = (await context.Set<User>().SingleAsync(u => u.Id == assignee.UserId)).UserName!;
            }

            // D11: holder-only - the refused move is the assignee's own attempt.
            var response = await assignee.Client.PutAsJsonAsync($"api/v1/tasks/{fourth.Id}/status", new { status = "InProgress", version = atTodo.Version });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(TaskControllerMS.Move.CapacityReached, body!.ErrorCode);
            Assert.Equal($"{assigneeUserName} already has 3 tasks in progress, which is the limit.", body.Error);

            await using var assertContext = _dbFixture.CreateContext();
            var reloaded = await assertContext.Set<TaskItem>().SingleAsync(t => t.Id == fourth.Id);
            Assert.Equal(TaskWorkflowStatus.Todo, reloaded.Status);
            Assert.Equal(atTodo.Version, reloaded.Version);
            Assert.False(await assertContext.Set<TaskHistory>().AnyAsync(h => h.TaskId == fourth.Id && h.Event == TaskHistoryEvent.StatusChanged && h.ToValue == nameof(TaskWorkflowStatus.InProgress)));
            Assert.Equal(3, await CountActiveInProgressAsync(assignee.UserId));
        }

        [Fact]
        public async Task Move_Refuses_FourthTask_WhenAssigneeHasThreeInProgress_NamesAssigneeByDisplayName_WhenSet()
        {
            // Bug fix: the capacity message must follow a changed display name,
            // not keep showing the (stale) username.
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var assignee = await CreateAuthenticatedClientAsync("Member");
            for (var i = 0; i < 3; i++)
            {
                await CreateInProgressTaskAsync(mover.Client, assignee);
            }

            const string displayName = "Renamed Member";
            await using (var context = _dbFixture.CreateContext())
            {
                var assigneeUser = await context.Set<User>().SingleAsync(u => u.Id == assignee.UserId);
                assigneeUser.DisplayName = displayName;
                await context.SaveChangesAsync();
            }

            var fourth = await CreateTaskAsync(mover.Client, assignee.UserId);
            var atTodo = await MoveAsync(mover.Client, fourth.Id, TaskWorkflowStatus.Todo, fourth.Version);

            var response = await assignee.Client.PutAsJsonAsync($"api/v1/tasks/{fourth.Id}/status", new { status = "InProgress", version = atTodo.Version });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(TaskControllerMS.Move.CapacityReached, body!.ErrorCode);
            Assert.Equal($"{displayName} already has 3 tasks in progress, which is the limit.", body.Error);
        }

        [Fact]
        public async Task Move_Allows_WhenAssigneeHasNoTasksAtAll()
        {
            // AC3
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var assignee = await CreateAuthenticatedClientAsync("Member");

            var task = await CreateTaskAsync(mover.Client, assignee.UserId);
            var atTodo = await MoveAsync(mover.Client, task.Id, TaskWorkflowStatus.Todo, task.Version);

            var moved = await MoveAsync(assignee.Client, task.Id, TaskWorkflowStatus.InProgress, atTodo.Version);

            Assert.Equal(TaskWorkflowStatus.InProgress, moved.Status);
        }

        [Fact]
        public async Task Move_Allows_WhenAssigneeDropsBelowLimit_AfterMovingOneToReview()
        {
            // AC4: leaving InProgress toward Review frees the slot.
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var assignee = await CreateAuthenticatedClientAsync("Member");
            var inProgressTasks = new List<TaskDetailRes>();
            for (var i = 0; i < 3; i++)
            {
                inProgressTasks.Add(await CreateInProgressTaskAsync(mover.Client, assignee));
            }

            await MoveAsync(assignee.Client, inProgressTasks[0].Id, TaskWorkflowStatus.Review, inProgressTasks[0].Version);

            var fourth = await CreateTaskAsync(mover.Client, assignee.UserId);
            var atTodo = await MoveAsync(mover.Client, fourth.Id, TaskWorkflowStatus.Todo, fourth.Version);
            var moved = await MoveAsync(assignee.Client, fourth.Id, TaskWorkflowStatus.InProgress, atTodo.Version);

            Assert.Equal(TaskWorkflowStatus.InProgress, moved.Status);
        }

        [Fact]
        public async Task Move_Allows_WhenAssigneeDropsBelowLimit_AfterOneIsApprovedIntoDone()
        {
            // AC5: leaving InProgress toward Done also frees the slot.
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var assignee = await CreateAuthenticatedClientAsync("Member");
            var closer = await CreateAuthenticatedClientAsync("Manager");
            var inProgressTasks = new List<TaskDetailRes>();
            for (var i = 0; i < 3; i++)
            {
                inProgressTasks.Add(await CreateInProgressTaskAsync(mover.Client, assignee));
            }

            var atReview = await MoveAsync(assignee.Client, inProgressTasks[0].Id, TaskWorkflowStatus.Review, inProgressTasks[0].Version);
            var takenForDone = await TakeReviewAsync(closer.Client, atReview.Id, atReview.Version);
            var finishedForDone = await FinishReviewAsync(closer.Client, atReview.Id, takenForDone.Version);
            await MoveAsync(assignee.Client, atReview.Id, TaskWorkflowStatus.Done, finishedForDone.Version);

            var fourth = await CreateTaskAsync(mover.Client, assignee.UserId);
            var atTodo = await MoveAsync(mover.Client, fourth.Id, TaskWorkflowStatus.Todo, fourth.Version);
            var moved = await MoveAsync(assignee.Client, fourth.Id, TaskWorkflowStatus.InProgress, atTodo.Version);

            Assert.Equal(TaskWorkflowStatus.InProgress, moved.Status);
        }

        [Fact]
        public async Task Move_Refuses_Manager_SameAsAnyOtherCaller_NoRoleBypassesTheLimit()
        {
            // AC6/D4: no role, including Manager, bypasses the limit
            // (f12 PR1: Admin has no task access any more).
            var admin = await CreateAuthenticatedClientAsync("Manager");
            for (var i = 0; i < 3; i++)
            {
                await CreateInProgressTaskAsync(admin.Client, admin);
            }

            var fourth = await CreateTaskAsync(admin.Client, admin.UserId);
            var atTodo = await MoveAsync(admin.Client, fourth.Id, TaskWorkflowStatus.Todo, fourth.Version);

            var response = await admin.Client.PutAsJsonAsync($"api/v1/tasks/{fourth.Id}/status", new { status = "InProgress", version = atTodo.Version });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(TaskControllerMS.Move.CapacityReached, body!.ErrorCode);
        }

        [Fact]
        public async Task Move_Refuses_TodoToInProgress_WhenNoAssignee_WithCodeDistinctFromCapacity()
        {
            // AC11, AC22
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var task = await CreateTaskAsync(mover.Client);
            var atTodo = await MoveAsync(mover.Client, task.Id, TaskWorkflowStatus.Todo, task.Version);

            await AssertRejectedWithNoSideEffectsAsync(mover.Client, task.Id, TaskWorkflowStatus.InProgress, atTodo.Version, TaskControllerMS.Move.AssigneeRequired);
        }

        [Fact]
        public async Task Move_Allows_WhenCallerThemselvesIsAtCapacity_ButAssigneeIsNot()
        {
            // AC15: the limit applies to the assignee, never to the requester.
            // Manager: creates the fresh task assigned to a third party
            // (needs AssignAnyone).
            var busyMover = await CreateAuthenticatedClientAsync("Manager");
            for (var i = 0; i < 3; i++)
            {
                await CreateInProgressTaskAsync(busyMover.Client, busyMover);
            }

            var freshAssignee = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAsync(busyMover.Client, freshAssignee.UserId);
            var atTodo = await MoveAsync(busyMover.Client, task.Id, TaskWorkflowStatus.Todo, task.Version);

            // D11: holder-only - the move itself must be done by the
            // (fresh, below-capacity) assignee, not the busy caller.
            var moved = await MoveAsync(freshAssignee.Client, task.Id, TaskWorkflowStatus.InProgress, atTodo.Version);

            Assert.Equal(TaskWorkflowStatus.InProgress, moved.Status);
        }

        [Fact]
        public async Task Move_Refuses_WhenCallerIsNotAProjectMember_EvenWhenAssigneeIsAtCapacity_CountUnchanged()
        {
            // AC16 (move) regression: a refusal must not have any side effect on
            // the count, even when the target is sitting exactly at the limit.
            // f12 PR2 (Gate A Q10): the refusal is the not-found now (R14).
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var assignee = await CreateAuthenticatedClientAsync("Member");
            for (var i = 0; i < 3; i++)
            {
                await CreateInProgressTaskAsync(mover.Client, assignee);
            }

            var task = await CreateTaskAsync(mover.Client, assignee.UserId);
            var atTodo = await MoveAsync(mover.Client, task.Id, TaskWorkflowStatus.Todo, task.Version);

            var noPermissionCaller = await CreateAuthenticatedClientAsync(role: null);
            var response = await noPermissionCaller.Client.PutAsJsonAsync($"api/v1/tasks/{task.Id}/status", new { status = "InProgress", version = atTodo.Version });
            var body = await response.Content.ReadFromJsonAsync<ExecutionRes>();

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(TaskControllerMS.Move.NotFound, body!.ErrorCode);
            Assert.Equal(3, await CountActiveInProgressAsync(assignee.UserId));
        }

        [Fact]
        public async Task Move_ExcludesSoftDeletedInProgressTask_FromCapacityCount()
        {
            // AC20/D6: a soft-deleted InProgress task frees its slot.
            var manager = await CreateAuthenticatedClientAsync("Manager");
            var assignee = await CreateAuthenticatedClientAsync("Member");

            var toDelete = await CreateInProgressTaskAsync(manager.Client, assignee);
            for (var i = 0; i < 2; i++)
            {
                await CreateInProgressTaskAsync(manager.Client, assignee);
            }

            var deleteResponse = await manager.Client.DeleteAsync($"api/v1/tasks/{toDelete.Id}?version={toDelete.Version}");
            Assert.True(deleteResponse.IsSuccessStatusCode);

            var newTask = await CreateTaskAsync(manager.Client, assignee.UserId);
            var atTodo = await MoveAsync(manager.Client, newTask.Id, TaskWorkflowStatus.Todo, newTask.Version);

            var moved = await MoveAsync(assignee.Client, newTask.Id, TaskWorkflowStatus.InProgress, atTodo.Version);

            Assert.Equal(TaskWorkflowStatus.InProgress, moved.Status);
        }

        [Fact]
        public async Task Move_RespectsConfiguredLimit_WhenChangedFromDefault_WithNoCodeChange()
        {
            // AC19: TaskService is built directly with an in-memory
            // configuration of N=2 (precedent: the AC29 test above building
            // TaskService with the real IConfiguration). The boundary and the
            // message both follow N.
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var assignee = await CreateAuthenticatedClientAsync("Member");
            for (var i = 0; i < 2; i++)
            {
                await CreateInProgressTaskAsync(mover.Client, assignee);
            }

            var third = await CreateTaskAsync(mover.Client, assignee.UserId);
            var atTodo = await MoveAsync(mover.Client, third.Id, TaskWorkflowStatus.Todo, third.Version);

            var realConfiguration = _factory.Services.GetRequiredService<IConfiguration>();
            var timeZone = realConfiguration[ConfigKeys.Workflow.TimeZone];
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [ConfigKeys.Workflow.TimeZone] = timeZone,
                    [ConfigKeys.Workflow.MaxInProgressPerAssignee] = "2",
                })
                .Build();

            await using var context = _dbFixture.CreateContext();
            var service = TestServices.CreateTaskService(configuration, context);
            var moveDto = new TaskMoveReqDto { Status = TaskWorkflowStatus.InProgress, Version = atTodo.Version };

            // D11: the move itself must be performed as the assignee.
            var (errorCode, _, errorMessage) = await service.Move(third.Id, moveDto, assignee.UserId);

            Assert.Equal(TaskControllerMS.Move.CapacityReached, errorCode);
            Assert.Contains("2 tasks in progress", errorMessage);
        }

        [Fact]
        public async Task Move_TwoRacingSaveChanges_SameAssignee_DifferentTasks_ExactlyOneSucceeds()
        {
            // AC18(a): deterministic two-MyDbContext interleave on the
            // capacity guard, the token-on-Users analogue of the existing
            // AC29 test above (ADR 0002 / f02-capacity.md T1).
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var assignee = await CreateAuthenticatedClientAsync("Member");
            for (var i = 0; i < 2; i++)
            {
                await CreateInProgressTaskAsync(mover.Client, assignee);
            }

            var taskX = await CreateTaskAsync(mover.Client, assignee.UserId);
            var xAtTodo = await MoveAsync(mover.Client, taskX.Id, TaskWorkflowStatus.Todo, taskX.Version);
            var taskY = await CreateTaskAsync(mover.Client, assignee.UserId);
            var yAtTodo = await MoveAsync(mover.Client, taskY.Id, TaskWorkflowStatus.Todo, taskY.Version);

            var configuration = _factory.Services.GetRequiredService<IConfiguration>();
            await using var contextA = _dbFixture.CreateContext();
            await using var contextB = _dbFixture.CreateContext();
            var serviceA = TestServices.CreateTaskService(configuration, contextA);
            var serviceB = TestServices.CreateTaskService(configuration, contextB);

            var moveX = new TaskMoveReqDto { Status = TaskWorkflowStatus.InProgress, Version = xAtTodo.Version };
            var moveY = new TaskMoveReqDto { Status = TaskWorkflowStatus.InProgress, Version = yAtTodo.Version };

            // D11: both racing moves are performed as the (same) assignee.
            var resultA = serviceA.Move(taskX.Id, moveX, assignee.UserId);
            var resultB = serviceB.Move(taskY.Id, moveY, assignee.UserId);
            await Task.WhenAll(resultA, resultB);

            var outcomes = new[] { await resultA, await resultB };
            Assert.Single(outcomes, o => o.ErrorCode == string.Empty);
            Assert.Single(outcomes, o => o.ErrorCode is TaskControllerMS.Move.Conflict or TaskControllerMS.Move.CapacityReached);
            Assert.Equal(3, await CountActiveInProgressAsync(assignee.UserId));
        }

        [Fact]
        public async Task Move_TwoConcurrentHttpRequests_DifferentTasks_SameAssigneeAtLimitMinusOne_ExactlyOneSucceeds_AcrossManyRounds()
        {
            // AC18(b): HTTP Task.WhenAll, both requests by the assignee
            // (holder-only, D11 - "two tabs"), 10 rounds, a fresh assignee
            // each round.
            for (var round = 0; round < 10; round++)
            {
                var mover = await CreateAuthenticatedClientAsync("Manager");
                var assignee = await CreateAuthenticatedClientAsync("Member");
                for (var i = 0; i < 2; i++)
                {
                    await CreateInProgressTaskAsync(mover.Client, assignee);
                }

                var taskX = await CreateTaskAsync(mover.Client, assignee.UserId);
                var xAtTodo = await MoveAsync(mover.Client, taskX.Id, TaskWorkflowStatus.Todo, taskX.Version);
                var taskY = await CreateTaskAsync(mover.Client, assignee.UserId);
                var yAtTodo = await MoveAsync(mover.Client, taskY.Id, TaskWorkflowStatus.Todo, taskY.Version);

                var requestX = assignee.Client.PutAsJsonAsync($"api/v1/tasks/{taskX.Id}/status", new { status = "InProgress", version = xAtTodo.Version });
                var requestY = assignee.Client.PutAsJsonAsync($"api/v1/tasks/{taskY.Id}/status", new { status = "InProgress", version = yAtTodo.Version });
                await Task.WhenAll(requestX, requestY);

                var responses = new[] { await requestX, await requestY };
                Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);

                var failed = responses.Single(r => r.StatusCode != HttpStatusCode.OK);
                Assert.Equal(HttpStatusCode.BadRequest, failed.StatusCode);
                var failedBody = await failed.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
                Assert.True(
                    failedBody!.ErrorCode == TaskControllerMS.Move.Conflict || failedBody.ErrorCode == TaskControllerMS.Move.CapacityReached,
                    $"round {round}: unexpected error code {failedBody.ErrorCode}");

                Assert.Equal(3, await CountActiveInProgressAsync(assignee.UserId));

                await using var context = _dbFixture.CreateContext();
                var statusChangedCount = await context.Set<TaskHistory>().CountAsync(h =>
                    (h.TaskId == taskX.Id || h.TaskId == taskY.Id) && h.Event == TaskHistoryEvent.StatusChanged && h.ToValue == nameof(TaskWorkflowStatus.InProgress));
                Assert.Equal(1, statusChangedCount);
            }
        }

        [Fact]
        public async Task Move_TwoConcurrentHttpRequests_ActorIsTheAssignee_NeverReturns500_AcrossManyRounds()
        {
            // AC18(c): same shape as (b), actor = assignee, to exercise the
            // MySQL 1213 lock-upgrade deadlock path (f02-capacity.md T2) -
            // never a 500.
            for (var round = 0; round < 10; round++)
            {
                var mover = await CreateAuthenticatedClientAsync("Manager");
                var assignee = await CreateAuthenticatedClientAsync("Member");
                for (var i = 0; i < 2; i++)
                {
                    await CreateInProgressTaskAsync(mover.Client, assignee);
                }

                var taskX = await CreateTaskAsync(mover.Client, assignee.UserId);
                var xAtTodo = await MoveAsync(mover.Client, taskX.Id, TaskWorkflowStatus.Todo, taskX.Version);
                var taskY = await CreateTaskAsync(mover.Client, assignee.UserId);
                var yAtTodo = await MoveAsync(mover.Client, taskY.Id, TaskWorkflowStatus.Todo, taskY.Version);

                var requestX = assignee.Client.PutAsJsonAsync($"api/v1/tasks/{taskX.Id}/status", new { status = "InProgress", version = xAtTodo.Version });
                var requestY = assignee.Client.PutAsJsonAsync($"api/v1/tasks/{taskY.Id}/status", new { status = "InProgress", version = yAtTodo.Version });
                await Task.WhenAll(requestX, requestY);

                var responses = new[] { await requestX, await requestY };
                Assert.All(responses, r => Assert.NotEqual(HttpStatusCode.InternalServerError, r.StatusCode));
                Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);

                Assert.Equal(3, await CountActiveInProgressAsync(assignee.UserId));
            }
        }

        [Fact]
        public async Task Move_TwoConcurrentHttpRequests_DifferentAssignees_BothSucceed_NoSpuriousConflict()
        {
            // User-approved addition: two unrelated User rows must never
            // contend with each other (ADR 0002 "Consequences").
            var actor = await CreateAuthenticatedClientAsync("Manager");
            var assigneeOne = await CreateAuthenticatedClientAsync("Member");
            var assigneeTwo = await CreateAuthenticatedClientAsync("Member");

            var taskOne = await CreateTaskAsync(actor.Client, assigneeOne.UserId);
            var oneAtTodo = await MoveAsync(actor.Client, taskOne.Id, TaskWorkflowStatus.Todo, taskOne.Version);
            var taskTwo = await CreateTaskAsync(actor.Client, assigneeTwo.UserId);
            var twoAtTodo = await MoveAsync(actor.Client, taskTwo.Id, TaskWorkflowStatus.Todo, taskTwo.Version);

            // D11: each move is performed by its own assignee.
            var requestOne = assigneeOne.Client.PutAsJsonAsync($"api/v1/tasks/{taskOne.Id}/status", new { status = "InProgress", version = oneAtTodo.Version });
            var requestTwo = assigneeTwo.Client.PutAsJsonAsync($"api/v1/tasks/{taskTwo.Id}/status", new { status = "InProgress", version = twoAtTodo.Version });
            await Task.WhenAll(requestOne, requestTwo);

            var responses = new[] { await requestOne, await requestTwo };
            Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        }

        // ---- F04 AC18, DB level only (the read endpoint lands in slice 1.4) ----

        [Fact]
        public async Task TaskHistories_OrderByCreatedAtThenId_IsStable_WhenTimestampsTie()
        {
            await using var seedContext = _dbFixture.CreateContext();
            var task = new TaskItem
            {
                ProjectId = ProjectConstants.DefaultProjectId,
                Title = "Tie-break fixture",
                Status = TaskWorkflowStatus.Backlog,
                Priority = TaskPriority.Normal,
                Version = Guid.NewGuid(),
            };
            seedContext.Add(task);
            await seedContext.SaveChangesAsync();

            var sameInstant = DateTimeOffset.UtcNow;
            var first = new TaskHistory { TaskId = task.Id, Event = TaskHistoryEvent.Created, CreatedAt = sameInstant };
            var second = new TaskHistory { TaskId = task.Id, Event = TaskHistoryEvent.StatusChanged, CreatedAt = sameInstant, FromValue = "Backlog", ToValue = "Todo" };
            seedContext.AddRange(first, second);
            await seedContext.SaveChangesAsync();

            async Task<long[]> ReadOrderAsync()
            {
                await using var context = _dbFixture.CreateContext();
                return await context.Set<TaskHistory>()
                    .Where(h => h.TaskId == task.Id)
                    .OrderBy(h => h.CreatedAt).ThenBy(h => h.Id)
                    .Select(h => h.Id)
                    .ToArrayAsync();
            }

            var firstRead = await ReadOrderAsync();
            var secondRead = await ReadOrderAsync();

            Assert.Equal(new[] { first.Id, second.Id }, firstRead);
            Assert.Equal(firstRead, secondRead);
        }

        // ---- Helpers ----

        // f01-workflow.md Revision R2, D13: priority is never sent here - a
        // Member (the usual mover in this file) sending it at all, even the
        // default value, is refused (AC35). Tests that need a specific
        // priority go through the dedicated priority tests, not this helper.
        private async Task<TaskDetailRes> CreateTaskAsync(HttpClient client, long? assigneeId = null)
        {
            var payload = new Dictionary<string, object?> { ["title"] = $"Move test {Guid.NewGuid():N}" };
            if (assigneeId.HasValue)
            {
                payload["assigneeId"] = assigneeId.Value;
            }

            var response = await client.PostAsJsonAsync("api/v1/tasks", payload);
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(body!.Success, body.Error);
            return body.Result!;
        }

        // F02 capacity tests: creates a task pre-assigned to assignee and
        // advances it Backlog -> Todo (via mover, an open edge) ->
        // InProgress (D11: must be done by the assignee itself).
        private async Task<TaskDetailRes> CreateInProgressTaskAsync(HttpClient mover, (HttpClient Client, long UserId) assignee)
        {
            var task = await CreateTaskAsync(mover, assignee.UserId);
            var atTodo = await MoveAsync(mover, task.Id, TaskWorkflowStatus.Todo, task.Version);
            return await MoveAsync(assignee.Client, task.Id, TaskWorkflowStatus.InProgress, atTodo.Version);
        }

        private async Task<TaskDetailRes> AssignAsync(HttpClient client, long id, long? assigneeId, Guid version)
        {
            var response = await client.PutAsJsonAsync($"api/v1/tasks/{id}/assignee", new { assigneeId, version });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(response.IsSuccessStatusCode && body!.Success, $"assign failed: {body?.ErrorCode}");
            return body!.Result!;
        }

        private async Task<int> CountActiveInProgressAsync(long assigneeId)
        {
            await using var context = _dbFixture.CreateContext();
            return await context.Set<TaskItem>().CountAsync(t => t.AssigneeId == assigneeId && t.Status == TaskWorkflowStatus.InProgress);
        }

        private async Task<TaskDetailRes> MoveAsync(HttpClient client, long id, TaskWorkflowStatus status, Guid version)
        {
            var response = await client.PutAsJsonAsync($"api/v1/tasks/{id}/status", new { status = status.ToString(), version });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(response.IsSuccessStatusCode && body!.Success, $"move to {status} failed: {body?.ErrorCode}");
            return body!.Result!;
        }

        private async Task AssertRejectedWithNoSideEffectsAsync(HttpClient client, long taskId, TaskWorkflowStatus targetStatus, Guid version, string expectedErrorCode)
        {
            TaskWorkflowStatus statusBefore;
            Guid versionBefore;
            int historyCountBefore;
            int notificationCountBefore;

            await using (var before = _dbFixture.CreateContext())
            {
                var task = await before.Set<TaskItem>().SingleAsync(t => t.Id == taskId);
                statusBefore = task.Status;
                versionBefore = task.Version;
                historyCountBefore = await before.Set<TaskHistory>().CountAsync(h => h.TaskId == taskId);
                notificationCountBefore = await before.Set<TaskNotification>().CountAsync(n => n.TaskId == taskId);
            }

            var response = await client.PutAsJsonAsync($"api/v1/tasks/{taskId}/status", new { status = targetStatus.ToString(), version });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.False(body!.Success);
            Assert.Equal(expectedErrorCode, body.ErrorCode);

            await using (var after = _dbFixture.CreateContext())
            {
                var task = await after.Set<TaskItem>().SingleAsync(t => t.Id == taskId);
                Assert.Equal(statusBefore, task.Status);
                Assert.Equal(versionBefore, task.Version);
                Assert.Equal(historyCountBefore, await after.Set<TaskHistory>().CountAsync(h => h.TaskId == taskId));
                Assert.Equal(notificationCountBefore, await after.Set<TaskNotification>().CountAsync(n => n.TaskId == taskId));
            }
        }

        // Walks a freshly created task along the legal path to the given
        // status. Backlog->Todo->InProgress->Review is driven by `mover`
        // (not the assignee); Review->Done is driven by a third caller so D5
        // holds for every status this helper can reach.
        private async Task<(TaskDetailRes Task, HttpClient Mover, long AssigneeId, HttpClient AssigneeClient)> AdvanceToStatusAsync(TaskWorkflowStatus target)
        {
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var assignee = await CreateAuthenticatedClientAsync("Member");

            var current = await CreateTaskAsync(mover.Client, assignee.UserId);
            if (target == TaskWorkflowStatus.Backlog)
            {
                return (current, mover.Client, assignee.UserId, assignee.Client);
            }

            current = await MoveAsync(mover.Client, current.Id, TaskWorkflowStatus.Todo, current.Version);
            if (target == TaskWorkflowStatus.Todo)
            {
                return (current, mover.Client, assignee.UserId, assignee.Client);
            }

            // D11: holder-only - Todo->InProgress and InProgress->Review may
            // only be performed by the assignee, not by mover.
            current = await MoveAsync(assignee.Client, current.Id, TaskWorkflowStatus.InProgress, current.Version);
            if (target == TaskWorkflowStatus.InProgress)
            {
                return (current, mover.Client, assignee.UserId, assignee.Client);
            }

            current = await MoveAsync(assignee.Client, current.Id, TaskWorkflowStatus.Review, current.Version);
            if (target == TaskWorkflowStatus.Review)
            {
                return (current, mover.Client, assignee.UserId, assignee.Client);
            }

            // ADR 0010 / f11 Amendment A1: closer takes the review and
            // finishes it; the holder (assignee) performs the Done move -
            // the reviewer no longer has a Done edge at all.
            var closer = await CreateAuthenticatedClientAsync("Manager");
            var taken = await TakeReviewAsync(closer.Client, current.Id, current.Version);
            var finished = await FinishReviewAsync(closer.Client, current.Id, taken.Version);
            current = await MoveAsync(assignee.Client, current.Id, TaskWorkflowStatus.Done, finished.Version);
            return (current, mover.Client, assignee.UserId, assignee.Client);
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

        private async Task<(HttpClient Client, long UserId)> CreateAuthenticatedClientAsync(string? role)
        {
            var userName = $"slice12-{Guid.NewGuid():N}";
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
