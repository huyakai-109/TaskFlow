using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Api.Models.Responses.Auth;
using TaskFlow.Api.Models.Responses.Base;
using TaskFlow.Api.Models.Responses.Users;
using TaskFlow.Common.Constants.Messages;
using TaskFlow.DataAccess.Entities;
using TaskFlow.Tests.Fixtures;

namespace TaskFlow.Tests.Http
{
    // f12 PR1 G1-G3 (AC3, AC4, AC5): Admin's account list with lockout state,
    // and an unlock that clears the lockout without touching the password,
    // MustChangePassword, refresh tokens or the security stamp.
    // Lockout settings come from appsettings.json: 5 attempts, 60 minutes.
    [Collection(DatabaseCollection.Name)]
    public class AccountLockoutControllerTests : IClassFixture<TestWebApplicationFactory>, IAsyncLifetime
    {
        private const string TestPassword = "F12Pr1LockTest@12345";
        private const string WrongPassword = "Wrong-Password@99";
        private const string LockedOutMessage = "Your account has been locked out";

        private readonly TestWebApplicationFactory _factory;
        private readonly DatabaseFixture _dbFixture;

        public AccountLockoutControllerTests(TestWebApplicationFactory factory, DatabaseFixture dbFixture)
        {
            _factory = factory;
            _dbFixture = dbFixture;
        }

        public Task InitializeAsync() => Task.CompletedTask;

        public Task DisposeAsync() => Task.CompletedTask;

        // ---- GET users/accounts ----

        [Theory]
        [InlineData("Member")]
        [InlineData("Manager")]
        public async Task GetAccounts_Returns403_ForNonAdmins(string roleName)
        {
            var caller = await CreateUserAndLoginAsync(roleName);

            var response = await caller.Client.GetAsync("api/v1/users/accounts");

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        [Fact]
        public async Task GetAccounts_ListsEveryNonDeletedAccount_WithLockoutFields_OrderedByUserName()
        {
            var admin = await CreateUserAndLoginAsync("Admin");
            var member = await CreateUserAndLoginAsync("Member");
            var deleted = await CreateUserAndLoginAsync("Member");
            await using (var context = _dbFixture.CreateContext())
            {
                var row = await context.Set<User>().SingleAsync(u => u.Id == deleted.UserId);
                row.IsDeleted = true;
                await context.SaveChangesAsync();
            }

            var response = await admin.Client.GetAsync("api/v1/users/accounts");
            var body = await response.Content.ReadFromJsonAsync<ResultRes<List<UserAdminRes>>>();

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(body!.Success);
            var accounts = body.Result!;
            Assert.Equal(accounts.Select(a => a.UserName).Order(StringComparer.Ordinal), accounts.Select(a => a.UserName));
            Assert.DoesNotContain(accounts, a => a.Id == deleted.UserId);
            Assert.Contains(accounts, a => a.Id == admin.UserId && a.Role == "Admin");

            var entry = Assert.Single(accounts, a => a.Id == member.UserId);
            Assert.Equal(member.UserName, entry.UserName);
            Assert.Equal("Member", entry.Role);
            Assert.True(entry.IsActive);
            Assert.False(entry.IsLockedOut);
            Assert.Null(entry.LockoutEnd);
            Assert.Equal(0, entry.AccessFailedCount);
        }

        [Fact]
        public async Task GetAccounts_ListsADeactivatedUser_AsInactive()
        {
            var admin = await CreateUserAndLoginAsync("Admin");
            var target = await CreateUserAndLoginAsync("Member");
            await admin.Client.PutAsync($"api/v1/users/{target.UserId}/deactivate", null);

            var accounts = await GetAccountsAsync(admin.Client);

            var entry = Assert.Single(accounts, a => a.Id == target.UserId);
            Assert.False(entry.IsActive);
            Assert.NotNull(entry.DeactivatedAt);
        }

        [Fact]
        public async Task GetAccounts_ShowsTheFailedAttemptCount_BeforeTheAccountLocks()
        {
            var admin = await CreateUserAndLoginAsync("Admin");
            var target = await CreateUserAndLoginAsync("Member");

            await LoginAsync(target.UserName, WrongPassword);
            await LoginAsync(target.UserName, WrongPassword);

            var entry = Assert.Single(await GetAccountsAsync(admin.Client), a => a.Id == target.UserId);
            Assert.Equal(2, entry.AccessFailedCount);
            Assert.False(entry.IsLockedOut);
            Assert.Null(entry.LockoutEnd);
        }

        // ---- G3 / AC4: the lockout itself ----

        [Fact]
        public async Task FiveWrongPasswords_LockTheAccountFor60Minutes_AndTheCorrectPasswordIsThenRefusedAsLocked()
        {
            var admin = await CreateUserAndLoginAsync("Admin");
            var target = await CreateUserAndLoginAsync("Member");
            var before = DateTimeOffset.UtcNow;

            await LockOutAsync(target.UserName);
            var (status, body) = await LoginAsync(target.UserName, TestPassword);

            Assert.Equal(HttpStatusCode.BadRequest, status);
            Assert.Equal(LockedOutMessage, body!.Error);

            var entry = Assert.Single(await GetAccountsAsync(admin.Client), a => a.Id == target.UserId);
            Assert.True(entry.IsLockedOut);
            Assert.NotNull(entry.LockoutEnd);
            Assert.InRange(entry.LockoutEnd!.Value, before.AddMinutes(59), DateTimeOffset.UtcNow.AddMinutes(61));
        }

        // ---- PUT users/{id}/unlock ----

        [Theory]
        [InlineData("Member")]
        [InlineData("Manager")]
        public async Task Unlock_Returns403_ForNonAdmins(string roleName)
        {
            var caller = await CreateUserAndLoginAsync(roleName);
            var target = await CreateUserAndLoginAsync("Member");

            var response = await caller.Client.PutAsync($"api/v1/users/{target.UserId}/unlock", null);

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        [Fact]
        public async Task Unlock_ReturnsNotFound_ForAnUnknownId()
        {
            var admin = await CreateUserAndLoginAsync("Admin");

            var response = await admin.Client.PutAsync("api/v1/users/999999999/unlock", null);
            var body = await response.Content.ReadFromJsonAsync<ResultRes<UserAdminRes>>();

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(UserControllerMS.Unlock.NotFound, body!.ErrorCode);
        }

        [Fact]
        public async Task Unlock_LetsTheAccountLogInWithItsCurrentPassword_AndKeepsPasswordStampAndSessions()
        {
            var admin = await CreateUserAndLoginAsync("Admin");
            var target = await CreateUserAndLoginAsync("Member");
            await LockOutAsync(target.UserName);
            var beforeUnlock = await SnapshotAsync(target.UserId);

            var response = await admin.Client.PutAsync($"api/v1/users/{target.UserId}/unlock", null);
            var body = await response.Content.ReadFromJsonAsync<ResultRes<UserAdminRes>>();

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(body!.Success);
            Assert.False(body.Result!.IsLockedOut);
            Assert.Null(body.Result.LockoutEnd);
            Assert.Equal(0, body.Result.AccessFailedCount);

            var afterUnlock = await SnapshotAsync(target.UserId);
            Assert.Equal(beforeUnlock.PasswordHash, afterUnlock.PasswordHash);
            Assert.Equal(beforeUnlock.SecurityStamp, afterUnlock.SecurityStamp);
            Assert.Equal(beforeUnlock.MustChangePassword, afterUnlock.MustChangePassword);
            Assert.Equal(beforeUnlock.TokenRefreshValues, afterUnlock.TokenRefreshValues);
            Assert.NotEmpty(afterUnlock.TokenRefreshValues);

            var (status, _) = await LoginAsync(target.UserName, TestPassword);
            Assert.Equal(HttpStatusCode.OK, status);
        }

        [Fact]
        public async Task Unlock_KeepsMustChangePassword_WhenItWasSet()
        {
            var admin = await CreateUserAndLoginAsync("Admin");
            var target = await CreateUserAndLoginAsync("Member");
            await LockOutAsync(target.UserName);
            await using (var context = _dbFixture.CreateContext())
            {
                var row = await context.Set<User>().SingleAsync(u => u.Id == target.UserId);
                row.MustChangePassword = true;
                await context.SaveChangesAsync();
            }

            var response = await admin.Client.PutAsync($"api/v1/users/{target.UserId}/unlock", null);
            var body = await response.Content.ReadFromJsonAsync<ResultRes<UserAdminRes>>();

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(body!.Result!.MustChangePassword);
            Assert.True((await SnapshotAsync(target.UserId)).MustChangePassword);
        }

        [Fact]
        public async Task Unlock_SecondCall_IsANoOp_ThatReturnsSuccess()
        {
            var admin = await CreateUserAndLoginAsync("Admin");
            var target = await CreateUserAndLoginAsync("Member");
            await LockOutAsync(target.UserName);
            await admin.Client.PutAsync($"api/v1/users/{target.UserId}/unlock", null);
            var afterFirst = await SnapshotAsync(target.UserId);

            var response = await admin.Client.PutAsync($"api/v1/users/{target.UserId}/unlock", null);
            var body = await response.Content.ReadFromJsonAsync<ResultRes<UserAdminRes>>();

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(body!.Success);
            Assert.False(body.Result!.IsLockedOut);
            var afterSecond = await SnapshotAsync(target.UserId);
            Assert.Equal(afterFirst.UpdatedAt, afterSecond.UpdatedAt);
            Assert.Equal(afterFirst.ConcurrencyStamp, afterSecond.ConcurrencyStamp);
        }

        [Fact]
        public async Task Unlock_WorksOnAnAdminAccount()
        {
            var admin = await CreateUserAndLoginAsync("Admin");
            var otherAdmin = await CreateUserAndLoginAsync("Admin");
            await LockOutAsync(otherAdmin.UserName);

            var response = await admin.Client.PutAsync($"api/v1/users/{otherAdmin.UserId}/unlock", null);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var (status, _) = await LoginAsync(otherAdmin.UserName, TestPassword);
            Assert.Equal(HttpStatusCode.OK, status);
        }

        // ---- Helpers ----

        private async Task LockOutAsync(string userName)
        {
            for (var i = 0; i < 5; i++)
            {
                await LoginAsync(userName, WrongPassword);
            }
        }

        private async Task<(HttpStatusCode Status, ResultRes<LoginRes>? Body)> LoginAsync(string userName, string password)
        {
            var response = await _factory.CreateClient().PostAsJsonAsync("api/v1/auth/login", new { deviceGuid = Guid.NewGuid(), username = userName, password });
            return (response.StatusCode, await response.Content.ReadFromJsonAsync<ResultRes<LoginRes>>());
        }

        private static async Task<List<UserAdminRes>> GetAccountsAsync(HttpClient adminClient)
        {
            var body = await adminClient.GetFromJsonAsync<ResultRes<List<UserAdminRes>>>("api/v1/users/accounts");
            return body!.Result!;
        }

        private async Task<(string? PasswordHash, string? SecurityStamp, string? ConcurrencyStamp, bool MustChangePassword, DateTimeOffset? UpdatedAt, string[] TokenRefreshValues)> SnapshotAsync(long userId)
        {
            await using var context = _dbFixture.CreateContext();
            var user = await context.Set<User>().AsNoTracking().SingleAsync(u => u.Id == userId);
            var tokens = await context.Set<UserToken>().AsNoTracking()
                .Where(t => t.UserId == userId)
                .Select(t => t.RefreshToken)
                .ToListAsync();

            return (user.PasswordHash, user.SecurityStamp, user.ConcurrencyStamp, user.MustChangePassword, user.UpdatedAt, tokens.Order(StringComparer.Ordinal).ToArray());
        }

        private async Task<(HttpClient Client, long UserId, string UserName)> CreateUserAndLoginAsync(string roleName)
        {
            var userName = $"f12lock-{roleName.ToLowerInvariant()}-{Guid.NewGuid():N}"[..40];
            long userId;

            using (var scope = _factory.Services.CreateScope())
            {
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
                var user = new User
                {
                    UserName = userName,
                    Email = $"{userName}@taskflow.test",
                    EmailConfirmed = true,
                    LockoutEnabled = true,
                };

                var createResult = await userManager.CreateAsync(user, TestPassword);
                Assert.True(createResult.Succeeded, string.Join("; ", createResult.Errors.Select(e => e.Description)));
                userId = user.Id;

                await using var context = _dbFixture.CreateContext();
                var roleEntity = await context.Set<Role>().SingleAsync(r => r.Name == roleName);
                context.Add(new UserRole { UserId = user.Id, RoleId = roleEntity.Id });
                await TestProjects.JoinDefaultAsync(context, user.Id, roleEntity);
                await context.SaveChangesAsync();
            }

            var client = _factory.CreateClient();
            var loginResponse = await client.PostAsJsonAsync("api/v1/auth/login", new { deviceGuid = Guid.NewGuid(), username = userName, password = TestPassword });
            var loginBody = await loginResponse.Content.ReadFromJsonAsync<ResultRes<LoginRes>>();
            Assert.True(loginResponse.IsSuccessStatusCode, $"login failed: {loginBody?.Error}");

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", loginBody!.Result!.Token);
            return (client, userId, userName);
        }
    }
}
