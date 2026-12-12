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
using TaskFlow.Api.Models.Responses.Projects;
using TaskFlow.Api.Models.Responses.Tasks;
using TaskFlow.Api.Models.Responses.Users;
using TaskFlow.Common.Constants;
using TaskFlow.Common.Constants.Messages;
using TaskFlow.Common.Enums;
using TaskFlow.DataAccess.Entities;
using TaskFlow.Tests.Fixtures;

namespace TaskFlow.Tests.Http
{
    // f12 PR2 Gate D2: projects and membership (spec §3, R5-R12, §4.5) and
    // AC8, AC10, AC11, AC12, AC14, AC15, AC17, AC18. The full leak matrix is
    // D3; here every new route already proves that a non-member and Admin get
    // a body byte-identical to a missing project id's.
    //
    // Task routes under projects/{id} are D3, so tasks in a project other
    // than Default are inserted directly; tasks in Default go through the
    // existing (compat) routes where a route is under test.
    [Collection(DatabaseCollection.Name)]
    public class ProjectsControllerTests : IClassFixture<TestWebApplicationFactory>, IAsyncLifetime
    {
        private const string TestPassword = "F12Pr2ProjectTest@12345";
        private const long MissingProjectId = 999_999;

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() },
        };

        private readonly TestWebApplicationFactory _factory;
        private readonly DatabaseFixture _dbFixture;

        public ProjectsControllerTests(TestWebApplicationFactory factory, DatabaseFixture dbFixture)
        {
            _factory = factory;
            _dbFixture = dbFixture;
        }

        public Task InitializeAsync()
        {
            return _dbFixture.ResetTablesAsync("TimeEntries", "TaskNotifications", "TaskHistories", "Tasks");
        }

        public Task DisposeAsync() => Task.CompletedTask;

        // ---- AC8: create ----

        [Fact]
        public async Task Create_ByASystemManager_MakesThemItsManager_AndWritesTheCreatedRow_InOneCommit()
        {
            var manager = await CreateUserAsync("Manager");
            var name = $"Alpha {Guid.NewGuid():N}"[..30];

            var response = await manager.Client.PostAsJsonAsync("api/v1/projects", new { name = $"  {name}  ", description = "First project" });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<ProjectRes>>(JsonOptions);

            Assert.True(response.IsSuccessStatusCode && body!.Success, body?.ErrorCode);
            var project = body.Result!;
            Assert.Equal(name, project.Name);
            Assert.Equal("First project", project.Description);
            Assert.Equal(ProjectRole.Manager, project.MyRole);
            Assert.Equal(ProjectRolePolicies.Manager, project.MyPermissions);
            Assert.Equal(1, project.MemberCount);

            await using var context = _dbFixture.CreateContext();
            var member = await context.Set<ProjectMember>().SingleAsync(m => m.ProjectId == project.Id);
            Assert.Equal((manager.UserId, ProjectRole.Manager), (member.UserId, member.Role));
            var history = await context.Set<ProjectHistory>().SingleAsync(h => h.ProjectId == project.Id);
            Assert.Equal(ProjectHistoryEvent.Created, history.Event);
            Assert.Equal(manager.UserId, history.ActorUserId);
            Assert.Equal(name, history.ToValue);
        }

        [Theory]
        [InlineData("Member")]
        [InlineData("Admin")]
        public async Task Create_WithoutCreateProjects_Gets403_AndNothingIsCreated(string role)
        {
            var caller = await CreateUserAsync(role);
            var before = await CountProjectsAsync();

            var response = await caller.Client.PostAsJsonAsync("api/v1/projects", new { name = "Not allowed" });

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal(before, await CountProjectsAsync());
        }

        [Fact]
        public async Task Create_WithAWhitespaceOnlyName_IsAModelError()
        {
            var manager = await CreateUserAsync("Manager");
            var before = await CountProjectsAsync();

            var response = await manager.Client.PostAsJsonAsync("api/v1/projects", new { name = "    " });

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(before, await CountProjectsAsync());
        }

        // ---- List / get ----

        [Fact]
        public async Task GetList_ShowsOnlyMyProjects_ByName_WithMyRoleAndCounts_AndAdminSeesNone()
        {
            var manager = await CreateUserAsync("Manager", joinDefault: false);
            var member = await CreateUserAsync("Member", joinDefault: false);
            var outsider = await CreateUserAsync("Manager", joinDefault: false);
            var admin = await CreateUserAsync("Admin");

            var zulu = await CreateProjectAsync(manager.Client, "Zulu");
            var alpha = await CreateProjectAsync(manager.Client, "Alpha");
            await CreateProjectAsync(outsider.Client, "Hidden");
            await AddMemberDirectAsync(alpha.Id, member.UserId, ProjectRole.Member);
            await InsertTaskAsync(alpha.Id, TaskWorkflowStatus.Todo);
            await InsertTaskAsync(alpha.Id, TaskWorkflowStatus.Done);

            var managerList = await GetListAsync(manager.Client);
            Assert.Equal([alpha.Id, zulu.Id], managerList.Select(p => p.Id));
            Assert.Equal((ProjectRole.Manager, 2, 1), (managerList[0].MyRole, managerList[0].MemberCount, managerList[0].OpenTaskCount));

            var memberList = await GetListAsync(member.Client);
            Assert.Equal([(alpha.Id, ProjectRole.Member)], memberList.Select(p => (p.Id, p.MyRole)));

            Assert.Empty(await GetListAsync(admin.Client));
        }

        [Fact]
        public async Task Get_AsAMember_ReturnsMyRoleAndMyPermissions()
        {
            var manager = await CreateUserAsync("Manager");
            var member = await CreateUserAsync("Member");
            var project = await CreateProjectAsync(manager.Client, "Get me");
            await AddMemberDirectAsync(project.Id, member.UserId, ProjectRole.Member);

            var response = await member.Client.GetAsync($"api/v1/projects/{project.Id}");
            var body = await response.Content.ReadFromJsonAsync<ResultRes<ProjectRes>>(JsonOptions);

            Assert.True(body!.Success, body.ErrorCode);
            Assert.Equal(ProjectRole.Member, body.Result!.MyRole);
            Assert.Equal(ProjectRolePolicies.Member, body.Result.MyPermissions);
            Assert.Equal(2, body.Result.MemberCount);
        }

        // ---- R14 on every new route: non-member and Admin == missing id ----

        [Theory]
        [InlineData("GET", "api/v1/projects/{id}", null, ProjectControllerMS.Get.NotFound)]
        [InlineData("PUT", "api/v1/projects/{id}", """{"name":"Probe","version":"{version}"}""", ProjectControllerMS.Update.NotFound)]
        [InlineData("GET", "api/v1/projects/{id}/members", null, ProjectControllerMS.Members.NotFound)]
        [InlineData("GET", "api/v1/projects/{id}/member-candidates?keyword=ab", null, ProjectControllerMS.Members.NotFound)]
        [InlineData("POST", "api/v1/projects/{id}/members", """{"userId":{target},"role":"Member","version":"{version}"}""", ProjectControllerMS.Members.NotFound)]
        [InlineData("PUT", "api/v1/projects/{id}/members/{target}/role", """{"role":"Manager","version":"{version}"}""", ProjectControllerMS.Members.NotFound)]
        [InlineData("DELETE", "api/v1/projects/{id}/members/{target}?version={version}", null, ProjectControllerMS.Members.NotFound)]
        public async Task NonMemberAndAdmin_GetTheMissingIdResponse_ByteForByte(string method, string urlTemplate, string? jsonTemplate, string expectedCode)
        {
            var manager = await CreateUserAsync("Manager");
            var target = await CreateUserAsync("Member");
            var outsider = await CreateUserAsync("Manager");
            var admin = await CreateUserAsync("Admin");
            var project = await CreateProjectAsync(manager.Client, "Secret");
            await AddMemberDirectAsync(project.Id, target.UserId, ProjectRole.Member);

            HttpRequestMessage Build(long projectId)
            {
                string Fill(string s) => s.Replace("{id}", projectId.ToString()).Replace("{version}", project.Version.ToString()).Replace("{target}", target.UserId.ToString());
                return new HttpRequestMessage(new HttpMethod(method), Fill(urlTemplate))
                {
                    Content = jsonTemplate == null ? null : new StringContent(Fill(jsonTemplate), Encoding.UTF8, "application/json"),
                };
            }

            var missing = await outsider.Client.SendAsync(Build(MissingProjectId));
            var missingBody = await missing.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
            Assert.Equal(expectedCode, JsonSerializer.Deserialize<ExecutionRes>(missingBody, JsonOptions)!.ErrorCode);

            foreach (var caller in new[] { outsider.Client, admin.Client })
            {
                var existing = await caller.SendAsync(Build(project.Id));
                Assert.Equal(missing.StatusCode, existing.StatusCode);
                Assert.Equal(missingBody, await existing.Content.ReadAsStringAsync());
            }

            var adminMissing = await admin.Client.SendAsync(Build(MissingProjectId));
            Assert.Equal(missingBody, await adminMissing.Content.ReadAsStringAsync());

            await using var context = _dbFixture.CreateContext();
            Assert.Equal(project.Version, await ProjectVersionAsync(project.Id));
            Assert.True(await context.Set<ProjectMember>().AnyAsync(m => m.ProjectId == project.Id && m.UserId == target.UserId && m.Role == ProjectRole.Member));
        }

        // ---- Rename ----

        [Fact]
        public async Task Update_ByAManager_Renames_BumpsTheVersion_AndWritesRenamed()
        {
            var manager = await CreateUserAsync("Manager");
            var project = await CreateProjectAsync(manager.Client, "Old name");

            var response = await manager.Client.PutAsJsonAsync($"api/v1/projects/{project.Id}", new { name = "New name", description = "d", version = project.Version });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<ProjectRes>>(JsonOptions);

            Assert.True(body!.Success, body.ErrorCode);
            Assert.Equal(("New name", "d"), (body.Result!.Name, body.Result.Description));
            Assert.NotEqual(project.Version, body.Result.Version);

            await using var context = _dbFixture.CreateContext();
            var renamed = await context.Set<ProjectHistory>().SingleAsync(h => h.ProjectId == project.Id && h.Event == ProjectHistoryEvent.Renamed);
            Assert.Equal(("Old name", "New name", (long?)manager.UserId), (renamed.FromValue, renamed.ToValue, renamed.ActorUserId));

            var stale = await manager.Client.PutAsJsonAsync($"api/v1/projects/{project.Id}", new { name = "Again", version = project.Version });
            Assert.Equal(ProjectControllerMS.Update.Conflict, (await stale.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions))!.ErrorCode);
        }

        [Fact]
        public async Task Update_ByAProjectMember_Gets403_AndNothingChanges()
        {
            var manager = await CreateUserAsync("Manager");
            var member = await CreateUserAsync("Member");
            var project = await CreateProjectAsync(manager.Client, "Keep");
            await AddMemberDirectAsync(project.Id, member.UserId, ProjectRole.Member);

            var response = await member.Client.PutAsJsonAsync($"api/v1/projects/{project.Id}", new { name = "Hijack", version = project.Version });

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal(ProjectControllerMS.Access.Forbidden, (await response.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions))!.ErrorCode);
            Assert.Equal(project.Version, await ProjectVersionAsync(project.Id));
        }

        // ---- Add member, AC10 ----

        [Fact]
        public async Task AddMember_ByAManager_AddsTheRow_WritesMemberAdded_AndBumpsTheVersion()
        {
            var manager = await CreateUserAsync("Manager");
            var newcomer = await CreateUserAsync("Member");
            var project = await CreateProjectAsync(manager.Client, "Team");

            var response = await manager.Client.PostAsJsonAsync($"api/v1/projects/{project.Id}/members", new { userId = newcomer.UserId, role = "Member", version = project.Version });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<ProjectMemberRes>>(JsonOptions);

            Assert.True(body!.Success, body.ErrorCode);
            Assert.Equal((newcomer.UserId, ProjectRole.Member, true), (body.Result!.UserId, body.Result.Role, body.Result.IsActive));
            Assert.NotEqual(project.Version, await ProjectVersionAsync(project.Id));

            await using var context = _dbFixture.CreateContext();
            var added = await context.Set<ProjectHistory>().SingleAsync(h => h.ProjectId == project.Id && h.Event == ProjectHistoryEvent.MemberAdded);
            Assert.Equal(((long?)manager.UserId, (long?)newcomer.UserId, "Member"), (added.ActorUserId, added.SubjectUserId, added.ToValue));
        }

        [Fact]
        public async Task AddMember_AdminDeactivatedDeletedOrNonexistent_AllGetUserNotEligible()
        {
            var manager = await CreateUserAsync("Manager");
            var admin = await CreateUserAsync("Admin");
            var deactivated = await CreateUserAsync("Member");
            var deleted = await CreateUserAsync("Member");
            var project = await CreateProjectAsync(manager.Client, "Eligibility");

            await using (var context = _dbFixture.CreateContext())
            {
                var users = await context.Set<User>().Where(u => u.Id == deactivated.UserId || u.Id == deleted.UserId).ToListAsync();
                users.Single(u => u.Id == deactivated.UserId).DeactivatedAt = DateTimeOffset.UtcNow;
                users.Single(u => u.Id == deleted.UserId).IsDeleted = true;
                await context.SaveChangesAsync();
            }

            foreach (var userId in new[] { admin.UserId, deactivated.UserId, deleted.UserId, 999_999_999L })
            {
                var response = await manager.Client.PostAsJsonAsync($"api/v1/projects/{project.Id}/members", new { userId, role = "Member", version = project.Version });
                var body = await response.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions);
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                Assert.Equal(ProjectControllerMS.Members.UserNotEligible, body!.ErrorCode);
            }

            Assert.Equal(project.Version, await ProjectVersionAsync(project.Id));
        }

        [Fact]
        public async Task AddMember_AnExistingMember_GetsAlreadyMember()
        {
            var manager = await CreateUserAsync("Manager");
            var project = await CreateProjectAsync(manager.Client, "Twice");

            var response = await manager.Client.PostAsJsonAsync($"api/v1/projects/{project.Id}/members", new { userId = manager.UserId, role = "Member", version = project.Version });

            Assert.Equal(ProjectControllerMS.Members.AlreadyMember, (await response.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions))!.ErrorCode);
        }

        [Fact]
        public async Task AddMember_ByAProjectMember_Gets403()
        {
            var manager = await CreateUserAsync("Manager");
            var member = await CreateUserAsync("Member");
            var newcomer = await CreateUserAsync("Member");
            var project = await CreateProjectAsync(manager.Client, "Gate");
            await AddMemberDirectAsync(project.Id, member.UserId, ProjectRole.Member);

            var response = await member.Client.PostAsJsonAsync($"api/v1/projects/{project.Id}/members", new { userId = newcomer.UserId, role = "Member", version = project.Version });

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal(ProjectControllerMS.Access.Forbidden, (await response.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions))!.ErrorCode);
        }

        // ---- Member candidates ----

        [Fact]
        public async Task Candidates_ManagerOnly_ActiveNonAdminNonMembers_ByPrefix_AtMost20_IdUserNameDisplayNameAvatarOnly()
        {
            var prefix = $"cand{Guid.NewGuid():N}"[..12];
            var manager = await CreateUserAsync("Manager");
            var project = await CreateProjectAsync(manager.Client, "Picker");

            var eligible = new List<long>();
            for (var i = 0; i < 21; i++)
            {
                eligible.Add((await CreateUserAsync("Member", userName: $"{prefix}-{i:D2}", login: false)).UserId);
            }

            var admin = await CreateUserAsync("Admin", userName: $"{prefix}-admin", login: false);
            var inactive = await CreateUserAsync("Member", userName: $"{prefix}-inactive", login: false);
            var already = await CreateUserAsync("Member", userName: $"{prefix}-already");
            await AddMemberDirectAsync(project.Id, already.UserId, ProjectRole.Member);
            await using (var context = _dbFixture.CreateContext())
            {
                var user = await context.Set<User>().SingleAsync(u => u.Id == inactive.UserId);
                user.DeactivatedAt = DateTimeOffset.UtcNow;
                await context.SaveChangesAsync();
            }

            var response = await manager.Client.GetAsync($"api/v1/projects/{project.Id}/member-candidates?keyword={prefix}");
            var raw = await response.Content.ReadAsStringAsync();
            var body = JsonSerializer.Deserialize<ResultRes<List<ProjectMemberCandidateRes>>>(raw, JsonOptions);

            Assert.True(body!.Success, body.ErrorCode);
            Assert.Equal(ProjectConstants.CandidateLimit, body.Result!.Count);
            Assert.All(body.Result, u => Assert.Contains(u.Id, eligible));
            using (var json = JsonDocument.Parse(raw))
            {
                // Exactly the four contract fields: no role or account state.
                Assert.All(json.RootElement.GetProperty("result").EnumerateArray(), e => Assert.Equal(["avatarUrl", "displayName", "id", "userName"], e.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)));
            }
            Assert.DoesNotContain(body.Result, u => u.Id == admin.UserId || u.Id == inactive.UserId || u.Id == already.UserId);

            var tooShort = await manager.Client.GetAsync($"api/v1/projects/{project.Id}/member-candidates?keyword=c");
            Assert.Equal(HttpStatusCode.BadRequest, tooShort.StatusCode);

            var asMember = await already.Client.GetAsync($"api/v1/projects/{project.Id}/member-candidates?keyword={prefix}");
            Assert.Equal(HttpStatusCode.Forbidden, asMember.StatusCode);
        }

        // ---- AC11: last Manager, and two concurrent demotions ----

        [Fact]
        public async Task LastManager_CannotBeDemoted_OrLeave()
        {
            var manager = await CreateUserAsync("Manager");
            var project = await CreateProjectAsync(manager.Client, "Solo");

            var demote = await manager.Client.PutAsJsonAsync($"api/v1/projects/{project.Id}/members/{manager.UserId}/role", new { role = "Member", version = project.Version });
            Assert.Equal(ProjectControllerMS.Members.LastManager, (await demote.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions))!.ErrorCode);

            var leave = await manager.Client.DeleteAsync($"api/v1/projects/{project.Id}/members/{manager.UserId}?version={project.Version}");
            Assert.Equal(ProjectControllerMS.Members.LastManager, (await leave.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions))!.ErrorCode);

            await using var context = _dbFixture.CreateContext();
            Assert.Equal(1, await context.Set<ProjectMember>().CountAsync(m => m.ProjectId == project.Id && m.Role == ProjectRole.Manager));
            Assert.Equal(project.Version, await ProjectVersionAsync(project.Id));
        }

        [Fact]
        public async Task TwoConcurrentDemotions_OfTheOnlyTwoManagers_LeaveExactlyOneManager()
        {
            for (var round = 0; round < 5; round++)
            {
                var a = await CreateUserAsync("Manager");
                var b = await CreateUserAsync("Manager");
                var project = await CreateProjectAsync(a.Client, $"Race {round}");
                await AddMemberDirectAsync(project.Id, b.UserId, ProjectRole.Manager);

                var responses = await Task.WhenAll(
                    a.Client.PutAsJsonAsync($"api/v1/projects/{project.Id}/members/{b.UserId}/role", new { role = "Member", version = project.Version }),
                    b.Client.PutAsJsonAsync($"api/v1/projects/{project.Id}/members/{a.UserId}/role", new { role = "Member", version = project.Version }));
                var codes = new List<string?>();
                foreach (var response in responses)
                {
                    codes.Add((await response.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions))!.ErrorCode);
                }

                Assert.Equal(1, responses.Count(r => r.IsSuccessStatusCode));
                Assert.Contains(ProjectControllerMS.Members.Conflict, codes);

                await using var context = _dbFixture.CreateContext();
                Assert.Equal(1, await context.Set<ProjectMember>().CountAsync(m => m.ProjectId == project.Id && m.Role == ProjectRole.Manager));
            }
        }

        // ---- AC12: the R11 removal cascade ----

        [Fact]
        public async Task RemoveMember_RunsTheR11Cascade_InOneCommit_AndLeavesOtherProjectsAndDoneTasksUntouched()
        {
            var manager = await CreateUserAsync("Manager");
            var removed = await CreateUserAsync("Member");
            var reviewer = await CreateUserAsync("Member");
            var holder = await CreateUserAsync("Member");
            var a = ProjectConstants.DefaultProjectId;
            var b = await CreateProjectAsync(manager.Client, "Project B");
            await AddMemberDirectAsync(b.Id, removed.UserId, ProjectRole.Member);

            var backlog = await InsertTaskAsync(a, TaskWorkflowStatus.Backlog, assigneeId: removed.UserId);
            var todo = await InsertTaskAsync(a, TaskWorkflowStatus.Todo, assigneeId: removed.UserId);
            var inProgress = await InsertTaskAsync(a, TaskWorkflowStatus.InProgress, assigneeId: removed.UserId);
            var reviewHeld = await InsertTaskAsync(a, TaskWorkflowStatus.Review, assigneeId: removed.UserId, reviewerId: reviewer.UserId, reviewCompleted: true);
            var reviewHeldNoReviewer = await InsertTaskAsync(a, TaskWorkflowStatus.Review, assigneeId: removed.UserId);
            var reviewReviewed = await InsertTaskAsync(a, TaskWorkflowStatus.Review, assigneeId: holder.UserId, reviewerId: removed.UserId, reviewCompleted: true);
            var doneHeld = await InsertTaskAsync(a, TaskWorkflowStatus.Done, assigneeId: removed.UserId, reviewerId: reviewer.UserId, reviewCompleted: true);
            var doneReviewed = await InsertTaskAsync(a, TaskWorkflowStatus.Done, assigneeId: holder.UserId, reviewerId: removed.UserId, reviewCompleted: true);
            var otherProject = await InsertTaskAsync(b.Id, TaskWorkflowStatus.InProgress, assigneeId: removed.UserId);

            var stampBefore = await ConcurrencyStampAsync(removed.UserId);
            var doneBefore = await SnapshotAsync(doneHeld.Id, doneReviewed.Id, otherProject.Id);
            var version = await ProjectVersionAsync(a);

            var response = await manager.Client.DeleteAsync($"api/v1/projects/{a}/members/{removed.UserId}?version={version}");
            var body = await response.Content.ReadFromJsonAsync<ResultRes<ProjectMemberRemovedRes>>(JsonOptions);

            Assert.True(body!.Success, body.ErrorCode);
            var result = body.Result!;
            Assert.Equal(new[] { backlog.Id, todo.Id, inProgress.Id, reviewHeld.Id, reviewHeldNoReviewer.Id }.Order(), result.UnassignedTaskIds.Order());
            Assert.Equal(new[] { inProgress.Id, reviewHeld.Id, reviewHeldNoReviewer.Id }.Order(), result.ReturnedToTodoTaskIds.Order());
            Assert.Equal(new[] { reviewHeld.Id, reviewReviewed.Id }.Order(), result.SteppedOffReviewTaskIds.Order());
            Assert.Equal(await ProjectVersionAsync(a), result.ProjectVersion);
            Assert.NotEqual(version, result.ProjectVersion);

            await using var context = _dbFixture.CreateContext();
            var tasks = await context.Set<TaskItem>().Where(t => t.ProjectId == a).ToDictionaryAsync(t => t.Id);

            Assert.Equal((TaskWorkflowStatus.Backlog, (long?)null), (tasks[backlog.Id].Status, tasks[backlog.Id].AssigneeId));
            Assert.Equal((TaskWorkflowStatus.Todo, (long?)null), (tasks[todo.Id].Status, tasks[todo.Id].AssigneeId));
            Assert.Equal((TaskWorkflowStatus.Todo, (long?)null), (tasks[inProgress.Id].Status, tasks[inProgress.Id].AssigneeId));
            Assert.Equal((TaskWorkflowStatus.Todo, (long?)null, (long?)null, false), (tasks[reviewHeld.Id].Status, tasks[reviewHeld.Id].AssigneeId, tasks[reviewHeld.Id].ReviewerId, tasks[reviewHeld.Id].ReviewCompletedAt.HasValue));
            Assert.Equal((TaskWorkflowStatus.Todo, (long?)null), (tasks[reviewHeldNoReviewer.Id].Status, tasks[reviewHeldNoReviewer.Id].AssigneeId));
            Assert.Equal((TaskWorkflowStatus.Review, (long?)holder.UserId, (long?)null, false), (tasks[reviewReviewed.Id].Status, tasks[reviewReviewed.Id].AssigneeId, tasks[reviewReviewed.Id].ReviewerId, tasks[reviewReviewed.Id].ReviewCompletedAt.HasValue));
            foreach (var changed in new[] { backlog, todo, inProgress, reviewHeld, reviewHeldNoReviewer, reviewReviewed })
            {
                Assert.NotEqual(changed.Version, tasks[changed.Id].Version);
            }

            Assert.Equal(doneBefore, await SnapshotAsync(doneHeld.Id, doneReviewed.Id, otherProject.Id));

            var r = removed.UserId.ToString();
            var history = await context.Set<TaskHistory>().OrderBy(h => h.Id).ToListAsync();
            Assert.All(history, h => Assert.Equal(((long?)manager.UserId, ProjectConstants.RemovedFromProjectReason), (h.ActorUserId, h.Reason)));
            (TaskHistoryEvent, string?, string?)[] RowsFor(long taskId) => [.. history.Where(h => h.TaskId == taskId).Select(h => (h.Event, h.FromValue, h.ToValue))];

            Assert.Equal([(TaskHistoryEvent.AssigneeChanged, r, null)], RowsFor(backlog.Id));
            Assert.Equal([(TaskHistoryEvent.AssigneeChanged, r, null)], RowsFor(todo.Id));
            Assert.Equal([(TaskHistoryEvent.StatusChanged, "InProgress", "Todo"), (TaskHistoryEvent.AssigneeChanged, r, null)], RowsFor(inProgress.Id));
            Assert.Equal(
                [(TaskHistoryEvent.ReviewSteppedOff, reviewer.UserId.ToString(), null), (TaskHistoryEvent.StatusChanged, "Review", "Todo"), (TaskHistoryEvent.AssigneeChanged, r, null)],
                RowsFor(reviewHeld.Id));
            Assert.Equal([(TaskHistoryEvent.StatusChanged, "Review", "Todo"), (TaskHistoryEvent.AssigneeChanged, r, null)], RowsFor(reviewHeldNoReviewer.Id));
            Assert.Equal([(TaskHistoryEvent.ReviewSteppedOff, r, null)], RowsFor(reviewReviewed.Id));
            Assert.Empty(RowsFor(doneHeld.Id));
            Assert.Empty(RowsFor(doneReviewed.Id));
            Assert.Empty(RowsFor(otherProject.Id));

            Assert.NotEqual(stampBefore, await ConcurrencyStampAsync(removed.UserId));
            Assert.False(await context.Set<ProjectMember>().AnyAsync(m => m.ProjectId == a && m.UserId == removed.UserId));
            Assert.True(await context.Set<ProjectMember>().AnyAsync(m => m.ProjectId == b.Id && m.UserId == removed.UserId));
            var removedRow = await context.Set<ProjectHistory>().SingleAsync(h => h.ProjectId == a && h.Event == ProjectHistoryEvent.MemberRemoved && h.SubjectUserId == removed.UserId);
            Assert.Equal(((long?)manager.UserId, "Member"), (removedRow.ActorUserId, removedRow.FromValue));

            // R16: the next request already sees the removal.
            var after = await removed.Client.GetAsync($"api/v1/projects/{a}");
            Assert.Equal(ProjectControllerMS.Get.NotFound, (await after.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions))!.ErrorCode);
        }

        [Fact]
        public async Task Leave_ByAMember_WritesMemberLeft_AndTheCascadeRunsWithThemAsActor()
        {
            var manager = await CreateUserAsync("Manager");
            var leaver = await CreateUserAsync("Member");
            var project = await CreateProjectAsync(manager.Client, "Leave me");
            await AddMemberDirectAsync(project.Id, leaver.UserId, ProjectRole.Member);
            var task = await InsertTaskAsync(project.Id, TaskWorkflowStatus.Todo, assigneeId: leaver.UserId);

            var response = await leaver.Client.DeleteAsync($"api/v1/projects/{project.Id}/members/{leaver.UserId}?version={await ProjectVersionAsync(project.Id)}");
            var body = await response.Content.ReadFromJsonAsync<ResultRes<ProjectMemberRemovedRes>>(JsonOptions);

            Assert.True(body!.Success, body.ErrorCode);
            Assert.Equal([task.Id], body.Result!.UnassignedTaskIds);

            await using var context = _dbFixture.CreateContext();
            var left = await context.Set<ProjectHistory>().SingleAsync(h => h.ProjectId == project.Id && h.Event == ProjectHistoryEvent.MemberLeft);
            Assert.Equal(((long?)leaver.UserId, (long?)leaver.UserId), (left.ActorUserId, left.SubjectUserId));
            var row = await context.Set<TaskHistory>().SingleAsync(h => h.TaskId == task.Id);
            Assert.Equal(((long?)leaver.UserId, ProjectConstants.RemovedFromProjectReason), (row.ActorUserId, row.Reason));
        }

        [Fact]
        public async Task RemoveMember_ByAMemberNamingSomeoneElse_Gets403_AndAnUnknownUserGetsMemberNotFound()
        {
            var manager = await CreateUserAsync("Manager");
            var member = await CreateUserAsync("Member");
            var stranger = await CreateUserAsync("Member");
            var project = await CreateProjectAsync(manager.Client, "Guarded");
            await AddMemberDirectAsync(project.Id, member.UserId, ProjectRole.Member);

            var byMember = await member.Client.DeleteAsync($"api/v1/projects/{project.Id}/members/{manager.UserId}?version={project.Version}");
            Assert.Equal(HttpStatusCode.Forbidden, byMember.StatusCode);

            var unknown = await manager.Client.DeleteAsync($"api/v1/projects/{project.Id}/members/{stranger.UserId}?version={project.Version}");
            Assert.Equal(ProjectControllerMS.Members.MemberNotFound, (await unknown.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions))!.ErrorCode);

            Assert.Equal(project.Version, await ProjectVersionAsync(project.Id));
        }

        // ---- AC14: the F02 limit counts every project (R21) ----

        [Fact]
        public async Task Capacity_CountsInProgressAcrossProjects_AndTheMessageNamesNoTaskOrProject()
        {
            var manager = await CreateUserAsync("Manager");
            var worker = await CreateUserAsync("Member");
            var b = await CreateProjectAsync(manager.Client, $"Hidden-{Guid.NewGuid():N}"[..20]);
            await AddMemberDirectAsync(b.Id, worker.UserId, ProjectRole.Member);

            var a1 = await InsertTaskAsync(ProjectConstants.DefaultProjectId, TaskWorkflowStatus.InProgress, assigneeId: worker.UserId);
            var a2 = await InsertTaskAsync(ProjectConstants.DefaultProjectId, TaskWorkflowStatus.InProgress, assigneeId: worker.UserId);
            var b1 = await InsertTaskAsync(b.Id, TaskWorkflowStatus.InProgress, assigneeId: worker.UserId);
            var next = await InsertTaskAsync(ProjectConstants.DefaultProjectId, TaskWorkflowStatus.Todo, assigneeId: worker.UserId);

            var response = await worker.Client.PutAsJsonAsync($"api/v1/tasks/{next.Id}/status", new { status = "InProgress", version = next.Version });
            var body = await response.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(TaskControllerMS.Move.CapacityReached, body!.ErrorCode);
            foreach (var secret in new[] { b.Name, a1.Title, a2.Title, b1.Title, b1.Id.ToString() })
            {
                Assert.DoesNotContain(secret, body.Error ?? string.Empty);
            }
        }

        // ---- AC15: Manager in A, Member in B ----

        [Fact]
        public async Task ManagerInA_MemberInB_HasManagerPowersOnlyInA()
        {
            var user = await CreateUserAsync("Manager", joinDefault: false);
            await AddMemberDirectAsync(ProjectConstants.DefaultProjectId, user.UserId, ProjectRole.Member);
            var a = await CreateProjectAsync(user.Client, "Mine");
            var taskInA = await InsertTaskAsync(a.Id, TaskWorkflowStatus.Todo);
            var taskInB = await InsertTaskAsync(ProjectConstants.DefaultProjectId, TaskWorkflowStatus.Todo);

            var inB = await user.Client.PutAsJsonAsync($"api/v1/tasks/{taskInB.Id}/priority", new { priority = "High", version = taskInB.Version });
            Assert.Equal(HttpStatusCode.Forbidden, inB.StatusCode);
            Assert.Equal(ProjectControllerMS.Access.Forbidden, (await inB.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions))!.ErrorCode);

            var inA = await user.Client.PutAsJsonAsync($"api/v1/tasks/{taskInA.Id}/priority", new { priority = "High", version = taskInA.Version });
            var inABody = await inA.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>(JsonOptions);
            Assert.True(inABody!.Success, inABody.ErrorCode);
            Assert.Equal((TaskPriority.High, a.Id), (inABody.Result!.Priority, inABody.Result.ProjectId));
        }

        // ---- AC17: GET tasks across my projects ----

        [Fact]
        public async Task GetTasks_SpansMyProjects_WithProjectIdAndName_AndAForeignProjectFilterIsEmpty()
        {
            var user = await CreateUserAsync("Manager");
            var other = await CreateUserAsync("Manager");
            var a = await CreateProjectAsync(user.Client, "Mine too");
            var foreign = await CreateProjectAsync(other.Client, "Not mine");
            var inDefault = await InsertTaskAsync(ProjectConstants.DefaultProjectId, TaskWorkflowStatus.Todo, assigneeId: user.UserId);
            var inA = await InsertTaskAsync(a.Id, TaskWorkflowStatus.Todo, assigneeId: user.UserId);
            await InsertTaskAsync(foreign.Id, TaskWorkflowStatus.Todo, assigneeId: other.UserId);

            var all = await GetTasksAsync(user.Client, $"assigneeId={user.UserId}");
            Assert.Equal(
                new[] { (inDefault.Id, ProjectConstants.DefaultProjectId, ProjectConstants.DefaultProjectName), (inA.Id, a.Id, "Mine too") }.OrderBy(x => x.Item1),
                all.Result!.Select(t => (t.Id, t.ProjectId, t.ProjectName!)).OrderBy(x => x.Item1));

            var onlyA = await GetTasksAsync(user.Client, $"projectId={a.Id}");
            Assert.Equal([inA.Id], onlyA.Result!.Select(t => t.Id));

            var foreignPage = await GetTasksAsync(user.Client, $"projectId={foreign.Id}");
            Assert.Empty(foreignPage.Result!);
            Assert.Equal(0, foreignPage.Pagination!.TotalItems);
        }

        // ---- AC18 / R12 ----

        [Fact]
        public async Task ChangeRoleToAdmin_IsRefusedWhileTheUserHoldsAMembership_AndAllowedWithoutOne()
        {
            var admin = await CreateUserAsync("Admin");
            var member = await CreateUserAsync("Member");
            var loner = await CreateUserAsync("Manager", joinDefault: false, login: false);

            var refused = await admin.Client.PutAsJsonAsync($"api/v1/users/{member.UserId}/role", new { role = "Admin" });
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Equal(UserControllerMS.ChangeRole.HasProjectMemberships, (await refused.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions))!.ErrorCode);

            var allowed = await admin.Client.PutAsJsonAsync($"api/v1/users/{loner.UserId}/role", new { role = "Admin" });
            var allowedBody = await allowed.Content.ReadFromJsonAsync<ResultRes<UserAdminRes>>(JsonOptions);
            Assert.True(allowedBody!.Success, allowedBody.ErrorCode);
            Assert.Equal(RolePolicies.Admin.Name, allowedBody.Result!.Role);
        }

        // ---- soleManagerOfProjectCount (§4.5, amended after Gate A) ----

        [Fact]
        public async Task SoleManagerCount_FollowsTheXYExample()
        {
            // P has Managers X and Y. Y is deactivated: X's count includes P
            // (no OTHER active Manager), Y's does not (X is active). Then X
            // is deactivated as well: both counts include P - "whatever this
            // user's own state".
            var admin = await CreateUserAsync("Admin");
            var x = await CreateUserAsync("Manager", joinDefault: false);
            var y = await CreateUserAsync("Manager", joinDefault: false, login: false);
            var p = await CreateProjectAsync(x.Client, "P");
            await AddMemberDirectAsync(p.Id, y.UserId, ProjectRole.Manager);

            Assert.Equal((0, 0), (await SoleCountAsync(admin.Client, x.UserId), await SoleCountAsync(admin.Client, y.UserId)));

            await admin.Client.PutAsync($"api/v1/users/{y.UserId}/deactivate", null);
            Assert.Equal((1, 0), (await SoleCountAsync(admin.Client, x.UserId), await SoleCountAsync(admin.Client, y.UserId)));

            var deactivateX = await admin.Client.PutAsync($"api/v1/users/{x.UserId}/deactivate", null);
            var deactivateBody = await deactivateX.Content.ReadFromJsonAsync<ResultRes<UserAdminRes>>(JsonOptions);
            Assert.Equal(1, deactivateBody!.Result!.SoleManagerOfProjectCount);
            Assert.Equal((1, 1), (await SoleCountAsync(admin.Client, x.UserId), await SoleCountAsync(admin.Client, y.UserId)));

            var accounts = await admin.Client.GetFromJsonAsync<ResultRes<List<UserAdminRes>>>("api/v1/users/accounts", JsonOptions);
            Assert.Equal(1, accounts!.Result!.Single(u => u.Id == x.UserId).SoleManagerOfProjectCount);
        }

        [Fact]
        public async Task OrphanedProject_KeepsItsManagerRow_AndIsManagedAgainAfterReactivation_AdminNeverSeesIt()
        {
            var admin = await CreateUserAsync("Admin");
            var x = await CreateUserAsync("Manager", joinDefault: false);
            var member = await CreateUserAsync("Member", joinDefault: false);
            var newcomer = await CreateUserAsync("Member", joinDefault: false, login: false);
            var p = await CreateProjectAsync(x.Client, "Orphan");
            await AddMemberDirectAsync(p.Id, member.UserId, ProjectRole.Member);

            await admin.Client.PutAsync($"api/v1/users/{x.UserId}/deactivate", null);

            await using (var context = _dbFixture.CreateContext())
            {
                Assert.True(await context.Set<ProjectMember>().AnyAsync(m => m.ProjectId == p.Id && m.UserId == x.UserId && m.Role == ProjectRole.Manager));
            }

            Assert.Equal(1, await SoleCountAsync(admin.Client, x.UserId));
            var memberTries = await member.Client.PostAsJsonAsync($"api/v1/projects/{p.Id}/members", new { userId = newcomer.UserId, role = "Member", version = await ProjectVersionAsync(p.Id) });
            Assert.Equal(HttpStatusCode.Forbidden, memberTries.StatusCode);

            var adminTries = await admin.Client.GetAsync($"api/v1/projects/{p.Id}/members");
            Assert.Equal(ProjectControllerMS.Members.NotFound, (await adminTries.Content.ReadFromJsonAsync<ExecutionRes>(JsonOptions))!.ErrorCode);

            await admin.Client.PutAsync($"api/v1/users/{x.UserId}/activate", null);
            var xAgain = await LoginAsync(x.UserName);

            var added = await xAgain.PostAsJsonAsync($"api/v1/projects/{p.Id}/members", new { userId = newcomer.UserId, role = "Member", version = await ProjectVersionAsync(p.Id) });
            var addedBody = await added.Content.ReadFromJsonAsync<ResultRes<ProjectMemberRes>>(JsonOptions);
            Assert.True(addedBody!.Success, addedBody.ErrorCode);
            // The count does not depend on X's own state (§4.5), so it stays 1:
            // X is still the only Manager, now an active one.
            Assert.Equal(1, await SoleCountAsync(admin.Client, x.UserId));
        }

        // ---- Helpers ----

        private async Task<int> SoleCountAsync(HttpClient adminClient, long userId)
        {
            var body = await adminClient.GetFromJsonAsync<ResultRes<UserAdminRes>>($"api/v1/users/{userId}", JsonOptions);
            Assert.True(body!.Success, body.ErrorCode);
            return body.Result!.SoleManagerOfProjectCount;
        }

        private static async Task<List<ProjectListItemRes>> GetListAsync(HttpClient client)
        {
            var body = await client.GetFromJsonAsync<ResultRes<List<ProjectListItemRes>>>("api/v1/projects", JsonOptions);
            Assert.True(body!.Success, body.ErrorCode);
            return body.Result!;
        }

        private static async Task<PaginationResultRes<List<TaskSummaryRes>>> GetTasksAsync(HttpClient client, string query)
        {
            var body = await client.GetFromJsonAsync<PaginationResultRes<List<TaskSummaryRes>>>($"api/v1/tasks?{query}", JsonOptions);
            Assert.True(body!.Success, body.ErrorCode);
            return body;
        }

        private static async Task<ProjectRes> CreateProjectAsync(HttpClient client, string name)
        {
            var response = await client.PostAsJsonAsync("api/v1/projects", new { name });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<ProjectRes>>(JsonOptions);
            Assert.True(body!.Success, body.ErrorCode);
            return body.Result!;
        }

        // Setup only: a membership row without going through the route (the
        // add-member route has its own tests). Does not bump the version.
        private async Task AddMemberDirectAsync(long projectId, long userId, ProjectRole role)
        {
            await using var context = _dbFixture.CreateContext();
            await TestProjects.AddMemberAsync(context, projectId, userId, role);
        }

        private async Task<Guid> ProjectVersionAsync(long projectId)
        {
            await using var context = _dbFixture.CreateContext();
            return await context.Set<Project>().Where(p => p.Id == projectId).Select(p => p.Version).SingleAsync();
        }

        private async Task<int> CountProjectsAsync()
        {
            await using var context = _dbFixture.CreateContext();
            return await context.Set<Project>().IgnoreQueryFilters().CountAsync();
        }

        private async Task<string?> ConcurrencyStampAsync(long userId)
        {
            await using var context = _dbFixture.CreateContext();
            return await context.Set<User>().Where(u => u.Id == userId).Select(u => u.ConcurrencyStamp).SingleAsync();
        }

        // Every column of the rows that must stay byte-identical.
        private async Task<string> SnapshotAsync(params long[] taskIds)
        {
            await using var context = _dbFixture.CreateContext();
            var rows = await context.Set<TaskItem>().AsNoTracking().Where(t => taskIds.Contains(t.Id)).OrderBy(t => t.Id).ToListAsync();
            var histories = await context.Set<TaskHistory>().CountAsync(h => taskIds.Contains(h.TaskId));
            return JsonSerializer.Serialize(new { rows, histories });
        }

        private async Task<TaskItem> InsertTaskAsync(long projectId, TaskWorkflowStatus status, long? assigneeId = null, long? reviewerId = null, bool reviewCompleted = false)
        {
            await using var context = _dbFixture.CreateContext();
            var task = new TaskItem
            {
                ProjectId = projectId,
                Title = $"proj-task-{Guid.NewGuid():N}",
                Status = status,
                Priority = TaskPriority.Normal,
                AssigneeId = assigneeId,
                ReviewerId = reviewerId,
                ReviewCompletedAt = reviewCompleted ? DateTimeOffset.UtcNow : null,
                CompletedAt = status == TaskWorkflowStatus.Done ? DateTimeOffset.UtcNow : null,
                Version = Guid.NewGuid(),
            };
            context.Add(task);
            await context.SaveChangesAsync();
            return task;
        }

        private async Task<HttpClient> LoginAsync(string userName)
        {
            var client = _factory.CreateClient();
            var loginResponse = await client.PostAsJsonAsync("api/v1/auth/login", new { deviceGuid = Guid.NewGuid(), username = userName, password = TestPassword });
            var loginBody = await loginResponse.Content.ReadFromJsonAsync<ResultRes<LoginRes>>();
            Assert.True(loginResponse.IsSuccessStatusCode, $"login failed: {loginBody?.Error}");

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", loginBody!.Result!.Token);
            return client;
        }

        private async Task<(HttpClient Client, long UserId, string UserName)> CreateUserAsync(string role, bool joinDefault = true, string? userName = null, bool login = true)
        {
            userName ??= $"f12proj-{Guid.NewGuid():N}";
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
                if (joinDefault)
                {
                    await TestProjects.JoinDefaultAsync(context, newUserId, roleEntity);
                }

                await context.SaveChangesAsync();
            }

            var client = login ? await LoginAsync(userName) : _factory.CreateClient();
            return (client, newUserId, userName);
        }
    }
}
