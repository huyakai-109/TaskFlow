using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Api.Models.Responses.Auth;
using TaskFlow.Api.Models.Responses.Base;
using TaskFlow.Api.Models.Responses.Tasks;
using TaskFlow.BusinessLogic.Dtos.Tasks;
using TaskFlow.Common.Constants;
using TaskFlow.Common.Constants.Messages;
using TaskFlow.Common.Enums;
using TaskFlow.DataAccess.DbContexts;
using TaskFlow.DataAccess.Entities;
using TaskFlow.Tests.Fixtures;
using TaskFlow.Tests.Http;

namespace TaskFlow.Tests.Business
{
    // f12 PR2 Gate D2: the create/assign versus member-removal race (R19,
    // §4.5) and the removal's own retry (R11 "Concurrency"). Each test makes
    // the other operation commit at one exact point of the operation under
    // test - right after a named query has executed - through
    // CommandHookInterceptor on the tested service's own connection. No
    // sleeps: the interleaving is the same on every run.
    [Collection(DatabaseCollection.Name)]
    public class ProjectMembershipRaceTests : IClassFixture<TestWebApplicationFactory>, IAsyncLifetime
    {
        private readonly TestWebApplicationFactory _factory;
        private readonly DatabaseFixture _dbFixture;

        public ProjectMembershipRaceTests(TestWebApplicationFactory factory, DatabaseFixture dbFixture)
        {
            _factory = factory;
            _dbFixture = dbFixture;
        }

        public Task InitializeAsync()
        {
            return _dbFixture.ResetTablesAsync("TimeEntries", "TaskNotifications", "TaskHistories", "Tasks");
        }

        public Task DisposeAsync() => Task.CompletedTask;

        // TaskService's R19 membership read (IsProjectMember): the only query
        // on ProjectMembers that joins neither Projects (the access check)
        // nor Tasks (the membership query filter).
        private static bool IsAssigneeMembershipRead(string sql) =>
            sql.Contains("FROM `ProjectMembers`") && !sql.Contains("`Projects`") && !sql.Contains("`Tasks`");

        [Fact]
        public async Task Create_RemovalCommitsBetweenTheMembershipCheckAndTheWrite_RefusesTheAssignee_AndWritesNoTask()
        {
            var (projectId, managerId, memberId) = await SeedProjectAsync();
            var title = $"race-create-{Guid.NewGuid():N}";

            string? removalError = null;
            var interceptor = new CommandHookInterceptor(IsAssigneeMembershipRead, async () =>
            {
                removalError = await RemoveAsync(projectId, memberId, managerId);
            });

            await using var context = _dbFixture.CreateContext(interceptor);
            var service = TestServices.CreateTaskService(Configuration, context);

            var (errorCode, task) = await service.Create(projectId, new TaskCreateReqDto { Title = title, AssigneeId = memberId }, managerId);

            Assert.True(interceptor.Fired);
            Assert.Equal(string.Empty, removalError);
            Assert.Equal(TaskControllerMS.Create.AssigneeNotFound, errorCode);
            Assert.Null(task);

            await using var assertContext = _dbFixture.CreateContext();
            Assert.False(await assertContext.Set<TaskItem>().IgnoreQueryFilters().AnyAsync(t => t.Title == title));
            Assert.False(await assertContext.Set<ProjectMember>().AnyAsync(m => m.ProjectId == projectId && m.UserId == memberId));
        }

        [Fact]
        public async Task Assign_RemovalCommitsBetweenTheMembershipCheckAndTheWrite_GetsConflict_AndTheRetryGetsAssigneeNotFound()
        {
            var (projectId, managerId, memberId) = await SeedProjectAsync();
            var task = await InsertTaskAsync(projectId, TaskWorkflowStatus.Todo, assigneeId: null);

            string? removalError = null;
            var interceptor = new CommandHookInterceptor(IsAssigneeMembershipRead, async () =>
            {
                removalError = await RemoveAsync(projectId, memberId, managerId);
            });

            await using (var context = _dbFixture.CreateContext(interceptor))
            {
                var service = TestServices.CreateTaskService(Configuration, context);
                var (errorCode, _, _) = await service.Assign(task.Id, new TaskAssignReqDto { AssigneeId = memberId, Version = task.Version }, managerId);

                Assert.True(interceptor.Fired);
                Assert.Equal(string.Empty, removalError);
                Assert.Equal(TaskControllerMS.Assign.Conflict, errorCode);
            }

            await using (var assertContext = _dbFixture.CreateContext())
            {
                var reloaded = await assertContext.Set<TaskItem>().SingleAsync(t => t.Id == task.Id);
                Assert.Null(reloaded.AssigneeId);
                Assert.Equal(task.Version, reloaded.Version);
            }

            await using (var retryContext = _dbFixture.CreateContext())
            {
                var service = TestServices.CreateTaskService(Configuration, retryContext);
                var (retryCode, _, _) = await service.Assign(task.Id, new TaskAssignReqDto { AssigneeId = memberId, Version = task.Version }, managerId);
                Assert.Equal(TaskControllerMS.Assign.AssigneeNotFound, retryCode);
            }
        }

        [Fact]
        public async Task Create_LosesTheAssigneeTokenOnEveryAttempt_ReturnsCreateConflict_AndWritesNoTask()
        {
            // Gate D2 answer 1: three lost attempts is a normal concurrency
            // outcome (400 Task.Create.Conflict), never a 500. After each
            // attempt's membership read, another connection moves the
            // assignee's concurrency token, so every save loses.
            var (projectId, managerId, memberId) = await SeedProjectAsync();
            var title = $"race-create-3x-{Guid.NewGuid():N}";

            var interceptor = new CommandHookInterceptor(IsAssigneeMembershipRead, async () =>
            {
                await using var bumpContext = _dbFixture.CreateContext();
                await bumpContext.Database.ExecuteSqlInterpolatedAsync($"UPDATE `Users` SET `ConcurrencyStamp` = UUID() WHERE `Id` = {memberId}");
            }, maxFires: 3);

            await using var context = _dbFixture.CreateContext(interceptor);
            var service = TestServices.CreateTaskService(Configuration, context);

            var (errorCode, task) = await service.Create(projectId, new TaskCreateReqDto { Title = title, AssigneeId = memberId }, managerId);

            Assert.Equal(3, interceptor.FireCount);
            Assert.Equal(TaskControllerMS.Create.Conflict, errorCode);
            Assert.Null(task);

            await using var assertContext = _dbFixture.CreateContext();
            Assert.False(await assertContext.Set<TaskItem>().IgnoreQueryFilters().AnyAsync(t => t.Title == title));
        }

        [Fact]
        public async Task TakeReview_RemovalCommitsBetweenTheMembershipCheckAndTheWrite_GetsConflict_AndNoNonMemberBecomesReviewer()
        {
            var (projectId, managerId, holderId) = await SeedProjectAsync();
            var reviewerId = await AddSeedMemberAsync(projectId);
            var task = await InsertTaskAsync(projectId, TaskWorkflowStatus.Review, assigneeId: holderId);

            string? removalError = null;
            var interceptor = new CommandHookInterceptor(IsAssigneeMembershipRead, async () =>
            {
                removalError = await RemoveAsync(projectId, reviewerId, managerId);
            });

            await using (var context = _dbFixture.CreateContext(interceptor))
            {
                var service = TestServices.CreateTaskService(Configuration, context);
                var (errorCode, _) = await service.TakeReview(task.Id, new TaskTakeReviewReqDto { Version = task.Version }, reviewerId);

                Assert.True(interceptor.Fired);
                Assert.Equal(string.Empty, removalError);
                Assert.Equal(TaskControllerMS.TakeReview.Conflict, errorCode);
            }

            await using (var assertContext = _dbFixture.CreateContext())
            {
                var reloaded = await assertContext.Set<TaskItem>().SingleAsync(t => t.Id == task.Id);
                Assert.Null(reloaded.ReviewerId);
                Assert.Equal(task.Version, reloaded.Version);
                Assert.False(await assertContext.Set<TaskHistory>().AnyAsync(h => h.TaskId == task.Id && h.Event == TaskHistoryEvent.ReviewTaken));
            }

            await using (var retryContext = _dbFixture.CreateContext())
            {
                var service = TestServices.CreateTaskService(Configuration, retryContext);
                var (retryCode, _) = await service.TakeReview(task.Id, new TaskTakeReviewReqDto { Version = task.Version }, reviewerId);
                Assert.Equal(TaskControllerMS.TakeReview.NotFound, retryCode);
            }
        }

        [Fact]
        public async Task Removal_AnAssignmentCommitsAfterTheCascadeRead_TheRemovalRunsAgain_AndUnassignsThatTaskToo()
        {
            var (projectId, managerId, memberId) = await SeedProjectAsync();
            var task = await InsertTaskAsync(projectId, TaskWorkflowStatus.Todo, assigneeId: null);

            string? assignError = null;
            var interceptor = new CommandHookInterceptor(sql => sql.Contains("FROM `Tasks`"), async () =>
            {
                await using var assignContext = _dbFixture.CreateContext();
                var assigner = TestServices.CreateTaskService(Configuration, assignContext);
                (assignError, _, _) = await assigner.Assign(task.Id, new TaskAssignReqDto { AssigneeId = memberId, Version = task.Version }, managerId);
            });

            var version = await ProjectVersionAsync(projectId);
            await using var context = _dbFixture.CreateContext(interceptor);
            var service = TestServices.CreateProjectService(context);

            var (errorCode, result) = await service.RemoveMember(projectId, memberId, version, managerId);

            Assert.True(interceptor.Fired);
            Assert.Equal(string.Empty, assignError);
            Assert.Equal(string.Empty, errorCode);
            Assert.Equal([task.Id], result!.UnassignedTaskIds);

            await using var assertContext = _dbFixture.CreateContext();
            var reloaded = await assertContext.Set<TaskItem>().SingleAsync(t => t.Id == task.Id);
            Assert.Null(reloaded.AssigneeId);

            var history = await assertContext.Set<TaskHistory>().Where(h => h.TaskId == task.Id).OrderBy(h => h.Id).ToListAsync();
            Assert.Collection(
                history,
                h => Assert.Equal((TaskHistoryEvent.AssigneeChanged, (string?)null, memberId.ToString(), (string?)null), (h.Event, h.FromValue, h.ToValue, h.Reason)),
                h => Assert.Equal((TaskHistoryEvent.AssigneeChanged, memberId.ToString(), (string?)null, ProjectConstants.RemovedFromProjectReason), (h.Event, h.FromValue, h.ToValue, h.Reason)));
        }

        [Fact]
        public async Task Removal_NotifiesPresenceAfterTheCommit_AndARefusedRemovalDoesNot()
        {
            var (projectId, managerId, memberId) = await SeedProjectAsync();
            var notifier = new RecordingPresenceNotifier();

            await using (var context = _dbFixture.CreateContext())
            {
                var service = TestServices.CreateProjectService(context, notifier);
                var (refused, _) = await service.RemoveMember(projectId, managerId, await ProjectVersionAsync(projectId), managerId);
                Assert.Equal(ProjectControllerMS.Members.LastManager, refused);
            }

            Assert.Empty(notifier.Revoked);

            await using (var context = _dbFixture.CreateContext())
            {
                var service = TestServices.CreateProjectService(context, notifier);
                var (errorCode, _) = await service.RemoveMember(projectId, memberId, await ProjectVersionAsync(projectId), managerId);
                Assert.Equal(string.Empty, errorCode);
            }

            Assert.Equal([(memberId, projectId)], notifier.Revoked);
        }

        // ---- Helpers ----

        // Gate D2 review answer 3: Assign now bumps the new assignee's
        // capacity token even for a task that does not occupy a slot, so a
        // concurrent capacity write for that person (here: their stamp moving
        // right after Assign read it, on every attempt) can make the assign
        // lose. The client must see the clean business failure - 400 with
        // Task.Assign.Conflict - never a 500, and nothing is written.
        [Fact]
        public async Task Assign_TheAssigneesTokenMovesConcurrently_ClientGets400WithAssignConflict_NotA500_AndNothingIsWritten()
        {
            var (projectId, _, memberId) = await SeedProjectAsync();
            var task = await InsertTaskAsync(projectId, TaskWorkflowStatus.Todo, assigneeId: null);

            var interceptor = new CommandHookInterceptor(IsAssigneeMembershipRead, () => BumpStampAsync(memberId), maxFires: 10);
            await using var hookedFactory = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                services.ConfigureDbContext<MyDbContext>(options => options.AddInterceptors(interceptor))));

            var managerClient = await CreateLoggedInManagerAsync(hookedFactory, projectId);
            var response = await managerClient.PutAsJsonAsync($"api/v1/tasks/{task.Id}/assignee", new { assigneeId = memberId, version = task.Version });
            var body = await response.Content.ReadFromJsonAsync<ResultRes<TaskDetailRes>>();

            Assert.True(interceptor.Fired);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(TaskControllerMS.Assign.Conflict, body!.ErrorCode);

            await using var assertContext = _dbFixture.CreateContext();
            var row = await assertContext.Set<TaskItem>().AsNoTracking().SingleAsync(t => t.Id == task.Id);
            Assert.Null(row.AssigneeId);
            Assert.Equal(task.Version, row.Version);
            Assert.False(await assertContext.Set<TaskHistory>().AnyAsync(h => h.TaskId == task.Id));
        }

        private IConfiguration Configuration => _factory.Services.GetRequiredService<IConfiguration>();

        private async Task<string> RemoveAsync(long projectId, long userId, long actorUserId)
        {
            await using var context = _dbFixture.CreateContext();
            var service = TestServices.CreateProjectService(context);
            var (errorCode, _) = await service.RemoveMember(projectId, userId, await ProjectVersionAsync(projectId), actorUserId);
            return errorCode;
        }

        private async Task BumpStampAsync(long userId)
        {
            await using var context = _dbFixture.CreateContext();
            await context.Database.ExecuteSqlInterpolatedAsync($"UPDATE `Users` SET `ConcurrencyStamp` = {Guid.NewGuid().ToString()} WHERE `Id` = {userId}");
        }

        // A system Manager who is a Manager of projectId, signed in through
        // the given app (the class's other tests need no HTTP caller).
        private async Task<HttpClient> CreateLoggedInManagerAsync(WebApplicationFactory<Program> app, long projectId)
        {
            const string password = "F12RaceHttp@12345";
            var userName = $"race-http-{Guid.NewGuid():N}";
            long userId;
            using (var scope = app.Services.CreateScope())
            {
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
                var user = new User { UserName = userName, Email = $"{userName}@taskflow.test", EmailConfirmed = true, LockoutEnabled = true };
                var result = await userManager.CreateAsync(user, password);
                Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(e => e.Description)));
                userId = user.Id;
            }

            await using (var context = _dbFixture.CreateContext())
            {
                context.Add(new UserRole { UserId = userId, RoleId = RolePolicies.Manager.Id });
                context.Add(new ProjectMember { ProjectId = projectId, UserId = userId, Role = ProjectRole.Manager });
                await context.SaveChangesAsync();
            }

            var client = app.CreateClient();
            var login = await client.PostAsJsonAsync("api/v1/auth/login", new { deviceGuid = Guid.NewGuid(), username = userName, password });
            var loginBody = await login.Content.ReadFromJsonAsync<ResultRes<LoginRes>>();
            Assert.True(login.IsSuccessStatusCode, loginBody?.Error);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", loginBody!.Result!.Token);
            return client;
        }

        private async Task<Guid> ProjectVersionAsync(long projectId)
        {
            await using var context = _dbFixture.CreateContext();
            return await context.Set<Project>().Where(p => p.Id == projectId).Select(p => p.Version).SingleAsync();
        }

        // A fresh project with one Manager and one Member (rows inserted
        // directly: this class tests the race, not the membership routes).
        private async Task<(long ProjectId, long ManagerId, long MemberId)> SeedProjectAsync()
        {
            await using var context = _dbFixture.CreateContext();
            var manager = NewUser("race-mgr");
            var member = NewUser("race-mem");
            var project = new Project { Name = $"Race {Guid.NewGuid():N}", Version = Guid.NewGuid() };
            context.AddRange(manager, member, project);
            await context.SaveChangesAsync();

            context.AddRange(
                new ProjectMember { ProjectId = project.Id, UserId = manager.Id, Role = ProjectRole.Manager },
                new ProjectMember { ProjectId = project.Id, UserId = member.Id, Role = ProjectRole.Member });
            await context.SaveChangesAsync();

            return (project.Id, manager.Id, member.Id);
        }

        private async Task<long> AddSeedMemberAsync(long projectId)
        {
            await using var context = _dbFixture.CreateContext();
            var user = NewUser("race-rev");
            context.Add(user);
            await context.SaveChangesAsync();
            await TestProjects.AddMemberAsync(context, projectId, user.Id, ProjectRole.Member);
            return user.Id;
        }

        private static User NewUser(string prefix)
        {
            var userName = $"{prefix}-{Guid.NewGuid():N}";
            return new User
            {
                UserName = userName,
                NormalizedUserName = userName.ToUpperInvariant(),
                Email = $"{userName}@taskflow.test",
                EmailConfirmed = true,
                LockoutEnabled = true,
            };
        }

        private async Task<TaskItem> InsertTaskAsync(long projectId, TaskWorkflowStatus status, long? assigneeId)
        {
            await using var context = _dbFixture.CreateContext();
            var task = new TaskItem
            {
                ProjectId = projectId,
                Title = $"race-task-{Guid.NewGuid():N}",
                Status = status,
                Priority = TaskPriority.Normal,
                AssigneeId = assigneeId,
                Version = Guid.NewGuid(),
            };
            context.Add(task);
            await context.SaveChangesAsync();
            return task;
        }
    }
}
