using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using TaskFlow.Common.Enums;
using TaskFlow.DataAccess.IEntities;

namespace TaskFlow.DataAccess.Entities
{
    // ADR 0009 / f11 R8-R13 (Gate 2, time log). M1b.
    [Table("TimeEntries")]
    public class TimeEntry : BaseEntity, IIsDeletedEntity
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public long Id { get; set; }

        public long TaskId { get; set; }

        public long UserId { get; set; }

        public TimeEntryKind Kind { get; set; }

        public int Minutes { get; set; }

        public DateOnly WorkedOn { get; set; }

        public string Note { get; set; }

        public Guid Version { get; set; }

        public bool IsDeleted { get; set; }
    }
}
