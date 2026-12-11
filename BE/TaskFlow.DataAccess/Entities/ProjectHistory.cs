using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using TaskFlow.Common.Enums;

namespace TaskFlow.DataAccess.Entities
{
    // f12 §6 (Q10): append-only, write-only in F12, written in the same
    // commit as the change. ActorUserId null means System (the M2 backfill);
    // never inferred from CreatedBy, same rule as TaskHistory.
    [Table("ProjectHistories")]
    public class ProjectHistory : BaseEntity
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public long Id { get; set; }

        public long ProjectId { get; set; }

        public ProjectHistoryEvent Event { get; set; }

        public long? ActorUserId { get; set; }

        public long? SubjectUserId { get; set; }

        public string FromValue { get; set; }

        public string ToValue { get; set; }
    }
}
