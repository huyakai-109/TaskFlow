using TaskFlow.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace TaskFlow.DataAccess.Configurations
{
    public class ProjectHistoryConfiguration : IEntityTypeConfiguration<ProjectHistory>
    {
        public void Configure(EntityTypeBuilder<ProjectHistory> builder)
        {
            builder.Property(h => h.FromValue).HasMaxLength(100);
            builder.Property(h => h.ToValue).HasMaxLength(100);

            // No navigation properties, same reasoning as TaskHistoryConfiguration.
            builder
                .HasOne<Project>()
                .WithMany()
                .HasForeignKey(h => h.ProjectId)
                .OnDelete(DeleteBehavior.Restrict);

            builder
                .HasOne<Entities.User>()
                .WithMany()
                .HasForeignKey(h => h.ActorUserId)
                .OnDelete(DeleteBehavior.Restrict);

            builder
                .HasOne<Entities.User>()
                .WithMany()
                .HasForeignKey(h => h.SubjectUserId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasIndex(h => new { h.ProjectId, h.Id })
                .HasDatabaseName("IX_ProjectHistories_ProjectId_Id");
        }
    }
}
