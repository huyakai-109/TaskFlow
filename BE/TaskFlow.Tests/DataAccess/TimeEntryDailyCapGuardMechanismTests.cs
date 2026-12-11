using Microsoft.EntityFrameworkCore;
using TaskFlow.Common.Constants;
using TaskFlow.Common.Enums;
using TaskFlow.DataAccess.DbContexts;
using TaskFlow.DataAccess.Entities;
using TaskFlow.Tests.Fixtures;

namespace TaskFlow.Tests.DataAccess
{
    // Review finding on f11 Gate 2 (commit 7cbc9b3): TimeEntryService.Create/
    // Update read the day's existing total (R10 cap) before loading and
    // bumping the owner User's ConcurrencyStamp, so the optimistic lock
    // captures its "original value" too late to cover the read-then-write -
    // a concurrent writer can commit in between without being caught.
    //
    // This test does NOT call TimeEntryService.Create/Update. There is no
    // seam anywhere in this codebase to pause a service call mid-flight
    // without timing, and adding one purely for this test was judged too
    // invasive to force (confirmed with the reviewer). Instead it drives two
    // raw DbContexts through the exact sequence of EF operations the service
    // performs - load owner -> sum the day -> bump ConcurrencyStamp -> insert
    // -> SaveChangesAsync - and has the test code itself force writer B's
    // whole cycle to run and commit strictly between writer A's owner-load
    // and writer A's save. This is deterministic (no race, no timing
    // dependency): it proves the EF-level guard mechanism the fix relies on,
    // not the service's own code path.
    [Collection(DatabaseCollection.Name)]
    public class TimeEntryDailyCapGuardMechanismTests : IAsyncLifetime
    {
        private const int Cap = 960;

        private readonly DatabaseFixture _fixture;
        private long _taskId;
        private long _userId;
        private readonly DateOnly _workedOn = new(2026, 12, 1);

        public TimeEntryDailyCapGuardMechanismTests(DatabaseFixture fixture)
        {
            _fixture = fixture;
        }

        public async Task InitializeAsync()
        {
            await _fixture.ResetTablesAsync("TimeEntries", "TaskHistories", "TaskNotifications", "Tasks");

            await using var context = _fixture.CreateContext();

            var task = new TaskItem
            {
                ProjectId = ProjectConstants.DefaultProjectId,
                Title = "Daily cap guard mechanism test task",
                Status = TaskWorkflowStatus.InProgress,
                Priority = TaskPriority.Normal,
                Version = Guid.NewGuid(),
            };
            context.Add(task);

            var user = new User
            {
                UserName = $"capguard-{Guid.NewGuid():N}",
                Email = $"capguard-{Guid.NewGuid():N}@taskflow.test",
                EmailConfirmed = true,
                LockoutEnabled = true,
                DisplayName = "Cap Guard Test User",
            };
            context.Add(user);

            await context.SaveChangesAsync();

            _taskId = task.Id;
            _userId = user.Id;
        }

        public Task DisposeAsync() => Task.CompletedTask;

        [Fact]
        public async Task FixedOrder_LoadOwnerBeforeSum_RejectsTheLoserAndNeverExceedsCap()
        {
            // Arrange - writer A starts its cycle in the FIXED order: load
            // owner (captures the ConcurrencyStamp's original value) first,
            // then read the day's sum.
            await using var contextA = _fixture.CreateContext();
            var ownerA = await contextA.Set<User>().SingleAsync(u => u.Id == _userId);
            var sumA = await SumMinutesForDay(contextA, _userId, _workedOn);
            Assert.True(sumA + 500 <= Cap, "writer A's own check should pass against the pre-race total");

            // Act - writer B runs its ENTIRE cycle, start to commit, strictly
            // between A's owner load and A's save.
            await using var contextB = _fixture.CreateContext();
            var bResult = await RunFullWriterCycleAsync(contextB, _userId, _taskId, _workedOn, 500);
            Assert.True(bResult.Committed, "writer B should be the first to commit and should succeed");

            // Writer A resumes: bump the stamp it already holds, insert its
            // entry, save.
            ownerA.ConcurrencyStamp = Guid.NewGuid().ToString();
            contextA.Add(NewEntry(_userId, _taskId, _workedOn, 500));

            var threwConflict = false;
            try
            {
                await contextA.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                threwConflict = true;
            }

            // Assert - the fixed order catches the race: A's save is
            // rejected, and the day's total never exceeds the cap.
            Assert.True(threwConflict, "writer A's save should fail with a concurrency conflict under the fixed load-before-sum order");

            await using var assertContext = _fixture.CreateContext();
            var total = await SumMinutesForDay(assertContext, _userId, _workedOn);
            Assert.True(total <= Cap, $"day total {total} must never exceed {Cap}");
            Assert.Equal(500, total);
        }

        [Fact]
        public async Task BuggyOrder_SumBeforeOwnerLoad_LetsTheLoserThroughAndExceedsCap()
        {
            // Arrange - writer A starts its cycle in the BUGGY order (as it
            // was before the fix): read the day's sum FIRST, and only load
            // the owner afterwards.
            await using var contextA = _fixture.CreateContext();
            var sumA = await SumMinutesForDay(contextA, _userId, _workedOn);
            Assert.True(sumA + 500 <= Cap, "writer A's own check passes against the pre-race total, same as the fixed-order test");

            // Act - writer B again runs its entire cycle to completion in
            // between A's two reads.
            await using var contextB = _fixture.CreateContext();
            var bResult = await RunFullWriterCycleAsync(contextB, _userId, _taskId, _workedOn, 500);
            Assert.True(bResult.Committed, "writer B should commit first");

            // Writer A now loads the owner - too late: it picks up the stamp
            // B already committed, so its own save's original value matches
            // the current row and no conflict is raised.
            var ownerA = await contextA.Set<User>().SingleAsync(u => u.Id == _userId);
            ownerA.ConcurrencyStamp = Guid.NewGuid().ToString();
            contextA.Add(NewEntry(_userId, _taskId, _workedOn, 500));

            var threwConflict = false;
            try
            {
                await contextA.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                threwConflict = true;
            }

            // Assert - this is the bug: no conflict is raised, and the two
            // writers' combined total blows past the cap (500 + 500 = 1000).
            Assert.False(threwConflict, "the buggy order lets writer A's save through undetected - demonstrating the race the fix closes");

            await using var assertContext = _fixture.CreateContext();
            var total = await SumMinutesForDay(assertContext, _userId, _workedOn);
            Assert.True(total > Cap, $"day total {total} should have exceeded {Cap} under the buggy order");
            Assert.Equal(1000, total);
        }

        // ---- Helpers ----

        // Reproduces the fixed service's sequence end-to-end for one writer:
        // load owner -> sum the day -> cap check -> bump stamp -> insert ->
        // save. Used to fully complete writer B's cycle inside the gap in
        // writer A's.
        private static async Task<(bool Committed, string? ErrorCode)> RunFullWriterCycleAsync(MyDbContext context, long userId, long taskId, DateOnly workedOn, int minutes)
        {
            var owner = await context.Set<User>().SingleAsync(u => u.Id == userId);
            var existingMinutes = await SumMinutesForDay(context, userId, workedOn);

            if (existingMinutes + minutes > Cap)
            {
                return (false, "DailyLimitExceeded");
            }

            owner.ConcurrencyStamp = Guid.NewGuid().ToString();
            context.Add(NewEntry(userId, taskId, workedOn, minutes));

            try
            {
                await context.SaveChangesAsync();
                return (true, null);
            }
            catch (DbUpdateConcurrencyException)
            {
                return (false, "Conflict");
            }
        }

        private static async Task<int> SumMinutesForDay(MyDbContext context, long userId, DateOnly workedOn)
        {
            return await context.Set<TimeEntry>()
                .Where(e => e.UserId == userId && e.WorkedOn == workedOn)
                .SumAsync(e => (int?)e.Minutes) ?? 0;
        }

        private static TimeEntry NewEntry(long userId, long taskId, DateOnly workedOn, int minutes)
        {
            return new TimeEntry
            {
                TaskId = taskId,
                UserId = userId,
                Kind = TimeEntryKind.Work,
                Minutes = minutes,
                WorkedOn = workedOn,
                Note = "mechanism test entry",
                Version = Guid.NewGuid(),
            };
        }
    }
}
