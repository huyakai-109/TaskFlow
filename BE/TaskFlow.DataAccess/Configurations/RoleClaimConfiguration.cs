using TaskFlow.Common.Constants;
using TaskFlow.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace TaskFlow.DataAccess.Configurations
{
    public class RoleClaimConfiguration : IEntityTypeConfiguration<RoleClaim>
    {
        public void Configure(EntityTypeBuilder<RoleClaim> builder)
        {
            builder.HasKey(roleClaim => roleClaim.Id).HasName("RoleClaimId");

            builder
                .HasOne(roleClaim => roleClaim.Role)
                .WithMany(role => role.RoleClaims)
                .HasForeignKey(roleClaim => roleClaim.RoleId);

            // Each row's id is fixed in RolePolicies.<Role>.SeededClaims, so removing a permission
            // deletes only its own row and never renumbers another (f12 §8.1).
            SeedRole(builder, RolePolicies.Admin.Id, RolePolicies.Admin.SeededClaims);
            SeedRole(builder, RolePolicies.Manager.Id, RolePolicies.Manager.SeededClaims);
            SeedRole(builder, RolePolicies.Member.Id, RolePolicies.Member.SeededClaims);
        }

        private static void SeedRole(EntityTypeBuilder<RoleClaim> builder, long roleId, (int Id, string Permission)[] claims)
        {
            foreach (var (id, claimValue) in claims)
            {
                builder.HasData([CreateRoleClaim(id, roleId, claimValue)]);
            }
        }

        private static RoleClaim CreateRoleClaim(int id, long roleId, string claimValue) => new()
        {
            Id = id,
            RoleId = roleId,
            ClaimType = RolePolicies.ClaimType,
            ClaimValue = claimValue,
            CreatedAt = new DateTime(2024, 7, 12, 0, 0, 0, 0, DateTimeKind.Utc).AddTicks(8363),
            UpdatedAt = new DateTime(2024, 7, 12, 0, 0, 0, 0, DateTimeKind.Utc).AddTicks(8363),
            CreatedBy = 1,
            UpdatedBy = 1,
        };
    }
}
