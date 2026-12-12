namespace TaskFlow.Common.Constants.Messages
{
    // f12 §3 (PR2). A non-member always gets the operation's *.NotFound code,
    // byte-identical to a missing id (R14); Access.Forbidden (HTTP 403) is
    // returned only once membership is established and the project role
    // lacks the permission (§4.1).
    public static class ProjectControllerMS
    {
        public struct Get
        {
            public const string NotFound = "Project.Get.NotFound";
            public const string Exception = "Project.Get.Exception";
        }

        public struct GetList
        {
            public const string Exception = "Project.GetList.Exception";
        }

        public struct Create
        {
            public const string Exception = "Project.Create.Exception";
        }

        public struct Update
        {
            public const string NotFound = "Project.Update.NotFound";
            public const string Conflict = "Project.Update.Conflict";
            public const string Exception = "Project.Update.Exception";
        }

        public struct Members
        {
            public const string NotFound = "Project.Members.NotFound";
            public const string MemberNotFound = "Project.Members.MemberNotFound";
            public const string UserNotEligible = "Project.Members.UserNotEligible";
            public const string AlreadyMember = "Project.Members.AlreadyMember";
            public const string LastManager = "Project.Members.LastManager";
            public const string Conflict = "Project.Members.Conflict";
            public const string Exception = "Project.Members.Exception";
        }

        public struct Access
        {
            public const string Forbidden = "Project.Access.Forbidden";
        }
    }
}
