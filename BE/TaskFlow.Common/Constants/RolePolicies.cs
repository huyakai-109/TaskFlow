namespace TaskFlow.Common.Constants
{
    public static class RolePolicies
    {
        public const string ClaimType = "RolePolicy";

        public static class Admin
        {
            public const long Id = 1;
            public const string Name = "Admin";
            public const string DisplayName = "Admin";

            public static readonly string[] AllowedPermissions =
            [
                Permissions.Members.ViewMembers,
                Permissions.Members.CreateMembers,
                Permissions.Members.DeleteMembers,
                Permissions.Members.UpdateMembers,
                Permissions.Reports.ManageReports,
                Permissions.Tasks.ViewTasks,
                Permissions.Tasks.CreateTasks,
                Permissions.Tasks.UpdateTasks,
                Permissions.Tasks.MoveTasks,
                Permissions.Tasks.AssignTasks,
                Permissions.Tasks.DeleteTasks,
                Permissions.Tasks.ReopenTasks,
                Permissions.Tasks.PlanTasks,
                Permissions.Tasks.AssignAnyone,
                Permissions.Users.ManageUsers,

                // f09-reports.md "Data model / migration" AddReportPermissions:
                // appended at the end (seed ids are positional) -> 16, 17.
                Permissions.Reports.ViewReports,
                Permissions.Reports.ExportReports,

                // ADR 0009 / f11 M2: appended at the end -> 18.
                Permissions.Tasks.ReviewTasks,
            ];
        }

        public static class Manager
        {
            public const long Id = 3;
            public const string Name = "Manager";
            public const string DisplayName = "Manager";

            public static readonly string[] AllowedPermissions =
            [
                  Permissions.Members.ViewMembers,
                Permissions.Members.CreateMembers,
                Permissions.Members.DeleteMembers,
                Permissions.Members.UpdateMembers,
                Permissions.Reports.ManageReports,
                Permissions.Tasks.ViewTasks,
                Permissions.Tasks.CreateTasks,
                Permissions.Tasks.UpdateTasks,
                Permissions.Tasks.MoveTasks,
                Permissions.Tasks.AssignTasks,
                Permissions.Tasks.DeleteTasks,
                Permissions.Tasks.ReopenTasks,
                Permissions.Tasks.PlanTasks,
                Permissions.Tasks.AssignAnyone,

                // Appended at the end -> 1015, 1016.
                Permissions.Reports.ViewReports,
                Permissions.Reports.ExportReports,

                // ADR 0009 / f11 M2: appended at the end -> 1017.
                Permissions.Tasks.ReviewTasks,
            ];
        }

        public static class Member
        {
            public const long Id = 4;
            public const string Name = "Member";
            public const string DisplayName = "Member";

            public static readonly string[] AllowedPermissions =
            [
                Permissions.Tasks.ViewTasks,
                Permissions.Tasks.CreateTasks,
                Permissions.Tasks.UpdateTasks,
                Permissions.Tasks.MoveTasks,
                Permissions.Tasks.AssignTasks,

                // ADR 0009 / f11 M2: appended at the end -> 2006.
                Permissions.Tasks.ReviewTasks,
            ];
        }
    }
}
