using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using TaskFlow.Common.Enums;

namespace TaskFlow.DataAccess.Entities
{
    // f12 R7 / ADR 0011 §1: the project role lives here and is read from the
    // database on every request - never put in a token. Removal deletes the
    // row (ProjectHistories keeps the record), so no IIsDeletedEntity.
    [Table("ProjectMembers")]
    public class ProjectMember : BaseEntity
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public long Id { get; set; }

        public long ProjectId { get; set; }

        public long UserId { get; set; }

        public ProjectRole Role { get; set; }
    }
}
