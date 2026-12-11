using TaskFlow.Common.Constants;
using TaskFlow.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace TaskFlow.DataAccess.Configurations
{
    public class ProjectConfiguration : IEntityTypeConfiguration<Project>
    {
        public void Configure(EntityTypeBuilder<Project> builder)
        {
            // R5: names are not unique across the system - a uniqueness reply
            // would reveal another project - so there is deliberately no
            // unique index on Name.
            builder.Property(p => p.Name).HasMaxLength(ProjectConstants.NameMaxLength).IsRequired();
            builder.Property(p => p.Description).HasMaxLength(ProjectConstants.DescriptionMaxLength);
            builder.Property(p => p.Version).IsConcurrencyToken();
        }
    }
}
