using TaskFlow.Common.Enums;

namespace TaskFlow.Common.Constants.Messages
{
    // f04-audit.md T3: "message" is built on read from these templates, never
    // stored (D1). English only (MVP scope). Carries no raw exception text,
    // internal identifier or secret (AC24) - only the actor's display name,
    // the already-human structured values, and the reopen reason.
    //
    // StatusChanged and PriorityChanged values are already enum member names
    // (T2) - this class only adds the spacing InProgress needs for display.
    // AssigneeChanged stores user ids as text (T2); resolving those ids to a
    // display name needs a database lookup, so the caller (TaskHistoryService)
    // resolves them and passes the result in as fromAssigneeName/toAssigneeName.
    public static class TaskHistoryMessages
    {
        public static string Build(
            TaskHistoryEvent historyEvent,
            string? actorName,
            string? fromValue,
            string? toValue,
            string? reason,
            string? fromAssigneeName = null,
            string? toAssigneeName = null,
            // ADR 0010 / f11 Amendment A1: ReviewSteppedOff only. Whether the
            // stepping-off actor is the reviewer named in fromValue -
            // decided by the caller comparing ids (ActorUserId vs the parsed
            // FromValue), never by comparing display names, which are not
            // unique. Renamed from isSelfRelease.
            bool isSelfStepOff = false,
            // ADR 0010 / f11 Amendment A1 "Names": ReviewSteppedOff only -
            // the stepped-off reviewer's resolved label, used only when the
            // actor is someone else (fromAssigneeName carries the same
            // value and is kept for ReviewTaken/ReviewCompleted's To - A1
            // stops passing the reviewer through fromAssigneeName for
            // ReviewSteppedOff, using this parameter instead).
            string? reviewerName = null)
        {
            var actor = actorName ?? "System";

            return historyEvent switch
            {
                TaskHistoryEvent.Created => $"{actor} created the task",
                TaskHistoryEvent.StatusChanged => $"{actor} moved the task from {DisplayStatus(fromValue)} to {DisplayStatus(toValue)}",
                TaskHistoryEvent.AssigneeChanged => $"{actor} reassigned the task from {DisplayAssignee(fromAssigneeName)} to {DisplayAssignee(toAssigneeName)}",
                TaskHistoryEvent.PriorityChanged => $"{actor} changed the priority from {fromValue} to {toValue}",
                TaskHistoryEvent.DueDateChanged => $"{actor} changed the due date from {DisplayDate(fromValue)} to {DisplayDate(toValue)}",
                TaskHistoryEvent.Reopened => string.IsNullOrEmpty(reason)
                    ? $"{actor} reopened the task"
                    : $"{actor} reopened the task: {reason}",
                TaskHistoryEvent.OverdueMarked => $"{actor} flagged the task as overdue",
                TaskHistoryEvent.Deleted => $"{actor} deleted the task",

                // ADR 0009 / f11 "History event shapes": ToValue/FromValue
                // carry reviewer user ids as text (same convention as
                // AssigneeChanged, T2); the caller (TaskHistoryService)
                // resolves them to display names.
                TaskHistoryEvent.ReviewTaken => $"{actor} took the review",
                TaskHistoryEvent.ReviewSteppedOff => BuildReviewSteppedOff(actor, reason, reviewerName, isSelfStepOff),

                // ADR 0010 / f11 Amendment A1 decision 1.
                TaskHistoryEvent.ReviewCompleted => $"{actor} finished the review",

                // ADR 0009 / f11 R12, "History event shapes": From/ToValue
                // carry the pipe-separated entry snapshot
                // "{id}|{userId}|{kind}|{minutes}|{workedOn:yyyy-MM-dd}" (T2
                // convention - no display name resolution needed, the owner
                // is not named in the message). Reason carries the note.
                TaskHistoryEvent.TimeLogged => string.IsNullOrEmpty(reason)
                    ? $"{actor} logged {BuildLoggedPhrase(toValue)}"
                    : $"{actor} logged {BuildLoggedPhrase(toValue)}: {reason}",
                TaskHistoryEvent.TimeEntryEdited => $"{actor} changed a time entry from {BuildEntrySummary(fromValue)} to {BuildEntrySummary(toValue)}",
                TaskHistoryEvent.TimeEntryDeleted => $"{actor} deleted a time entry: {BuildEntrySummary(fromValue)}",
                _ => $"{actor} updated the task",
            };
        }

        // "1h 30m of work for 2026-11-20".
        private static string BuildLoggedPhrase(string? value)
        {
            var entry = ParseTimeEntryValue(value);
            return $"{FormatDuration(entry.Minutes)} of {entry.Kind} for {entry.WorkedOn}";
        }

        // "1h 30m work on 2026-11-20".
        private static string BuildEntrySummary(string? value)
        {
            var entry = ParseTimeEntryValue(value);
            return $"{FormatDuration(entry.Minutes)} {entry.Kind} on {entry.WorkedOn}";
        }

        // f11 R8a display rule reused for history: "{h}h {m}m", omitting a
        // zero part (totals of 0 render "0m", not reachable here since
        // TimeEntryRules.MinMinutesPerEntry is 1).
        private static string FormatDuration(int minutes)
        {
            var hours = minutes / 60;
            var remainder = minutes % 60;

            if (hours > 0 && remainder > 0)
            {
                return $"{hours}h {remainder}m";
            }

            if (hours > 0)
            {
                return $"{hours}h";
            }

            return $"{remainder}m";
        }

        private static (int Minutes, string Kind, string WorkedOn) ParseTimeEntryValue(string? value)
        {
            // Defensive only: every value is written by TimeEntryService in
            // this exact shape (R12); a malformed row still renders instead
            // of throwing on read.
            var parts = (value ?? string.Empty).Split('|');
            if (parts.Length != 5
                || !int.TryParse(parts[2], out var kindValue)
                || !int.TryParse(parts[3], out var minutes))
            {
                return (0, "unknown", "unknown date");
            }

            var kind = ((TimeEntryKind)kindValue).ToString().ToLowerInvariant();
            return (minutes, kind, parts[4]);
        }

        // f11 Amendment A1 "History event shapes": self-step-off has no
        // reason to show; a step-off of someone else's review names the
        // stepped-off reviewer (an unresolved reviewer renders as "an
        // unknown user", never "Unassigned", which is assignee-only). A
        // reason is required by the service for "other"; this message still
        // renders sensibly without one for a row seeded directly with a
        // blank reason (not reachable via the API).
        private static string BuildReviewSteppedOff(string actor, string? reason, string? reviewerName, bool isSelfStepOff)
        {
            if (isSelfStepOff)
            {
                return $"{actor} stepped off the review";
            }

            var reviewer = reviewerName ?? "an unknown user";
            return string.IsNullOrEmpty(reason)
                ? $"{actor} stepped {reviewer} off the review"
                : $"{actor} stepped {reviewer} off the review: {reason}";
        }

        private static string DisplayStatus(string? status)
        {
            return status switch
            {
                nameof(TaskWorkflowStatus.InProgress) => "In Progress",
                null => "none",
                _ => status,
            };
        }

        private static string DisplayDate(string? date)
        {
            return string.IsNullOrEmpty(date) ? "no due date" : date;
        }

        private static string DisplayAssignee(string? assigneeName)
        {
            return assigneeName ?? "Unassigned";
        }
    }
}
