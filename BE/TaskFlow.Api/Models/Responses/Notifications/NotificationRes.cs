using TaskFlow.Common.Enums;

namespace TaskFlow.Api.Models.Responses.Notifications
{
    public class NotificationRes
    {
        public long Id { get; set; }

        public long TaskId { get; set; }

        // f12 §3 / §6: additive - the task's project, for the bell's
        // project tag (one inbox across projects, §4.4).
        public long ProjectId { get; set; }

        public string ProjectName { get; set; } = string.Empty;

        public TaskNotificationEvent Event { get; set; }

        public bool IsRead { get; set; }

        public DateTimeOffset? ReadAt { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        public NotificationTaskRes Task { get; set; } = null!;

        public NotificationActorRes? Actor { get; set; }

        // ADR 0009 / f11: the reopen reason; null for every other event,
        // including legacy ReturnedForRework rows (AC22).
        public string? Reason { get; set; }
    }

    public class NotificationTaskRes
    {
        public long Id { get; set; }

        public string Title { get; set; } = string.Empty;
    }

    public class NotificationActorRes
    {
        public long Id { get; set; }

        public string UserName { get; set; } = string.Empty;
    }
}
