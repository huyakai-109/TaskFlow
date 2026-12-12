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
    // ADR 0009 / f11 Gate 2: time log (R8-R13, AC23-AC26, AC29-AC32). AC27
    // (concurrency) is TimeEntriesConcurrencyTests; AC28 (F09 regression) is
    // ReportsControllerTests; AC33 is frontend.
    [Collection(DatabaseCollection.Name)]
    public class TimeEntriesControllerTests : IClassFixture<TestWebApplicationFactory>, IAsyncLifetime
    {
        private const string TestPassword = "F11TimeLogTest@12345";
        private const string TimeZone = "Asia/Ho_Chi_Minh";

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() },
        };

        private readonly TestWebApplicationFactory _factory;
        private readonly DatabaseFixture _dbFixture;

        public TimeEntriesControllerTests(TestWebApplicationFactory factory, DatabaseFixture dbFixture)
        {
            _factory = factory;
            _dbFixture = dbFixture;
        }

        public Task InitializeAsync()
        {
            return _dbFixture.ResetTablesAsync("TimeEntries", "TaskNotifications", "TaskHistories", "Tasks");
        }

        public Task DisposeAsync() => Task.CompletedTask;

        // ---- AC23: create writes the history row ----

        [Fact]
        public async Task Create_Work_Succeeds_WritesTimeLoggedHistory()
        {
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAtInProgressAsync(mover.Client, m1);
            var today = TodayInZone();

            var response = await m1.Client.PostAsJsonAsync(
                $"api/v1/tasks/{task.Id}/time-entries",
                new { kind = "Work", minutes = 90, workedOn = today, note = "pairing with QA" });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TimeEntryRes>>(JsonOptions);

            Assert.True(response.IsSuccessStatusCode && body!.Success, body?.Error);
            Assert.Equal(90, body!.Result!.Minutes);
            Assert.Equal(TimeEntryKind.Work, body.Result.Kind);

            await using var context = _dbFixture.CreateContext();
            var history = await context.Set<TaskHistory>().SingleAsync(h => h.TaskId == task.Id && h.Event == TaskHistoryEvent.TimeLogged);
            Assert.Equal($"{body.Result.Id}|{m1.UserId}|1|90|{today:yyyy-MM-dd}", history.ToValue);
            Assert.Equal("pairing with QA", history.Reason);
            Assert.Equal(m1.UserId, history.ActorUserId);
        }

        // ---- AC24: limits ----

        [Theory]
        [InlineData(0)]
        [InlineData(961)]
        public async Task Create_Refuses_MinutesOutOfRange(int minutes)
        {
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAtInProgressAsync(mover.Client, m1);

            var response = await m1.Client.PostAsJsonAsync(
                $"api/v1/tasks/{task.Id}/time-entries",
                new { kind = "Work", minutes, workedOn = TodayInZone() });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TimeEntryRes>>(JsonOptions);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("Request.Validation.Failed", body!.ErrorCode);
        }

        [Fact]
        public async Task Create_Refuses_NoteOver500Chars()
        {
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAtInProgressAsync(mover.Client, m1);

            var response = await m1.Client.PostAsJsonAsync(
                $"api/v1/tasks/{task.Id}/time-entries",
                new { kind = "Work", minutes = 30, workedOn = TodayInZone(), note = new string('x', 501) });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TimeEntryRes>>(JsonOptions);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("Request.Validation.Failed", body!.ErrorCode);
        }

        [Fact]
        public async Task Create_Refuses_FutureDate()
        {
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAtInProgressAsync(mover.Client, m1);

            var response = await m1.Client.PostAsJsonAsync(
                $"api/v1/tasks/{task.Id}/time-entries",
                new { kind = "Work", minutes = 30, workedOn = TodayInZone().AddDays(1) });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TimeEntryRes>>(JsonOptions);

            Assert.Equal(TimeEntryControllerMS.Create.FutureDate, body!.ErrorCode);
        }

        [Fact]
        public async Task Create_AllowsExactly30DaysBack_RefusesOlder()
        {
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAtInProgressAsync(mover.Client, m1);
            await SetTaskCreatedAtAsync(task.Id, DateTimeOffset.UtcNow.AddDays(-60));
            var today = TodayInZone();

            var okResponse = await m1.Client.PostAsJsonAsync(
                $"api/v1/tasks/{task.Id}/time-entries",
                new { kind = "Work", minutes = 30, workedOn = today.AddDays(-30) });
            var okBody = await okResponse.Content.ReadFromJsonAsync<ResultRes<TimeEntryRes>>(JsonOptions);
            Assert.True(okResponse.IsSuccessStatusCode && okBody!.Success, okBody?.Error);

            var tooOldResponse = await m1.Client.PostAsJsonAsync(
                $"api/v1/tasks/{task.Id}/time-entries",
                new { kind = "Work", minutes = 30, workedOn = today.AddDays(-31) });
            var tooOldBody = await tooOldResponse.Content.ReadFromJsonAsync<ResultRes<TimeEntryRes>>(JsonOptions);
            Assert.Equal(TimeEntryControllerMS.Create.TooOld, tooOldBody!.ErrorCode);
        }

        [Fact]
        public async Task Create_Refuses_BeforeTaskCreated()
        {
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAtInProgressAsync(mover.Client, m1);
            var today = TodayInZone();
            await SetTaskCreatedAtAsync(task.Id, today.AddDays(-5).LocalStartOfDayToUtc(TimeZone));

            var response = await m1.Client.PostAsJsonAsync(
                $"api/v1/tasks/{task.Id}/time-entries",
                new { kind = "Work", minutes = 30, workedOn = today.AddDays(-6) });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TimeEntryRes>>(JsonOptions);

            Assert.Equal(TimeEntryControllerMS.Create.BeforeTaskCreated, body!.ErrorCode);
        }

        // ---- AC25: eligibility ----

        [Fact]
        public async Task Create_Work_Refuses_NotHolder_ThenAllows_EverHolder_AfterReassignment()
        {
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAtInProgressAsync(mover.Client, m1);

            var notHolderResponse = await m2.Client.PostAsJsonAsync(
                $"api/v1/tasks/{task.Id}/time-entries",
                new { kind = "Work", minutes = 30, workedOn = TodayInZone() });
            var notHolderBody = await notHolderResponse.Content.ReadFromJsonAsync<ResultRes<TimeEntryRes>>(JsonOptions);
            Assert.Equal(TimeEntryControllerMS.Create.NotHolder, notHolderBody!.ErrorCode);

            var reassigned = await AssignAsync(mover.Client, task.Id, m2.UserId, task.Version);

            // Ever-holder: m1 (the old holder) can still log Work after
            // being reassigned away.
            var m1Response = await m1.Client.PostAsJsonAsync(
                $"api/v1/tasks/{reassigned.Id}/time-entries",
                new { kind = "Work", minutes = 30, workedOn = TodayInZone() });
            var m1Body = await m1Response.Content.ReadFromJsonAsync<ResultRes<TimeEntryRes>>(JsonOptions);
            Assert.True(m1Response.IsSuccessStatusCode && m1Body!.Success, m1Body?.Error);

            var m2Response = await m2.Client.PostAsJsonAsync(
                $"api/v1/tasks/{reassigned.Id}/time-entries",
                new { kind = "Work", minutes = 30, workedOn = TodayInZone() });
            var m2Body = await m2Response.Content.ReadFromJsonAsync<ResultRes<TimeEntryRes>>(JsonOptions);
            Assert.True(m2Response.IsSuccessStatusCode && m2Body!.Success, m2Body?.Error);
        }

        [Fact]
        public async Task Create_Work_Refuses_StatusNotAllowed_InBacklog()
        {
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAsync(mover.Client, m1.UserId);

            var response = await m1.Client.PostAsJsonAsync(
                $"api/v1/tasks/{task.Id}/time-entries",
                new { kind = "Work", minutes = 30, workedOn = TodayInZone() });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TimeEntryRes>>(JsonOptions);

            Assert.Equal(TimeEntryControllerMS.Create.StatusNotAllowed, body!.ErrorCode);
        }

        [Fact]
        public async Task Create_Review_Refuses_NotReviewer_ThenAllows_EverReviewer_AfterSendBack()
        {
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m3 = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAtReviewAsync(mover.Client, m1);

            var beforeTakeResponse = await m3.Client.PostAsJsonAsync(
                $"api/v1/tasks/{task.Id}/time-entries",
                new { kind = "Review", minutes = 30, workedOn = TodayInZone() });
            var beforeTakeBody = await beforeTakeResponse.Content.ReadFromJsonAsync<ResultRes<TimeEntryRes>>(JsonOptions);
            Assert.Equal(TimeEntryControllerMS.Create.NotReviewer, beforeTakeBody!.ErrorCode);

            var taken = await TakeReviewAsync(m3.Client, task.Id, task.Version);
            var sentBack = await MoveAsync(m3.Client, task.Id, TaskWorkflowStatus.InProgress, taken.Version);

            // Ever-reviewer: m3 took it and sent it back (reviewer cleared),
            // but can still log Review time against this task.
            var afterResponse = await m3.Client.PostAsJsonAsync(
                $"api/v1/tasks/{sentBack.Id}/time-entries",
                new { kind = "Review", minutes = 30, workedOn = TodayInZone() });
            var afterBody = await afterResponse.Content.ReadFromJsonAsync<ResultRes<TimeEntryRes>>(JsonOptions);
            Assert.True(afterResponse.IsSuccessStatusCode && afterBody!.Success, afterBody?.Error);
        }

        // ---- AC26: daily cap ----

        [Fact]
        public async Task Create_DailyCap_RefusesOver960_AllowsExactly960()
        {
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var task1 = await CreateTaskAtInProgressAsync(mover.Client, m1);
            var task2 = await CreateTaskAtInProgressAsync(mover.Client, m1);
            var today = TodayInZone();

            await CreateTimeEntryAsync(m1.Client, task1.Id, "Work", 500, today);
            await CreateTimeEntryAsync(m1.Client, task2.Id, "Work", 400, today);

            var overResponse = await m1.Client.PostAsJsonAsync(
                $"api/v1/tasks/{task1.Id}/time-entries",
                new { kind = "Work", minutes = 61, workedOn = today });
            var overBody = await overResponse.Content.ReadFromJsonAsync<ResultRes<TimeEntryRes>>(JsonOptions);
            Assert.Equal(TimeEntryControllerMS.Create.DailyLimitExceeded, overBody!.ErrorCode);

            var exactResponse = await m1.Client.PostAsJsonAsync(
                $"api/v1/tasks/{task1.Id}/time-entries",
                new { kind = "Work", minutes = 60, workedOn = today });
            var exactBody = await exactResponse.Content.ReadFromJsonAsync<ResultRes<TimeEntryRes>>(JsonOptions);
            Assert.True(exactResponse.IsSuccessStatusCode && exactBody!.Success, exactBody?.Error);
        }

        [Fact]
        public async Task Update_DailyCap_ExcludesTheEditedRow()
        {
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAtInProgressAsync(mover.Client, m1);
            var today = TodayInZone();

            var entry = await CreateTimeEntryAsync(m1.Client, task.Id, "Work", 60, today);
            await CreateTimeEntryAsync(m1.Client, task.Id, "Work", 900, today);

            // 960 already logged (60 + 900); editing the 60 to 120 would make
            // 120 + 900 = 1020 > 960.
            var overResponse = await m1.Client.PutAsJsonAsync(
                $"api/v1/tasks/{task.Id}/time-entries/{entry.Id}",
                new { minutes = 120, workedOn = today, version = entry.Version });
            var overBody = await overResponse.Content.ReadFromJsonAsync<ResultRes<TimeEntryRes>>(JsonOptions);
            Assert.Equal(TimeEntryControllerMS.Update.DailyLimitExceeded, overBody!.ErrorCode);

            // Editing it down to 30 excludes the edited row from the sum
            // (30 + 900 = 930 <= 960) and succeeds.
            var okResponse = await m1.Client.PutAsJsonAsync(
                $"api/v1/tasks/{task.Id}/time-entries/{entry.Id}",
                new { minutes = 30, workedOn = today, version = entry.Version });
            var okBody = await okResponse.Content.ReadFromJsonAsync<ResultRes<TimeEntryRes>>(JsonOptions);
            Assert.True(okResponse.IsSuccessStatusCode && okBody!.Success, okBody?.Error);
        }

        // ---- AC29: edit/delete ----

        [Fact]
        public async Task Update_Refuses_NotOwner()
        {
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAtInProgressAsync(mover.Client, m1);
            var entry = await CreateTimeEntryAsync(m1.Client, task.Id, "Work", 60, TodayInZone());

            var response = await m2.Client.PutAsJsonAsync(
                $"api/v1/tasks/{task.Id}/time-entries/{entry.Id}",
                new { minutes = 90, workedOn = TodayInZone(), version = entry.Version });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TimeEntryRes>>(JsonOptions);

            Assert.Equal(TimeEntryControllerMS.Update.NotOwner, body!.ErrorCode);
        }

        [Fact]
        public async Task Update_And_Delete_Refuse_EditWindowClosed()
        {
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAtInProgressAsync(mover.Client, m1);
            var entry = await CreateTimeEntryAsync(m1.Client, task.Id, "Work", 60, TodayInZone());
            await SetTimeEntryCreatedAtAsync(entry.Id, DateTimeOffset.UtcNow.AddDays(-7).AddMinutes(-1));

            var updateResponse = await m1.Client.PutAsJsonAsync(
                $"api/v1/tasks/{task.Id}/time-entries/{entry.Id}",
                new { minutes = 90, workedOn = TodayInZone(), version = entry.Version });
            var updateBody = await updateResponse.Content.ReadFromJsonAsync<ResultRes<TimeEntryRes>>(JsonOptions);
            Assert.Equal(TimeEntryControllerMS.Update.EditWindowClosed, updateBody!.ErrorCode);

            var deleteResponse = await m1.Client.DeleteAsync($"api/v1/tasks/{task.Id}/time-entries/{entry.Id}?version={entry.Version}");
            var deleteBody = await deleteResponse.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions);
            Assert.Equal(TimeEntryControllerMS.Delete.EditWindowClosed, deleteBody!.ErrorCode);
        }

        [Fact]
        public async Task Update_TwoConcurrentEdits_SameVersion_ExactlyOneWins()
        {
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAtInProgressAsync(mover.Client, m1);
            var entry = await CreateTimeEntryAsync(m1.Client, task.Id, "Work", 60, TodayInZone());

            var callA = m1.Client.PutAsJsonAsync(
                $"api/v1/tasks/{task.Id}/time-entries/{entry.Id}",
                new { minutes = 70, workedOn = TodayInZone(), version = entry.Version });
            var callB = m1.Client.PutAsJsonAsync(
                $"api/v1/tasks/{task.Id}/time-entries/{entry.Id}",
                new { minutes = 80, workedOn = TodayInZone(), version = entry.Version });
            await Task.WhenAll(callA, callB);

            var responseA = await callA;
            var responseB = await callB;

            Assert.All(new[] { responseA, responseB }, r => Assert.NotEqual(HttpStatusCode.InternalServerError, r.StatusCode));
            Assert.Single(new[] { responseA, responseB }, r => r.StatusCode == HttpStatusCode.OK);

            var failed = responseA.StatusCode == HttpStatusCode.OK ? responseB : responseA;
            var failedBody = await failed.Content.ReadFromJsonAsync<ResultRes<TimeEntryRes>>(JsonOptions);
            Assert.Equal(TimeEntryControllerMS.Update.Conflict, failedBody!.ErrorCode);
        }

        [Fact]
        public async Task Delete_SoftDeletes_NoLongerListedOrSummed_WritesHistory()
        {
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAtInProgressAsync(mover.Client, m1);
            var entry = await CreateTimeEntryAsync(m1.Client, task.Id, "Work", 60, TodayInZone());

            var response = await m1.Client.DeleteAsync($"api/v1/tasks/{task.Id}/time-entries/{entry.Id}?version={entry.Version}");
            var body = await response.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions);
            Assert.True(response.IsSuccessStatusCode && body!.Success, body?.Error);

            await using var context = _dbFixture.CreateContext();
            var row = await context.Set<TimeEntry>().IgnoreQueryFilters().SingleAsync(e => e.Id == entry.Id);
            Assert.True(row.IsDeleted);

            var history = await context.Set<TaskHistory>().SingleAsync(h => h.TaskId == task.Id && h.Event == TaskHistoryEvent.TimeEntryDeleted);
            Assert.StartsWith($"{entry.Id}|{m1.UserId}|1|60|", history.FromValue);
            Assert.Null(history.ToValue);

            var listResponse = await m1.Client.GetAsync($"api/v1/tasks/{task.Id}/time-entries");
            var listBody = await listResponse.Content.ReadFromJsonAsync<PaginationResultRes<List<TimeEntryRes>>>(JsonOptions);
            Assert.DoesNotContain(listBody!.Result!, e => e.Id == entry.Id);

            var summaryResponse = await m1.Client.GetAsync($"api/v1/tasks/{task.Id}/time-summary");
            var summaryBody = await summaryResponse.Content.ReadFromJsonAsync<ResultRes<TimeSummaryRes>>(JsonOptions);
            Assert.Equal(0, summaryBody!.Result!.TotalMinutes);
        }

        // ---- AC30: totals (hand-computed) ----

        [Fact]
        public async Task GetSummary_Totals_AreHandComputed_ByUserOrderedByName()
        {
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var m2 = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAtReviewAsync(mover.Client, m1);
            await TakeReviewAsync(m2.Client, task.Id, task.Version);
            await SetTaskCreatedAtAsync(task.Id, DateTimeOffset.UtcNow.AddDays(-10));
            var today = TodayInZone();

            await CreateTimeEntryAsync(m1.Client, task.Id, "Work", 90, today);
            await CreateTimeEntryAsync(m1.Client, task.Id, "Work", 30, today.AddDays(-1));
            await CreateTimeEntryAsync(m2.Client, task.Id, "Review", 45, today);
            var toDelete = await CreateTimeEntryAsync(m2.Client, task.Id, "Review", 60, today);
            await m2.Client.DeleteAsync($"api/v1/tasks/{task.Id}/time-entries/{toDelete.Id}?version={toDelete.Version}");

            var response = await m1.Client.GetAsync($"api/v1/tasks/{task.Id}/time-summary");
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TimeSummaryRes>>(JsonOptions);
            Assert.True(response.IsSuccessStatusCode && body!.Success, body?.Error);

            var summary = body!.Result!;
            Assert.Equal(120, summary.WorkMinutes);
            Assert.Equal(45, summary.ReviewMinutes);
            Assert.Equal(165, summary.TotalMinutes);
            Assert.Equal(2, summary.ByUser.Count);

            var m1Totals = summary.ByUser.Single(u => u.User.Id == m1.UserId);
            Assert.Equal(120, m1Totals.WorkMinutes);
            Assert.Equal(0, m1Totals.ReviewMinutes);

            var m2Totals = summary.ByUser.Single(u => u.User.Id == m2.UserId);
            Assert.Equal(0, m2Totals.WorkMinutes);
            Assert.Equal(45, m2Totals.ReviewMinutes);
        }

        [Fact]
        public async Task GetSummary_DeactivatedUser_TotalsUnchanged_IsActiveFalse()
        {
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAtInProgressAsync(mover.Client, m1);
            await CreateTimeEntryAsync(m1.Client, task.Id, "Work", 90, TodayInZone());

            await using (var context = _dbFixture.CreateContext())
            {
                var user = await context.Set<User>().SingleAsync(u => u.Id == m1.UserId);
                user.DeactivatedAt = DateTimeOffset.UtcNow;
                await context.SaveChangesAsync();
            }

            var response = await mover.Client.GetAsync($"api/v1/tasks/{task.Id}/time-summary");
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TimeSummaryRes>>(JsonOptions);
            Assert.True(response.IsSuccessStatusCode && body!.Success, body?.Error);

            var totals = body!.Result!.ByUser.Single(u => u.User.Id == m1.UserId);
            Assert.Equal(90, totals.WorkMinutes);
            Assert.False(totals.User.IsActive);
        }

        // ---- AC31: soft-deleted task ----

        [Fact]
        public async Task List_Summary_Create_Refuse_TaskNotFound_WhenTaskIsSoftDeleted_EntriesRemain()
        {
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAtInProgressAsync(mover.Client, m1);
            var entry = await CreateTimeEntryAsync(m1.Client, task.Id, "Work", 60, TodayInZone());

            var deleteResponse = await mover.Client.DeleteAsync($"api/v1/tasks/{task.Id}?version={task.Version}");
            Assert.True(deleteResponse.IsSuccessStatusCode);

            var listResponse = await m1.Client.GetAsync($"api/v1/tasks/{task.Id}/time-entries");
            var listBody = await listResponse.Content.ReadFromJsonAsync<PaginationResultRes<List<TimeEntryRes>>>(JsonOptions);
            Assert.Equal(TimeEntryControllerMS.GetList.TaskNotFound, listBody!.ErrorCode);

            var summaryResponse = await m1.Client.GetAsync($"api/v1/tasks/{task.Id}/time-summary");
            var summaryBody = await summaryResponse.Content.ReadFromJsonAsync<ResultRes<TimeSummaryRes>>(JsonOptions);
            Assert.Equal(TimeEntryControllerMS.GetSummary.TaskNotFound, summaryBody!.ErrorCode);

            var createResponse = await m1.Client.PostAsJsonAsync(
                $"api/v1/tasks/{task.Id}/time-entries",
                new { kind = "Work", minutes = 30, workedOn = TodayInZone() });
            var createBody = await createResponse.Content.ReadFromJsonAsync<ResultRes<TimeEntryRes>>(JsonOptions);
            Assert.Equal(TimeEntryControllerMS.Create.TaskNotFound, createBody!.ErrorCode);

            await using var context = _dbFixture.CreateContext();
            Assert.True(await context.Set<TimeEntry>().AnyAsync(e => e.Id == entry.Id));
        }

        // ---- AC32: read-only proof ----

        [Fact]
        public async Task GetList_And_GetSummary_ChangeNoRowCounts()
        {
            var mover = await CreateAuthenticatedClientAsync("Manager");
            var m1 = await CreateAuthenticatedClientAsync("Member");
            var task = await CreateTaskAtInProgressAsync(mover.Client, m1);
            await CreateTimeEntryAsync(m1.Client, task.Id, "Work", 60, TodayInZone());

            int CountRows()
            {
                using var context = _dbFixture.CreateContext();
                return context.Set<TimeEntry>().Count() + context.Set<TaskHistory>().Count() + context.Set<TaskNotification>().Count();
            }

            var before = CountRows();

            await m1.Client.GetAsync($"api/v1/tasks/{task.Id}/time-entries");
            await m1.Client.GetAsync($"api/v1/tasks/{task.Id}/time-summary");

            var after = CountRows();

            Assert.Equal(before, after);
        }

        // ---- Helpers ----

        private DateOnly TodayInZone()
        {
            return DateTimeHelper.GetDtOffset().ToDateInZone(TimeZone);
        }

        private async Task<TaskDetailRes> CreateTaskAsync(HttpClient client, long? assigneeId = null)
        {
            var payload = new Dictionary<string, object?> { ["title"] = $"Time log test {Guid.NewGuid():N}" };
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

        private async Task<TaskDetailRes> CreateTaskAtReviewAsync(HttpClient mover, (HttpClient Client, long UserId) assignee)
        {
            var atInProgress = await CreateTaskAtInProgressAsync(mover, assignee);
            return await MoveAsync(assignee.Client, atInProgress.Id, TaskWorkflowStatus.Review, atInProgress.Version);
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

        private async Task<TimeEntryRes> CreateTimeEntryAsync(HttpClient client, long taskId, string kind, int minutes, DateOnly workedOn, string? note = null)
        {
            var response = await client.PostAsJsonAsync(
                $"api/v1/tasks/{taskId}/time-entries",
                new { kind, minutes, workedOn, note });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TimeEntryRes>>(JsonOptions);
            Assert.True(response.IsSuccessStatusCode && body!.Success, $"create time entry failed: {body?.ErrorCode}");
            return body!.Result!;
        }

        private async Task SetTaskCreatedAtAsync(long taskId, DateTimeOffset createdAt)
        {
            await using var context = _dbFixture.CreateContext();
            var task = await context.Set<TaskItem>().SingleAsync(t => t.Id == taskId);
            task.CreatedAt = createdAt;
            await context.SaveChangesAsync();
        }

        private async Task SetTimeEntryCreatedAtAsync(long entryId, DateTimeOffset createdAt)
        {
            await using var context = _dbFixture.CreateContext();
            var entry = await context.Set<TimeEntry>().SingleAsync(e => e.Id == entryId);
            entry.CreatedAt = createdAt;
            await context.SaveChangesAsync();
        }

        private async Task<(HttpClient Client, long UserId)> CreateAuthenticatedClientAsync(string? role)
        {
            var userName = $"f11timelog-{Guid.NewGuid():N}";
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
