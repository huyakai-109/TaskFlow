using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using TaskFlow.DataAccess.IEntities;

namespace TaskFlow.DataAccess.Entities
{
    // f12 §7 / ADR 0011. Soft-deletable so a future delete is soft; F12 has
    // no endpoint that deletes a project. Version is the concurrency token
    // bumped by every membership change (R10, kit Recipe 14).
    [Table("Projects")]
    public class Project : BaseEntity, IIsDeletedEntity
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public long Id { get; set; }

        public string Name { get; set; }

        public string Description { get; set; }

        public Guid Version { get; set; }

        public bool IsDeleted { get; set; }
    }
}
