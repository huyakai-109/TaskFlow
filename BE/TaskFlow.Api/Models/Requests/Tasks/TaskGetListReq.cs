using System.ComponentModel.DataAnnotations;
using TaskFlow.Common.Constants;
using TaskFlow.Common.Enums;

namespace TaskFlow.Api.Models.Requests.Tasks
{
    // f01-workflow.md T5 endpoint 4: page 2+ of one column, same paging
    // vocabulary (start = 1-based page number, length = page size) as every
    // other list.
    public class TaskGetListReq
    {
        [EnumDataType(typeof(TaskWorkflowStatus))]
        public TaskWorkflowStatus? Status { get; set; }

        // f05-overdue.md T8: optional, absent = no filter.
        public bool? IsOverdue { get; set; }

        // f10-read-models-and-sort.md Section 2: composes with status/
        // isOverdue/sort; My tasks uses this instead of board-cache filtering.
        public long? AssigneeId { get; set; }

        // ADR 0009 / f11 R15, AC20: the derived "waiting for review" queue -
        // empty when the caller lacks ReviewTasks, or when a status other
        // than Review is also given.
        public bool? ReviewQueue { get; set; }

        // f11 AC21: "Your reviews" - filters on the current reviewer.
        [Range(1, long.MaxValue)]
        public long? ReviewerId { get; set; }

        // f12 §3 / AC17: optional; a project the caller is not a member of
        // gives an empty page (the membership filter scopes every row).
        [Range(1, long.MaxValue)]
        public long? ProjectId { get; set; }

        [EnumDataType(typeof(TaskSortOrder))]
        public TaskSortOrder Sort { get; set; } = TaskSortOrder.Priority;

        public int Start { get; set; } = GlobalConstants.PageConfig.Start;

        public int Length { get; set; } = GlobalConstants.PageConfig.Length;
    }
}
