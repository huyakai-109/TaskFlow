using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using TaskFlow.Common.Enums;
using TaskFlow.DataAccess.IEntities;

namespace TaskFlow.DataAccess.Entities
{
    // "Task" collides with System.Threading.Tasks.Task, reachable through
    // ImplicitUsings - table is "Tasks", entity is TaskItem.
    [Table("Tasks")]
    public class TaskItem : BaseEntity, IIsDeletedEntity
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public long Id { get; set; }

        public string Title { get; set; }

        public string Description { get; set; }

        public TaskWorkflowStatus Status { get; set; }

        public TaskPriority Priority { get; set; }

        public long? AssigneeId { get; set; }

        // ADR 0009 / f11 R1, R5: set only by Take review; non-null only in
        // Review/Done; never equal to AssigneeId while in Review (assignment
        // is locked there - A3). No backfill (R7).
        public long? ReviewerId { get; set; }

        // ADR 0010 / f11 Amendment A1: set only by Finish review; invariant
        // ReviewCompletedAt != null => ReviewerId != null && Status in
        // {Review, Done} (R5(c), enforced in TaskService - no DB check
        // constraint). Cleared by Send back, Step off and Reopen; kept by
        // Review->Done.
        public DateTimeOffset? ReviewCompletedAt { get; set; }

        public DateOnly? DueDate { get; set; }

        public DateTimeOffset? CompletedAt { get; set; }

        public bool IsOverdue { get; set; }

        public Guid Version { get; set; }

        // f12 R17 / §8.2: nullable only between M1 (AddProjects) and M3
        // (RequireTaskProjectId), which makes it NOT NULL with its FK and
        // index once M2 has backfilled every row.
        public long? ProjectId { get; set; }

        public bool IsDeleted { get; set; }
    }
}
