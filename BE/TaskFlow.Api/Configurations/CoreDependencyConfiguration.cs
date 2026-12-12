using TaskFlow.BusinessLogic.ApiClient;
using TaskFlow.BusinessLogic.Cache;
using TaskFlow.BusinessLogic.Schedulers;
using TaskFlow.BusinessLogic.Services;
using TaskFlow.BusinessLogic.Storage;
using TaskFlow.Api.Scoping;
using TaskFlow.DataAccess.Scoping;
using TaskFlow.Repositories.UoW;

namespace TaskFlow.Api.Configurations
{
    public static class CoreDependencyConfiguration
    {
        // skipQuartz: the "Testing" host (WebApplicationFactory) must never touch
        // the real Quartz scheduler or the "quartz" database.
        public static void AddCoreDependencies(this IServiceCollection collection, IConfiguration configuration, bool skipQuartz = false)
        {
            collection.AddHttpContextAccessor();
            collection.AddDataScope();
            collection.AddServices();
            collection.AddUnitOfWork(configuration);
            collection.AddCacheService(configuration);

            collection.AddApiClient();
            if (!skipQuartz)
            {
                collection.AddQuartzScheduler(configuration);
            }

            collection.AddStorage(configuration);
        }

        // f12 §4.2: one HttpDataScope per DI scope, seen by MyDbContext as
        // IDataScope and by jobs and the presence hub as IDataScopeOverride.
        private static void AddDataScope(this IServiceCollection collection)
        {
            collection.AddScoped<HttpDataScope>();
            collection.AddScoped<IDataScope>(sp => sp.GetRequiredService<HttpDataScope>());
            collection.AddScoped<IDataScopeOverride>(sp => sp.GetRequiredService<HttpDataScope>());
        }

        private static void AddServices(this IServiceCollection collection)
        {
            collection.AddScoped<IProjectAccessService, ProjectAccessService>();
            collection.AddScoped<IProjectService, ProjectService>();
            collection.AddScoped<IAuthService, AuthService>();
            collection.AddScoped<IExampleService, ExampleService>();
            collection.AddScoped<ITaskService, TaskService>();
            collection.AddScoped<ITaskHistoryService, TaskHistoryService>();
            collection.AddScoped<ITaskOverdueScanService, TaskOverdueScanService>();
            collection.AddScoped<INotificationService, NotificationService>();
            collection.AddScoped<IUserService, UserService>();
            collection.AddScoped<IProfileService, ProfileService>();
            collection.AddScoped<IWorkflowService, WorkflowService>();
            collection.AddScoped<IReportService, ReportService>();
            collection.AddScoped<ITimeEntryService, TimeEntryService>();
        }
    }
}
