using Microsoft.EntityFrameworkCore;
using TaskFlow.DataAccess.Entities;

namespace TaskFlow.Tests.Fixtures
{
    // Two "real database failure" tests make the history row's ActorUserId FK
    // fail on write by hard-deleting the acting user while their JWT is still
    // valid. f12 PR2: ProjectMembers.UserId (ON DELETE RESTRICT) now blocks
    // that delete, and removing the membership first would turn the request
    // into a not-found before it writes anything. So the user row alone is
    // deleted with foreign-key checks off for this one session; the
    // membership row stays (the access check passes) until the test removes
    // it again with RemoveDanglingMembershipsAsync.
    public static class TestUsers
    {
        public static async Task HardDeleteKeepingMembershipAsync(DatabaseFixture fixture, long userId)
        {
            await using var context = fixture.CreateContext();
            context.RemoveRange(context.Set<UserRole>().Where(ur => ur.UserId == userId));
            context.RemoveRange(context.Set<UserToken>().Where(t => t.UserId == userId));
            await context.SaveChangesAsync();

            await context.Database.OpenConnectionAsync();
            try
            {
                await context.Database.ExecuteSqlRawAsync("SET FOREIGN_KEY_CHECKS = 0");
                await context.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM `Users` WHERE `Id` = {userId}");
            }
            finally
            {
                await context.Database.ExecuteSqlRawAsync("SET FOREIGN_KEY_CHECKS = 1");
                await context.Database.CloseConnectionAsync();
            }
        }

        public static async Task RemoveDanglingMembershipsAsync(DatabaseFixture fixture, long userId)
        {
            await using var context = fixture.CreateContext();
            await context.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM `ProjectMembers` WHERE `UserId` = {userId}");
        }
    }
}
