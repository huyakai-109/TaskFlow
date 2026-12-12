using TaskFlow.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace TaskFlow.DataAccess.Configurations
{
    public class ProjectMemberConfiguration : IEntityTypeConfiguration<ProjectMember>
    {
        public void Configure(EntityTypeBuilder<ProjectMember> builder)
        {
            // No navigation properties, matching TaskHistory/TimeEntry: reads
            // use explicit joins.
            builder
                .HasOne<Project>()
                .WithMany()
                .HasForeignKey(m => m.ProjectId)
                .OnDelete(DeleteBehavior.Restrict);

            builder
                .HasOne<Entities.User>()
                .WithMany()
                .HasForeignKey(m => m.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            // R7: a user appears at most once per project. Also the probe the
            // membership query filter runs per task row (ADR 0011
            // Consequences): EXISTS on (ProjectId, UserId).
            builder.HasIndex(m => new { m.ProjectId, m.UserId })
                .IsUnique()
                .HasDatabaseName("UX_ProjectMembers_ProjectId_UserId");

            // "My projects" and the R4 shares-a-project check, by user.
            builder.HasIndex(m => new { m.UserId, m.ProjectId })
                .HasDatabaseName("IX_ProjectMembers_UserId_ProjectId");
        }
    }
}
