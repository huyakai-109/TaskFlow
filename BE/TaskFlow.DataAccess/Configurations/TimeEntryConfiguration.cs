using TaskFlow.Common.Constants;
using TaskFlow.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace TaskFlow.DataAccess.Configurations
{
    public class TimeEntryConfiguration : IEntityTypeConfiguration<TimeEntry>
    {
        public void Configure(EntityTypeBuilder<TimeEntry> builder)
        {
            builder.Property(e => e.Note).HasMaxLength(TimeEntryRules.NoteMaxLength);
            builder.Property(e => e.Version).IsConcurrencyToken();

            builder.HasCheckConstraint(
                "CK_TimeEntries_Minutes",
                $"Minutes BETWEEN {TimeEntryRules.MinMinutesPerEntry} AND {TimeEntryRules.MaxMinutesPerEntry}");

            // No navigation property, same reasoning as TaskHistoryConfiguration:
            // a required navigation from this unfiltered-by-task dependent to
            // the filtered TaskItem would hide a deleted task's entries,
            // which R13 forbids. Reads use explicit joins.
            builder
                .HasOne<TaskItem>()
                .WithMany()
                .HasForeignKey(e => e.TaskId)
                .OnDelete(DeleteBehavior.Restrict);

            builder
                .HasOne<Entities.User>()
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            // Query filter (soft delete + project membership through the task):
            // declared in MyDbContext.ApplyProjectScopeFilters (f12 §4.2).

            // IsDeleted leads both composites - MySQL has no filtered
            // indexes, so the query filter appends "IsDeleted = 0" to every
            // read.
            builder.HasIndex(e => new { e.IsDeleted, e.TaskId, e.WorkedOn })
                .HasDatabaseName("IX_TimeEntries_IsDeleted_TaskId_WorkedOn");

            // R10 daily cap query; future Reports.
            builder.HasIndex(e => new { e.IsDeleted, e.UserId, e.WorkedOn })
                .HasDatabaseName("IX_TimeEntries_IsDeleted_UserId_WorkedOn");
        }
    }
}
