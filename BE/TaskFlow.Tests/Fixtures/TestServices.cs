using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using TaskFlow.BusinessLogic.Dtos.Projects;
using TaskFlow.BusinessLogic.Ports;
using TaskFlow.BusinessLogic.Services;
using TaskFlow.Common.Enums;
using TaskFlow.DataAccess.DbContexts;
using TaskFlow.Repositories.UoW;

namespace TaskFlow.Tests.Fixtures
{
    // Tests that race two services on two real connections build TaskService
    // by hand. f12: it needs an IProjectAccessService over the same unit of
    // work, exactly as DI wires it per request.
    public static class TestServices
    {
        public static TaskService CreateTaskService(IConfiguration configuration, MyDbContext context, IProjectAccessService? projectAccess = null)
        {
            var unitOfWork = new UnitOfWork(context, new HttpContextAccessor());
            return new TaskService(configuration, unitOfWork, projectAccess ?? new ProjectAccessService(unitOfWork), NullLogger<TaskService>.Instance);
        }

        public static ProjectService CreateProjectService(MyDbContext context, IUserPresenceNotifier? presenceNotifier = null)
        {
            var unitOfWork = new UnitOfWork(context, new HttpContextAccessor());
            return new ProjectService(NullLogger<ProjectService>.Instance, unitOfWork, new ProjectAccessService(unitOfWork), presenceNotifier ?? new RecordingPresenceNotifier());
        }
    }

    // Records presence revocations instead of aborting hub connections.
    public sealed class RecordingPresenceNotifier : IUserPresenceNotifier
    {
        public List<(long UserId, long ProjectId)> Revoked { get; } = [];

        public void NotifyDeactivated(long userId)
        {
        }

        public void NotifyProjectAccessRevoked(long userId, long projectId) => Revoked.Add((userId, projectId));
    }

    // Grants project Manager access to any task or project. Only for tests
    // that exercise a mechanism behind the access check (e.g. an FK failure
    // caused by an actor id that does not exist, which a real membership
    // check would stop first).
    public sealed class GrantAllProjectAccess : IProjectAccessService
    {
        public Task<ProjectAccess?> ForProject(long projectId, long userId) =>
            Task.FromResult<ProjectAccess?>(new ProjectAccess(projectId, ProjectRole.Manager));

        public Task<ProjectAccess?> ForTask(long taskId, long userId, bool includeDeleted = false) =>
            Task.FromResult<ProjectAccess?>(new ProjectAccess(TaskFlow.Common.Constants.ProjectConstants.DefaultProjectId, ProjectRole.Manager));

        public Task<IReadOnlyDictionary<long, ProjectAccess>> ForMyProjects(long userId) =>
            Task.FromResult<IReadOnlyDictionary<long, ProjectAccess>>(new Dictionary<long, ProjectAccess>());
    }
}
