using TaskFlow.Common.Enums;

namespace TaskFlow.Common.Constants
{
    // f12 §2 / ADR 0011 §3: what a project role may do inside its project,
    // kept beside RolePolicies. Uses the existing permission names so the
    // service rules read the same as when they came from the token. These
    // strings never go into a token: IProjectAccessService reads the role
    // from ProjectMembers on every request.
    public static class ProjectRolePolicies
    {
        public static readonly string[] Member =
        [
            Permissions.Tasks.ViewTasks,
            Permissions.Tasks.CreateTasks,
            Permissions.Tasks.UpdateTasks,
            Permissions.Tasks.MoveTasks,
            Permissions.Tasks.AssignTasks,
            Permissions.Tasks.ReviewTasks,
        ];

        public static readonly string[] Manager =
        [
            .. Member,
            Permissions.Tasks.PlanTasks,
            Permissions.Tasks.AssignAnyone,
            Permissions.Tasks.DeleteTasks,
            Permissions.Tasks.ReopenTasks,
            Permissions.Reports.ViewReports,
            Permissions.Reports.ExportReports,
            Permissions.Projects.ManageProjectMembers,
        ];

        public static string[] For(ProjectRole role) => role switch
        {
            ProjectRole.Manager => Manager,
            ProjectRole.Member => Member,
            _ => [],
        };
    }
}
