using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Api.Models.Responses.Auth;
using TaskFlow.Api.Models.Responses.Base;
using TaskFlow.Api.Models.Responses.Notifications;
using TaskFlow.Api.Models.Responses.Projects;
using TaskFlow.Api.Models.Responses.Reports;
using TaskFlow.Api.Models.Responses.Tasks;
using TaskFlow.BusinessLogic.Services;
using TaskFlow.Common.Constants;
using TaskFlow.Common.Constants.Messages;
using TaskFlow.Common.Enums;
using TaskFlow.DataAccess.Entities;
using TaskFlow.DataAccess.Scoping;
using TaskFlow.Tests.Fixtures;

namespace TaskFlow.Tests.Http
{
    // f12 §9 "Leak-test matrix" (AC9), AC16, AC19, AC20. Fixture as in the
    // spec: projects A and B; MA Manager of A, mA Member of A only, MB
    // Manager of B, mB Member of B, admin, xA added to A then removed through
    // the route, n0 a non-Admin user in no project (not in Default). Plus dM,
    // a Manager of Default, and xD, removed from Default, for the compat rows.
    //
    // NF everywhere means: the same caller's request with id 999999 gives the
    // same HTTP status, content type and body, byte for byte (R14).
    [Collection(DatabaseCollection.Name)]
    public class F12LeakMatrixTests : IClassFixture<TestWebApplicationFactory>, IClassFixture<F12LeakMatrixTests.WorldHolder>, IAsyncLifetime
    {
        private const string TestPassword = "F12LeakMatrix@12345";
        private const long Missing = 999_999;
        private const string AnyVersion = "00000000-0000-0000-0000-000000000001";

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() },
        };

        private readonly TestWebApplicationFactory _factory;
        private readonly DatabaseFixture _dbFixture;
        private readonly WorldHolder _holder;

        public F12LeakMatrixTests(TestWebApplicationFactory factory, DatabaseFixture dbFixture, WorldHolder holder)
        {
            _factory = factory;
            _dbFixture = dbFixture;
            _holder = holder;
        }

        private World W => _holder.World!;

        public async Task InitializeAsync()
        {
            await _holder.Gate.WaitAsync();
            try
            {
                _holder.World ??= await BuildWorldAsync();
            }
            finally
            {
                _holder.Gate.Release();
            }
        }

        public Task DisposeAsync() => Task.CompletedTask;

        public static IEnumerable<object[]> NonMembers() => [["mB"], ["admin"], ["xA"]];

        // ---- GET projects ----

        [Fact]
        public async Task GetProjects_EachCallerSeesOnlyTheirOwnProjects()
        {
            Assert.Equal([W.B], await ProjectIdsAsync(W.Caller("mB")));
            Assert.Empty(await ProjectIdsAsync(W.Caller("admin")));
            Assert.DoesNotContain(W.A, await ProjectIdsAsync(W.Caller("xA")));
            Assert.Equal([W.A], await ProjectIdsAsync(W.Caller("mA")));
        }

        // ---- projects/{A}/... ----

        [Theory]
        [MemberData(nameof(NonMembers))]
        public async Task ProjectRoutes_NonMemberAdminAndRemoved_GetTheMissingIdResponse(string who)
        {
            var client = W.Caller(who).Client;
            foreach (var path in new[] { "projects/{0}", "projects/{0}/members", "projects/{0}/workload", "projects/{0}/tasks/board", "projects/{0}/tasks" })
            {
                await AssertSameAsMissingAsync(client, HttpMethod.Get, string.Format(path, W.A), string.Format(path, Missing));
            }

            await AssertSameAsMissingAsync(client, HttpMethod.Post, $"projects/{W.A}/tasks", $"projects/{Missing}/tasks", """{"title":"leak probe"}""");
        }

        [Fact]
        public async Task ProjectRoutes_Member_Gets200()
        {
            var client = W.Caller("mA").Client;
            foreach (var path in new[] { "projects/{0}", "projects/{0}/members", "projects/{0}/workload", "projects/{0}/tasks/board", "projects/{0}/tasks" })
            {
                var response = await client.GetAsync($"api/v1/{string.Format(path, W.A)}");
                Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
            }

            var created = await client.PostAsJsonAsync($"api/v1/projects/{W.A}/tasks", new { title = $"mA task {Guid.NewGuid():N}" });
            var body = await created.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(created.IsSuccessStatusCode && body!.Success, body?.ErrorCode);
            Assert.Equal(W.A, body.Result!.ProjectId);
        }

        [Fact]
        public async Task ProjectTaskList_IsOneProjectsTasks_AndTheBoardCardsCarryTheProjectId()
        {
            var list = await W.Caller("mA").Client.GetFromJsonAsync<PaginationResultRes<List<TaskSummaryRes>>>($"api/v1/projects/{W.A}/tasks", JsonOptions);
            Assert.True(list!.Success);
            Assert.Contains(list.Result!, t => t.Id == W.TaskInA);
            Assert.All(list.Result!, t => Assert.Equal(W.A, t.ProjectId));

            var board = await W.Caller("mA").Client.GetFromJsonAsync<ResultRes<BoardRes>>($"api/v1/projects/{W.A}/tasks/board", JsonOptions);
            var cards = board!.Result!.Columns.SelectMany(c => c.Items).ToList();
            Assert.Contains(cards, c => c.Id == W.TaskInA);
            Assert.All(cards, c => Assert.Equal(W.A, c.ProjectId));
        }

        // ---- tasks/{taskInA} and every tasks/{id}/... action ----

        public static IEnumerable<object[]> TaskRoutes() =>
        [
            ["GET", "tasks/{0}", null!],
            ["PUT", "tasks/{0}", $$"""{"title":"leak probe","version":"{{AnyVersion}}"}"""],
            ["DELETE", "tasks/{0}?version=" + AnyVersion, null!],
            ["PUT", "tasks/{0}/status", $$"""{"status":"Todo","version":"{{AnyVersion}}"}"""],
            ["PUT", "tasks/{0}/reopen", $$"""{"reason":"leak probe","version":"{{AnyVersion}}"}"""],
            ["PUT", "tasks/{0}/priority", $$"""{"priority":"High","version":"{{AnyVersion}}"}"""],
            ["PUT", "tasks/{0}/due-date", $$"""{"dueDate":null,"version":"{{AnyVersion}}"}"""],
            ["PUT", "tasks/{0}/assignee", $$"""{"assigneeId":null,"version":"{{AnyVersion}}"}"""],
            ["PUT", "tasks/{0}/take-review", $$"""{"version":"{{AnyVersion}}"}"""],
            ["PUT", "tasks/{0}/finish-review", $$"""{"version":"{{AnyVersion}}"}"""],
            ["PUT", "tasks/{0}/step-off-review", $$"""{"version":"{{AnyVersion}}","reason":"leak probe"}"""],
            ["GET", "tasks/{0}/history", null!],
            ["GET", "tasks/{0}/time-entries", null!],
            ["POST", "tasks/{0}/time-entries", """{"kind":"Work","minutes":30,"workedOn":"2026-12-01"}"""],
            ["GET", "tasks/{0}/time-summary", null!],
        ];

        [Theory]
        [MemberData(nameof(TaskRoutes))]
        public async Task TaskRoutes_NonMemberAdminAndRemoved_GetTheMissingIdResponse(string method, string path, string? json)
        {
            foreach (var who in new[] { "mB", "admin", "xA" })
            {
                await AssertSameAsMissingAsync(W.Caller(who).Client, new HttpMethod(method), string.Format(path, W.TaskInA), string.Format(path, Missing), json);
            }
        }

        [Fact]
        public async Task TaskRoutes_Member_Gets200_OnTheReads()
        {
            var client = W.Caller("mA").Client;
            foreach (var path in new[] { "tasks/{0}", "tasks/{0}/history", "tasks/{0}/time-entries", "tasks/{0}/time-summary" })
            {
                var response = await client.GetAsync($"api/v1/{string.Format(path, W.TaskInA)}");
                Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path}: {(int)response.StatusCode}");
            }
        }

        [Fact]
        public async Task HistoryOfASoftDeletedTaskInA_IsNotFoundForOutsiders_And200ForAMember()
        {
            foreach (var who in new[] { "mB", "admin", "xA" })
            {
                await AssertSameAsMissingAsync(W.Caller(who).Client, HttpMethod.Get, $"tasks/{W.DeletedTaskInA}/history", $"tasks/{Missing}/history");
            }

            var response = await W.Caller("mA").Client.GetAsync($"api/v1/tasks/{W.DeletedTaskInA}/history");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        // ---- time entries by id, including the cross-task IDOR ----

        [Fact]
        public async Task TimeEntryById_OutsidersGetNotFound_AndAnEntryOfAUnderTaskB_IsNotFoundForBsMember()
        {
            var put = $$"""{"minutes":30,"workedOn":"2026-12-01","version":"{{AnyVersion}}"}""";
            foreach (var who in new[] { "mB", "admin", "xA" })
            {
                var client = W.Caller(who).Client;
                await AssertSameAsMissingAsync(client, HttpMethod.Put, $"tasks/{W.TaskInA}/time-entries/{W.EntryInA}", $"tasks/{W.TaskInA}/time-entries/{Missing}", put);
                await AssertSameAsMissingAsync(client, HttpMethod.Delete, $"tasks/{W.TaskInA}/time-entries/{W.EntryInA}?version={AnyVersion}", $"tasks/{W.TaskInA}/time-entries/{Missing}?version={AnyVersion}");
            }

            // mB is a member of B: entryInA addressed under taskInB.
            var mB = W.Caller("mB").Client;
            await AssertSameAsMissingAsync(mB, HttpMethod.Put, $"tasks/{W.TaskInB}/time-entries/{W.EntryInA}", $"tasks/{W.TaskInB}/time-entries/{Missing}", put);
            await AssertSameAsMissingAsync(mB, HttpMethod.Delete, $"tasks/{W.TaskInB}/time-entries/{W.EntryInA}?version={AnyVersion}", $"tasks/{W.TaskInB}/time-entries/{Missing}?version={AnyVersion}");

            var entries = await W.Caller("mA").Client.GetFromJsonAsync<JsonElement>($"api/v1/tasks/{W.TaskInA}/time-entries", JsonOptions);
            Assert.True(entries.GetProperty("success").GetBoolean());
        }

        // ---- GET tasks (cross-project) ----

        [Fact]
        public async Task GetTasks_CrossProject_ShowsOnlyTheCallersProjects()
        {
            Assert.DoesNotContain(W.A, await TaskProjectIdsAsync("mB"));
            Assert.Contains(W.B, await TaskProjectIdsAsync("mB"));
            Assert.Empty(await TaskProjectIdsAsync("admin"));
            Assert.DoesNotContain(W.A, await TaskProjectIdsAsync("xA"));
            var mine = await TaskProjectIdsAsync("mA");
            Assert.NotEmpty(mine);
            Assert.All(mine, id => Assert.Equal(W.A, id));
        }

        // ---- notifications ----

        [Fact]
        public async Task Notifications_ListAndUnreadCount_ShowOnlyRowsOfTheCallersProjects()
        {
            foreach (var who in new[] { "mB", "admin", "xA" })
            {
                var all = await NotificationsAsync(who, string.Empty);
                Assert.DoesNotContain(all.Result!, n => n.TaskId == W.TaskInA);
                var unread = await NotificationsAsync(who, "?isRead=false");
                Assert.DoesNotContain(unread.Result!, n => n.TaskId == W.TaskInA);
                Assert.Equal(unread.Result!.Count, unread.Pagination!.TotalItems);
            }

            Assert.Empty((await NotificationsAsync("admin", string.Empty)).Result!);

            var member = await NotificationsAsync("mA", "?isRead=false");
            var row = Assert.Single(member.Result!, n => n.TaskId == W.TaskInA);
            Assert.Equal((W.A, W.AName), (row.ProjectId, row.ProjectName));
        }

        [Fact]
        public async Task Notifications_MarkReadOfARowInA_IsNotFoundForItsHiddenRecipients_AndReadAllSkipsIt()
        {
            foreach (var who in new[] { "mB", "admin", "xA" })
            {
                await AssertSameAsMissingAsync(W.Caller(who).Client, HttpMethod.Put, $"notifications/{W.NotificationInA[who]}/read", $"notifications/{Missing}/read");
            }

            var readAll = await W.Caller("xA").Client.PutAsJsonAsync("api/v1/notifications/read-all", new { });
            Assert.True(readAll.IsSuccessStatusCode);
            await using (var context = _dbFixture.CreateContext())
            {
                Assert.False(await context.Set<TaskNotification>().Where(n => n.Id == W.NotificationInA["xA"]).Select(n => n.IsRead).SingleAsync());
            }

            var ok = await W.Caller("mA").Client.PutAsync($"api/v1/notifications/{W.NotificationInA["mA"]}/read", null);
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }

        // ---- reports ----

        public static IEnumerable<object[]> ReportRoutes() =>
        [
            ["reports/scorecard?from=2026-11-01&to=2026-11-30&userId={1}"],
            ["reports/team?from=2026-11-01&to=2026-11-30"],
            ["reports/tasks?from=2026-11-01&to=2026-11-30&metric=Done&userId={1}"],
            ["reports/export?from=2026-11-01&to=2026-11-30&dataset=Buckets&userId={1}"],
        ];

        [Theory]
        [MemberData(nameof(ReportRoutes))]
        public async Task ProjectReports_WithAnAMembersUserId_AreNotFoundForOutsiders(string route)
        {
            foreach (var who in new[] { "mB", "admin", "xA" })
            {
                await AssertSameAsMissingAsync(
                    W.Caller(who).Client,
                    HttpMethod.Get,
                    $"projects/{W.A}/" + string.Format(route, W.A, W.Caller("mA").UserId),
                    $"projects/{Missing}/" + string.Format(route, W.A, W.Caller("mA").UserId));
            }
        }

        // §9 says "self only (403 for others)". The team report and export are
        // 403 Project.Access.Forbidden for a project Member; another member's
        // scorecard keeps F09's own 400 Report.GetScorecard.SelfOnly (§9 PR2
        // "must not change existing error-code strings and HTTP statuses").
        [Fact]
        public async Task ProjectReports_Member_SeesOnlyThemself()
        {
            var mA = W.Caller("mA");
            var own = await mA.Client.GetAsync($"api/v1/projects/{W.A}/reports/scorecard?from=2026-11-01&to=2026-11-30&userId={mA.UserId}");
            Assert.Equal(HttpStatusCode.OK, own.StatusCode);

            var other = await mA.Client.GetAsync($"api/v1/projects/{W.A}/reports/scorecard?from=2026-11-01&to=2026-11-30&userId={W.Caller("MA").UserId}");
            Assert.Equal(HttpStatusCode.BadRequest, other.StatusCode);
            Assert.Equal(ReportControllerMS.GetScorecard.SelfOnly, (await other.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions))!.ErrorCode);

            var team = await mA.Client.GetAsync($"api/v1/projects/{W.A}/reports/team?from=2026-11-01&to=2026-11-30");
            Assert.Equal(HttpStatusCode.Forbidden, team.StatusCode);
            Assert.Equal(ProjectControllerMS.Access.Forbidden, (await team.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions))!.ErrorCode);
        }

        [Fact]
        public async Task ProjectBReport_ForAnAMembersUserId_AsBsManager_IsUserNotFound()
        {
            var response = await W.Caller("MB").Client.GetAsync($"api/v1/projects/{W.B}/reports/scorecard?from=2026-11-01&to=2026-11-30&userId={W.Caller("mA").UserId}");
            var body = await response.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(ReportControllerMS.GetScorecard.UserNotFound, body!.ErrorCode);
        }

        // ---- assignee from another project ----

        [Fact]
        public async Task Assign_ABMember_ToATaskInA_AsAsManager_IsAssigneeNotFound()
        {
            var response = await W.Caller("MA").Client.PutAsJsonAsync($"api/v1/tasks/{W.TaskInA}/assignee", new { assigneeId = W.Caller("mB").UserId, version = W.TaskInAVersion });
            var body = await response.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(TaskControllerMS.Assign.AssigneeNotFound, body!.ErrorCode);
        }

        // ---- avatar (R4) ----

        [Fact]
        public async Task Avatar_OfAnAMember_IsTheMissingUserResponse_ForSomeoneSharingNoProject()
        {
            var mA = W.Caller("mA").UserId;
            foreach (var who in new[] { "mB", "xA" })
            {
                await AssertSameAsMissingAsync(W.Caller(who).Client, HttpMethod.Get, $"users/{mA}/avatar", $"users/{Missing}/avatar");
            }
        }

        // The 200 side needs MinIO, which this environment does not have, so
        // the visibility decision is checked at the service seam: the object
        // key is handed out to the user, to someone sharing a project and to a
        // ManageUsers holder, and to nobody else.
        [Fact]
        public async Task Avatar_VisibilityRule_SelfSharedProjectAndManageUsersOnly()
        {
            var mA = W.Caller("mA").UserId;
            await using (var context = _dbFixture.CreateContext())
            {
                var user = await context.Set<User>().SingleAsync(u => u.Id == mA);
                user.AvatarObjectKey = $"avatars/{mA}/leak-matrix.png";
                await context.SaveChangesAsync();
            }

            Assert.Equal(string.Empty, await AvatarCodeAsync(mA, mA, false));
            Assert.Equal(string.Empty, await AvatarCodeAsync(mA, W.Caller("MA").UserId, false));
            Assert.Equal(string.Empty, await AvatarCodeAsync(mA, W.Caller("admin").UserId, true));
            Assert.Equal(UserControllerMS.Avatar.NotFound, await AvatarCodeAsync(mA, W.Caller("mB").UserId, false));
            Assert.Equal(UserControllerMS.Avatar.NotFound, await AvatarCodeAsync(mA, W.Caller("xA").UserId, false));
            Assert.Equal(UserControllerMS.Avatar.NotFound, await AvatarCodeAsync(Missing, W.Caller("mB").UserId, false));
        }

        // ---- presence ----

        [Theory]
        [MemberData(nameof(NonMembers))]
        public async Task Presence_JoinOfAsBoardAndTask_IsNotFound_LikeAMissingId(string who)
        {
            await using var connection = await ConnectAsync(W.Caller(who).Token);

            foreach (var scope in new[] { $"board:{W.A}", $"task:{W.TaskInA}", $"board:{Missing}", $"task:{Missing}" })
            {
                var ex = await Assert.ThrowsAsync<Microsoft.AspNetCore.SignalR.HubException>(() => connection.InvokeAsync<List<JsonElement>>("Join", scope));
                Assert.Contains(PresenceHubMS.Join.NotFound, ex.Message);
            }
        }

        [Fact]
        public async Task Presence_Member_JoinsAsBoardAndTask()
        {
            await using var connection = await ConnectAsync(W.Caller("mA").Token);

            var board = await connection.InvokeAsync<List<JsonElement>>("Join", $"board:{W.A}");
            var task = await connection.InvokeAsync<List<JsonElement>>("Join", $"task:{W.TaskInA}");

            Assert.Contains(board, v => v.GetProperty("userId").GetInt64() == W.Caller("mA").UserId);
            Assert.Contains(task, v => v.GetProperty("userId").GetInt64() == W.Caller("mA").UserId);
        }

        // AC16: removal aborts the open connection; afterwards Join on A's
        // scopes fails.
        [Fact]
        public async Task Presence_RemovalAbortsTheConnection_AndJoinOnAsScopesFailsAfterwards()
        {
            var zA = await CreateCallerAsync("Member", joinDefault: false);
            await AddMemberAsync(W.Caller("MA").Client, W.A, zA.UserId);

            var connection = await ConnectAsync(zA.Token);
            var closed = new TaskCompletionSource();
            connection.Closed += _ =>
            {
                closed.TrySetResult();
                return Task.CompletedTask;
            };
            await connection.InvokeAsync<List<JsonElement>>("Join", $"board:{W.A}");

            await RemoveMemberAsync(W.Caller("MA").Client, W.A, zA.UserId);

            Assert.True(await Task.WhenAny(closed.Task, Task.Delay(TimeSpan.FromSeconds(10))) == closed.Task, "the removed user's connection was not aborted");
            await connection.DisposeAsync();

            await using var again = await ConnectAsync(zA.Token);
            foreach (var scope in new[] { $"board:{W.A}", $"task:{W.TaskInA}" })
            {
                var ex = await Assert.ThrowsAsync<Microsoft.AspNetCore.SignalR.HubException>(() => again.InvokeAsync<List<JsonElement>>("Join", scope));
                Assert.Contains(PresenceHubMS.Join.NotFound, ex.Message);
            }
        }

        // Q13: the old "board" room is an alias of board:1. Both names share
        // one roster, and each client hears PresenceChanged under the name it
        // joined with. A user outside Default cannot join either name.
        [Fact]
        public async Task Presence_LegacyBoardRoom_IsAnAliasOfDefaultsBoard_WithDefaultsMembershipCheck()
        {
            var oldClient = await CreateCallerAsync("Member", joinDefault: true);
            var newClient = await CreateCallerAsync("Member", joinDefault: true);

            await using var oldConnection = await ConnectAsync(oldClient.Token);
            var heard = new TaskCompletionSource<(string Scope, List<JsonElement> Viewers)>();
            oldConnection.On<JsonElement>("PresenceChanged", payload =>
            {
                var viewers = payload.GetProperty("viewers").EnumerateArray().ToList();
                if (viewers.Any(v => v.GetProperty("userId").GetInt64() == newClient.UserId))
                {
                    heard.TrySetResult((payload.GetProperty("scope").GetString()!, viewers));
                }
            });
            await oldConnection.InvokeAsync<List<JsonElement>>("Join", "board");

            await using var newConnection = await ConnectAsync(newClient.Token);
            var roster = await newConnection.InvokeAsync<List<JsonElement>>("Join", $"board:{ProjectConstants.DefaultProjectId}");

            Assert.Contains(roster, v => v.GetProperty("userId").GetInt64() == oldClient.UserId);
            Assert.True(await Task.WhenAny(heard.Task, Task.Delay(TimeSpan.FromSeconds(10))) == heard.Task, "the board client did not hear the board:1 join");
            Assert.Equal("board", heard.Task.Result.Scope);

            await using var outsider = await ConnectAsync(W.Caller("n0").Token);
            foreach (var scope in new[] { "board", $"board:{ProjectConstants.DefaultProjectId}" })
            {
                var ex = await Assert.ThrowsAsync<Microsoft.AspNetCore.SignalR.HubException>(() => outsider.InvokeAsync<List<JsonElement>>("Join", scope));
                Assert.Contains(PresenceHubMS.Join.NotFound, ex.Message);
            }
        }

        // ---- compat routes (AC20) ----

        public static IEnumerable<object[]> CompatRoutes() =>
        [
            ["GET", "tasks/board", $"projects/{Missing}/tasks/board", null!],
            ["POST", "tasks", $"projects/{Missing}/tasks", """{"title":"compat probe"}"""],
            ["GET", "users", $"projects/{Missing}/workload", null!],
            ["GET", "users/workload", $"projects/{Missing}/workload", null!],
            ["GET", "reports/scorecard?from=2026-11-01&to=2026-11-30", $"projects/{Missing}/reports/scorecard?from=2026-11-01&to=2026-11-30", null!],
            ["GET", "reports/team?from=2026-11-01&to=2026-11-30", $"projects/{Missing}/reports/team?from=2026-11-01&to=2026-11-30", null!],
            ["GET", "reports/tasks?from=2026-11-01&to=2026-11-30&metric=Done", $"projects/{Missing}/reports/tasks?from=2026-11-01&to=2026-11-30&metric=Done", null!],
            ["GET", "reports/export?from=2026-11-01&to=2026-11-30&dataset=Buckets", $"projects/{Missing}/reports/export?from=2026-11-01&to=2026-11-30&dataset=Buckets", null!],
        ];

        // A user outside Default (never in it, or removed from it) gets, on
        // each compat route, exactly what the project route answers for a
        // missing project; a Default member (the old client) gets 200.
        [Theory]
        [MemberData(nameof(CompatRoutes))]
        public async Task CompatRoutes_OutsideDefault_GetTheMissingProjectResponse_AndADefaultMemberGets200(string method, string compat, string missing, string? json)
        {
            foreach (var who in new[] { "n0", "xD" })
            {
                await AssertSameAsMissingAsync(W.Caller(who).Client, new HttpMethod(method), compat, missing, json);
            }

            var response = await SendAsync(W.Caller("dM").Client, new HttpMethod(method), compat, method == "POST" ? """{"title":"compat ok"}""" : null);
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{compat}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        }

        [Fact]
        public async Task CompatCreate_WithAnAssigneeOutsideDefault_IsAssigneeNotFound()
        {
            var response = await W.Caller("dM").Client.PostAsJsonAsync("api/v1/tasks", new { title = "compat outsider", assigneeId = W.Caller("mB").UserId });
            var body = await response.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(TaskControllerMS.Create.AssigneeNotFound, body!.ErrorCode);
        }

        // ---- AC19: overdue job ----

        [Fact]
        public async Task OverdueScan_AsSystem_FlagsInEveryProject_AndAScopeWithoutIsSystemSeesNoTasks()
        {
            var today = new DateOnly(2031, 1, 10);
            var inA = await InsertTaskAsync(W.A, dueDate: today.AddDays(-3));
            var inB = await InsertTaskAsync(W.B, dueDate: today.AddDays(-3));

            using (var scope = _factory.Services.CreateScope())
            {
                // No request, no RunAsSystem: the filter fails closed.
                var tasks = await scope.ServiceProvider.GetRequiredService<TaskFlow.Repositories.UoW.IUnitOfWork>().GetRepository<TaskItem>().QueryAll();
                Assert.Equal(0, await tasks.CountAsync());

                var result = await scope.ServiceProvider.GetRequiredService<ITaskOverdueScanService>().Run(today, CancellationToken.None);
                Assert.Equal(0, result.Flagged);
            }

            Assert.False(await IsOverdueAsync(inA));
            Assert.False(await IsOverdueAsync(inB));

            using (var scope = _factory.Services.CreateScope())
            {
                scope.ServiceProvider.GetRequiredService<IDataScopeOverride>().RunAsSystem();
                await scope.ServiceProvider.GetRequiredService<ITaskOverdueScanService>().Run(today, CancellationToken.None);
            }

            Assert.True(await IsOverdueAsync(inA));
            Assert.True(await IsOverdueAsync(inB));
        }

        // Control: the comparison is not vacuous - a member's view of a task
        // they can see does differ from the missing-id response.
        [Fact]
        public async Task Control_TheByteComparison_DetectsAVisibleTask()
        {
            await Assert.ThrowsAnyAsync<Xunit.Sdk.XunitException>(() =>
                AssertSameAsMissingAsync(W.Caller("mA").Client, HttpMethod.Get, $"tasks/{W.TaskInA}", $"tasks/{Missing}"));
        }

        // ---- Helpers ----

        private async Task AssertSameAsMissingAsync(HttpClient client, HttpMethod method, string path, string missingPath, string? json = null)
        {
            var actual = await SendAsync(client, method, path, json);
            var expected = await SendAsync(client, method, missingPath, json);
            var actualBody = await actual.Content.ReadAsByteArrayAsync();
            var expectedBody = await expected.Content.ReadAsByteArrayAsync();

            Assert.True(expected.StatusCode == HttpStatusCode.BadRequest, $"{method} {missingPath}: the missing-id response is {(int)expected.StatusCode}, expected 400");
            Assert.Contains("NotFound", Encoding.UTF8.GetString(expectedBody));
            Assert.True(
                actual.StatusCode == expected.StatusCode
                && actual.Content.Headers.ContentType?.ToString() == expected.Content.Headers.ContentType?.ToString()
                && actualBody.SequenceEqual(expectedBody),
                $"{method} {path}: {(int)actual.StatusCode} {Encoding.UTF8.GetString(actualBody)} differs from {missingPath}: {(int)expected.StatusCode} {Encoding.UTF8.GetString(expectedBody)}");
        }

        private static Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, string? json)
        {
            var request = new HttpRequestMessage(method, $"api/v1/{path}");
            if (json != null)
            {
                request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            }

            return client.SendAsync(request);
        }

        private static async Task<List<long>> ProjectIdsAsync(Caller caller)
        {
            var body = await caller.Client.GetFromJsonAsync<ResultRes<List<ProjectListItemRes>>>("api/v1/projects", JsonOptions);
            Assert.True(body!.Success, body.ErrorCode);
            return [.. body.Result!.Select(p => p.Id)];
        }

        private async Task<List<long>> TaskProjectIdsAsync(string who)
        {
            var body = await W.Caller(who).Client.GetFromJsonAsync<PaginationResultRes<List<TaskSummaryRes>>>("api/v1/tasks?length=100", JsonOptions);
            Assert.True(body!.Success, body.ErrorCode);
            return [.. body.Result!.Select(t => t.ProjectId)];
        }

        private async Task<PaginationResultRes<List<NotificationRes>>> NotificationsAsync(string who, string query)
        {
            var body = await W.Caller(who).Client.GetFromJsonAsync<PaginationResultRes<List<NotificationRes>>>($"api/v1/notifications{query}", JsonOptions);
            Assert.True(body!.Success, body.ErrorCode);
            return body;
        }

        private async Task<string> AvatarCodeAsync(long userId, long callerId, bool managesUsers)
        {
            using var scope = _factory.Services.CreateScope();
            scope.ServiceProvider.GetRequiredService<IDataScopeOverride>().RunAsUser(callerId);
            var (code, _) = await scope.ServiceProvider.GetRequiredService<IUserService>().GetAvatarObjectKey(userId, callerId, managesUsers);
            return code;
        }

        private async Task<HubConnection> ConnectAsync(string token)
        {
            var server = _factory.Server;
            var connection = new HubConnectionBuilder()
                .WithUrl("http://localhost/hubs/presence", options =>
                {
                    options.HttpMessageHandlerFactory = _ => server.CreateHandler();
                    options.Transports = HttpTransportType.LongPolling;
                    options.AccessTokenProvider = () => Task.FromResult<string?>(token);
                })
                .Build();
            await connection.StartAsync();
            return connection;
        }

        private async Task<bool> IsOverdueAsync(long taskId)
        {
            await using var context = _dbFixture.CreateContext();
            return await context.Set<TaskItem>().Where(t => t.Id == taskId).Select(t => t.IsOverdue).SingleAsync();
        }

        private async Task<long> InsertTaskAsync(long projectId, DateOnly? dueDate = null, bool isDeleted = false)
        {
            await using var context = _dbFixture.CreateContext();
            var task = new TaskItem
            {
                ProjectId = projectId,
                Title = $"leak-{Guid.NewGuid():N}",
                Status = TaskWorkflowStatus.Todo,
                Priority = TaskPriority.Normal,
                DueDate = dueDate,
                IsDeleted = isDeleted,
                Version = Guid.NewGuid(),
            };
            context.Add(task);
            await context.SaveChangesAsync();
            return task.Id;
        }

        private static async Task<ProjectRes> CreateProjectAsync(HttpClient client, string name)
        {
            var response = await client.PostAsJsonAsync("api/v1/projects", new { name });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<ProjectRes>>(JsonOptions);
            Assert.True(body!.Success, body.ErrorCode);
            return body.Result!;
        }

        private static async Task<Guid> ProjectVersionAsync(HttpClient managerClient, long projectId)
        {
            var body = await managerClient.GetFromJsonAsync<ResultRes<ProjectRes>>($"api/v1/projects/{projectId}", JsonOptions);
            Assert.True(body!.Success, body.ErrorCode);
            return body.Result!.Version;
        }

        private static async Task AddMemberAsync(HttpClient managerClient, long projectId, long userId)
        {
            var version = await ProjectVersionAsync(managerClient, projectId);
            var response = await managerClient.PostAsJsonAsync($"api/v1/projects/{projectId}/members", new { userId, role = "Member", version });
            var body = await response.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions);
            Assert.True(body!.Success, body.ErrorCode);
        }

        private static async Task RemoveMemberAsync(HttpClient managerClient, long projectId, long userId)
        {
            var version = await ProjectVersionAsync(managerClient, projectId);
            var response = await managerClient.DeleteAsync($"api/v1/projects/{projectId}/members/{userId}?version={version}");
            var body = await response.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions);
            Assert.True(body!.Success, body.ErrorCode);
        }

        private async Task<World> BuildWorldAsync()
        {
            var callers = new Dictionary<string, Caller>
            {
                ["MA"] = await CreateCallerAsync("Manager", joinDefault: false),
                ["mA"] = await CreateCallerAsync("Member", joinDefault: false),
                ["MB"] = await CreateCallerAsync("Manager", joinDefault: false),
                ["mB"] = await CreateCallerAsync("Member", joinDefault: false),
                ["admin"] = await CreateCallerAsync("Admin", joinDefault: false),
                ["xA"] = await CreateCallerAsync("Member", joinDefault: false),
                ["n0"] = await CreateCallerAsync("Member", joinDefault: false),
                ["dM"] = await CreateCallerAsync("Manager", joinDefault: true),
                ["xD"] = await CreateCallerAsync("Member", joinDefault: true),
            };

            var aName = $"Leak A {Guid.NewGuid():N}"[..20];
            var a = await CreateProjectAsync(callers["MA"].Client, aName);
            var b = await CreateProjectAsync(callers["MB"].Client, $"Leak B {Guid.NewGuid():N}"[..20]);
            await AddMemberAsync(callers["MA"].Client, a.Id, callers["mA"].UserId);
            await AddMemberAsync(callers["MA"].Client, a.Id, callers["xA"].UserId);
            await AddMemberAsync(callers["MB"].Client, b.Id, callers["mB"].UserId);

            var created = await callers["MA"].Client.PostAsJsonAsync($"api/v1/projects/{a.Id}/tasks", new { title = $"leak task in A {Guid.NewGuid():N}" });
            var taskInA = (await created.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions))!.Result!;
            var createdB = await callers["MB"].Client.PostAsJsonAsync($"api/v1/projects/{b.Id}/tasks", new { title = $"leak task in B {Guid.NewGuid():N}" });
            var taskInB = (await createdB.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions))!.Result!;
            var toDelete = await callers["MA"].Client.PostAsJsonAsync($"api/v1/projects/{a.Id}/tasks", new { title = $"leak deleted in A {Guid.NewGuid():N}" });
            var deleted = (await toDelete.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions))!.Result!;
            var deleteResponse = await callers["MA"].Client.DeleteAsync($"api/v1/tasks/{deleted.Id}?version={deleted.Version}");
            Assert.True(deleteResponse.IsSuccessStatusCode);

            long entryInA;
            var notificationInA = new Dictionary<string, long>();
            await using (var context = _dbFixture.CreateContext())
            {
                var entry = new TimeEntry
                {
                    TaskId = taskInA.Id,
                    UserId = callers["mA"].UserId,
                    Kind = TimeEntryKind.Work,
                    Minutes = 30,
                    WorkedOn = new DateOnly(2026, 12, 1),
                    Note = string.Empty,
                    Version = Guid.NewGuid(),
                };
                context.Add(entry);
                foreach (var who in new[] { "mA", "mB", "admin", "xA" })
                {
                    var row = new TaskNotification { RecipientUserId = callers[who].UserId, TaskId = taskInA.Id, Event = TaskNotificationEvent.ReturnedForRework };
                    context.Add(row);
                    await context.SaveChangesAsync();
                    notificationInA[who] = row.Id;
                }

                await context.SaveChangesAsync();
                entryInA = entry.Id;
            }

            // xA and xD leave through the real removal route (R11).
            await RemoveMemberAsync(callers["MA"].Client, a.Id, callers["xA"].UserId);
            await RemoveMemberAsync(callers["dM"].Client, ProjectConstants.DefaultProjectId, callers["xD"].UserId);

            return new World(callers, a.Id, aName, b.Id, taskInA.Id, taskInA.Version, taskInB.Id, deleted.Id, entryInA, notificationInA);
        }

        private async Task<Caller> CreateCallerAsync(string role, bool joinDefault)
        {
            var userName = $"f12leak-{Guid.NewGuid():N}";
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
                if (joinDefault)
                {
                    await TestProjects.JoinDefaultAsync(context, userId, roleEntity);
                }

                await context.SaveChangesAsync();
            }

            var client = _factory.CreateClient();
            var login = await client.PostAsJsonAsync("api/v1/auth/login", new { deviceGuid = Guid.NewGuid(), username = userName, password = TestPassword });
            var loginBody = await login.Content.ReadFromJsonAsync<ResultRes<LoginRes>>();
            Assert.True(login.IsSuccessStatusCode, loginBody?.Error);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", loginBody!.Result!.Token);
            return new Caller(client, userId, loginBody.Result.Token!);
        }

        public sealed record Caller(HttpClient Client, long UserId, string Token);

        public sealed record World(
            Dictionary<string, Caller> Callers,
            long A,
            string AName,
            long B,
            long TaskInA,
            Guid TaskInAVersion,
            long TaskInB,
            long DeletedTaskInA,
            long EntryInA,
            Dictionary<string, long> NotificationInA)
        {
            public Caller Caller(string who) => Callers[who];
        }

        // One world per class run (built by the first test), shared read-only
        // by the rest. Every test that writes uses its own rows.
        public sealed class WorldHolder
        {
            public SemaphoreSlim Gate { get; } = new(1, 1);

            public World? World { get; set; }
        }
    }
}
