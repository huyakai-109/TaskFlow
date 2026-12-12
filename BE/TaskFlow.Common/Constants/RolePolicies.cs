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

            // f12 R2 / ADR 0011: Admin is account administration only. Ids 1-14 and
            // 16-18 (Members.*, ManageReports, every Tasks.*, ViewReports,
            // ExportReports, ReviewTasks) were removed by RemoveAdminProjectPermissions
            // and stay retired: never reuse them. Fixed ids, never positional.
            public static readonly (int Id, string Permission)[] SeededClaims =
            [
                (15, Permissions.Users.ManageUsers),
            ];

            public static readonly string[] AllowedPermissions = [.. SeededClaims.Select(c => c.Permission)];
        }

        public static class Manager
        {
            public const long Id = 3;
            public const string Name = "Manager";
            public const string DisplayName = "Manager";

            // Fixed seed ids (f12 §8.1): a removed permission keeps its id retired,
            // it is never reused, and later rows never renumber.
            public static readonly (int Id, string Permission)[] SeededClaims =
            [
                (1001, Permissions.Members.ViewMembers),
                (1002, Permissions.Members.CreateMembers),
                (1003, Permissions.Members.DeleteMembers),
                (1004, Permissions.Members.UpdateMembers),
                (1005, Permissions.Reports.ManageReports),
                (1006, Permissions.Tasks.ViewTasks),
                (1007, Permissions.Tasks.CreateTasks),
                (1008, Permissions.Tasks.UpdateTasks),
                (1009, Permissions.Tasks.MoveTasks),
                (1010, Permissions.Tasks.AssignTasks),
                (1011, Permissions.Tasks.DeleteTasks),
                (1012, Permissions.Tasks.ReopenTasks),
                (1013, Permissions.Tasks.PlanTasks),
                (1014, Permissions.Tasks.AssignAnyone),

                // Appended at the end -> 1015, 1016.
                (1015, Permissions.Reports.ViewReports),
                (1016, Permissions.Reports.ExportReports),

                // ADR 0009 / f11 M2: appended at the end -> 1017.
                (1017, Permissions.Tasks.ReviewTasks),

                // f12 §8.2 M1 (AddProjects): system Manager may create projects.
                (1018, Permissions.Projects.CreateProjects),
            ];

            public static readonly string[] AllowedPermissions = [.. SeededClaims.Select(c => c.Permission)];
        }

        public static class Member
        {
            public const long Id = 4;
            public const string Name = "Member";
            public const string DisplayName = "Member";

            // Fixed seed ids (f12 §8.1): a removed permission keeps its id retired,
            // it is never reused, and later rows never renumber.
            public static readonly (int Id, string Permission)[] SeededClaims =
            [
                (2001, Permissions.Tasks.ViewTasks),
                (2002, Permissions.Tasks.CreateTasks),
                (2003, Permissions.Tasks.UpdateTasks),
                (2004, Permissions.Tasks.MoveTasks),
                (2005, Permissions.Tasks.AssignTasks),

                // ADR 0009 / f11 M2: appended at the end -> 2006.
                (2006, Permissions.Tasks.ReviewTasks),
            ];

            public static readonly string[] AllowedPermissions = [.. SeededClaims.Select(c => c.Permission)];
        }
    }
}
