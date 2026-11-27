namespace TaskFlow.Common.Constants.Messages
{
    // One file per controller (f01-workflow.md T3 convention). ADR 0009 /
    // f11 "Error codes": groups and order as listed there.
    public static class TimeEntryControllerMS
    {
        public struct GetList
        {
            public const string TaskNotFound = "TimeEntry.GetList.TaskNotFound";
            public const string Exception = "TimeEntry.GetList.Exception";
        }

        public struct GetSummary
        {
            public const string TaskNotFound = "TimeEntry.GetSummary.TaskNotFound";
            public const string Exception = "TimeEntry.GetSummary.Exception";
        }

        // Validation order: TaskNotFound -> StatusNotAllowed -> NotHolder ->
        // NotReviewer -> FutureDate -> TooOld -> BeforeTaskCreated ->
        // DailyLimitExceeded -> Conflict.
        public struct Create
        {
            public const string TaskNotFound = "TimeEntry.Create.TaskNotFound";
            public const string StatusNotAllowed = "TimeEntry.Create.StatusNotAllowed";
            public const string NotHolder = "TimeEntry.Create.NotHolder";
            public const string NotReviewer = "TimeEntry.Create.NotReviewer";
            public const string FutureDate = "TimeEntry.Create.FutureDate";
            public const string TooOld = "TimeEntry.Create.TooOld";
            public const string BeforeTaskCreated = "TimeEntry.Create.BeforeTaskCreated";
            public const string DailyLimitExceeded = "TimeEntry.Create.DailyLimitExceeded";
            public const string Conflict = "TimeEntry.Create.Conflict";
            public const string Exception = "TimeEntry.Create.Exception";
        }

        // Validation order: NotFound -> Conflict -> NotOwner ->
        // EditWindowClosed -> FutureDate -> TooOld -> BeforeTaskCreated ->
        // DailyLimitExceeded.
        public struct Update
        {
            public const string NotFound = "TimeEntry.Update.NotFound";
            public const string Conflict = "TimeEntry.Update.Conflict";
            public const string NotOwner = "TimeEntry.Update.NotOwner";
            public const string EditWindowClosed = "TimeEntry.Update.EditWindowClosed";
            public const string FutureDate = "TimeEntry.Update.FutureDate";
            public const string TooOld = "TimeEntry.Update.TooOld";
            public const string BeforeTaskCreated = "TimeEntry.Update.BeforeTaskCreated";
            public const string DailyLimitExceeded = "TimeEntry.Update.DailyLimitExceeded";
            public const string Exception = "TimeEntry.Update.Exception";
        }

        // Validation order: NotFound -> Conflict -> NotOwner ->
        // EditWindowClosed.
        public struct Delete
        {
            public const string NotFound = "TimeEntry.Delete.NotFound";
            public const string Conflict = "TimeEntry.Delete.Conflict";
            public const string NotOwner = "TimeEntry.Delete.NotOwner";
            public const string EditWindowClosed = "TimeEntry.Delete.EditWindowClosed";
            public const string Exception = "TimeEntry.Delete.Exception";
        }
    }
}
