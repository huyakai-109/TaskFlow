using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using TaskFlow.Api.Models.Responses.Auth;
using TaskFlow.Api.Models.Responses.Base;
using TaskFlow.Common.Constants;
using TaskFlow.Common.Constants.Messages;
using TaskFlow.DataAccess.Entities;
using TaskFlow.Tests.Fixtures;

namespace TaskFlow.Tests.Http
{
    // f12 PR1 (R2, R4, AC1, AC2, AC6): Admin is account administration only.
    // Every task, report, notification, time-log and picker route answers 403
    // by policy; Admin's own profile, the workflow table and account
    // administration keep working. Manager/Member behaviour is unchanged.
    [Collection(DatabaseCollection.Name)]
    public class AdminPermissionMatrixTests : IClassFixture<TestWebApplicationFactory>, IAsyncLifetime
    {
        private const string TestPassword = "F12Pr1AdminTest@12345";

        private readonly TestWebApplicationFactory _factory;
        private readonly DatabaseFixture _dbFixture;

        public AdminPermissionMatrixTests(TestWebApplicationFactory factory, DatabaseFixture dbFixture)
        {
            _factory = factory;
            _dbFixture = dbFixture;
        }

        public Task InitializeAsync() => Task.CompletedTask;

        public Task DisposeAsync() => Task.CompletedTask;

        // Every route registered in the API that the Admin role can pass by
        // policy (no policy, or only policies Admin holds). A new route that
        // Admin can reach, or an Admin route that loses its reachability,
        // fails this test until the list is reviewed and updated.
        private static readonly string[] ExpectedAdminReachableRoutes =
        [
            // Infrastructure and auth probe.
            "/healthz",
            "/metrics",
            "GET api/v{version:apiVersion}/auth/check",

            // Presence connection (Join itself requires ViewTasks, PresenceHubTests).
            "/hubs/presence",
            "/hubs/presence/negotiate",

            // f12 R4: self-service and the workflow table, any signed-in user.
            "GET api/v{version:apiVersion}/me",
            "PUT api/v{version:apiVersion}/me",
            "PUT api/v{version:apiVersion}/me/password",
            "PUT api/v{version:apiVersion}/me/avatar",
            "DELETE api/v{version:apiVersion}/me/avatar",
            "GET api/v{version:apiVersion}/me/summary",
            "GET api/v{version:apiVersion}/users/{id:long}/avatar",
            "GET api/v{version:apiVersion}/workflow",

            // f12 R3: account administration (ManageUsers).
            "POST api/v{version:apiVersion}/users",
            "GET api/v{version:apiVersion}/users/accounts",
            "GET api/v{version:apiVersion}/users/{id:long}",
            "PUT api/v{version:apiVersion}/users/{id:long}/unlock",
            "PUT api/v{version:apiVersion}/users/{id:long}/role",
            "PUT api/v{version:apiVersion}/users/{id:long}/deactivate",
            "PUT api/v{version:apiVersion}/users/{id:long}/activate",
            "PUT api/v{version:apiVersion}/users/{id:long}/password-reset",
            "DELETE api/v{version:apiVersion}/users/{id:long}/avatar",

            // Scaffold placeholder with no policy (CLAUDE.md: Example* is not a pattern).
            "GET api/v{version:apiVersion}/example",
            "POST api/v{version:apiVersion}/example",
        ];

        [Fact]
        public async Task Login_AdminToken_CarriesOnlyManageUsers()
        {
            var admin = await CreateUserAndLoginAsync("Admin");

            Assert.Equal([Permissions.Users.ManageUsers], admin.Permissions);

            var jwt = new JwtSecurityTokenHandler().ReadJwtToken(admin.Token);
            var rolePolicies = jwt.Claims.Where(c => c.Type == RolePolicies.ClaimType).Select(c => c.Value).ToArray();
            Assert.Equal([Permissions.Users.ManageUsers], rolePolicies);
        }

        [Theory]
        [InlineData("GET", "api/v1/tasks/board")]
        [InlineData("GET", "api/v1/tasks")]
        [InlineData("POST", "api/v1/tasks")]
        [InlineData("GET", "api/v1/tasks/1")]
        [InlineData("PUT", "api/v1/tasks/1/status")]
        [InlineData("PUT", "api/v1/tasks/1/assignee")]
        [InlineData("PUT", "api/v1/tasks/1/priority")]
        [InlineData("PUT", "api/v1/tasks/1/reopen")]
        [InlineData("PUT", "api/v1/tasks/1/take-review")]
        [InlineData("DELETE", "api/v1/tasks/1")]
        [InlineData("GET", "api/v1/tasks/1/history")]
        [InlineData("GET", "api/v1/tasks/1/time-entries")]
        [InlineData("POST", "api/v1/tasks/1/time-entries")]
        [InlineData("GET", "api/v1/tasks/1/time-summary")]
        [InlineData("GET", "api/v1/reports/scorecard")]
        [InlineData("GET", "api/v1/reports/team")]
        [InlineData("GET", "api/v1/reports/tasks")]
        [InlineData("GET", "api/v1/reports/export")]
        [InlineData("GET", "api/v1/notifications")]
        [InlineData("PUT", "api/v1/notifications/1/read")]
        [InlineData("PUT", "api/v1/notifications/read-all")]
        [InlineData("GET", "api/v1/users")]
        [InlineData("GET", "api/v1/users/workload")]
        public async Task Admin_Gets403_OnTaskReportNotificationTimeLogAndPickerRoutes(string method, string url)
        {
            var admin = await CreateUserAndLoginAsync("Admin");

            var response = await admin.Client.SendAsync(new HttpRequestMessage(new HttpMethod(method), url)
            {
                Content = method is "POST" or "PUT" ? JsonContent.Create(new { }) : null,
            });

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        [Fact]
        public async Task Admin_CanReadAndUpdateOwnProfile_AndReadSummaryAndWorkflow()
        {
            var admin = await CreateUserAndLoginAsync("Admin");

            Assert.Equal(HttpStatusCode.OK, (await admin.Client.GetAsync("api/v1/me")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await admin.Client.PutAsJsonAsync("api/v1/me", new { displayName = "F12 Admin" })).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await admin.Client.GetAsync("api/v1/me/summary")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await admin.Client.GetAsync("api/v1/workflow")).StatusCode);
        }

        [Fact]
        public async Task Admin_CanChangeOwnPassword_AndLogInWithTheNewOne()
        {
            var admin = await CreateUserAndLoginAsync("Admin");
            const string newPassword = "F12Pr1AdminNew@12345";

            var response = await admin.Client.PutAsJsonAsync("api/v1/me/password", new { currentPassword = TestPassword, newPassword });

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var login = await _factory.CreateClient().PostAsJsonAsync("api/v1/auth/login", new { deviceGuid = Guid.NewGuid(), username = admin.UserName, password = newPassword });
            Assert.True(login.IsSuccessStatusCode);
        }

        // No MinIO in the test environment (as in UserAccountManagementControllerTests):
        // an empty file stops at validation, which proves the request passed
        // authorization and reached the action. The storage path is not covered here.
        [Fact]
        public async Task Admin_PutOwnAvatar_PassesAuthorization_AndReachesValidation()
        {
            var admin = await CreateUserAndLoginAsync("Admin");
            using var content = new MultipartFormDataContent();
            var fileContent = new ByteArrayContent([]);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            content.Add(fileContent, "file", "avatar.png");

            var response = await admin.Client.PutAsync("api/v1/me/avatar", content);
            var body = await response.Content.ReadFromJsonAsync<ExecutionRes>();

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(ProfileControllerMS.Avatar.Empty, body!.ErrorCode);
        }

        [Fact]
        public async Task Admin_GetOwnAvatar_PassesAuthorization_AndAnswersNotFoundWhenNoneIsSet()
        {
            var admin = await CreateUserAndLoginAsync("Admin");

            var response = await admin.Client.GetAsync($"api/v1/users/{admin.UserId}/avatar");
            var body = await response.Content.ReadFromJsonAsync<ExecutionRes>();

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(UserControllerMS.Avatar.NotFound, body!.ErrorCode);
        }

        [Fact]
        public async Task Admin_AccountAdministration_StillWorks()
        {
            var admin = await CreateUserAndLoginAsync("Admin");
            var member = await CreateUserAndLoginAsync("Member");

            Assert.Equal(HttpStatusCode.OK, (await admin.Client.GetAsync($"api/v1/users/{member.UserId}")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await admin.Client.GetAsync("api/v1/users/accounts")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await admin.Client.PutAsync($"api/v1/users/{member.UserId}/unlock", null)).StatusCode);
        }

        [Fact]
        public async Task Member_TaskAndProfileRoutes_AreUnchanged()
        {
            var member = await CreateUserAndLoginAsync("Member");

            Assert.Equal(HttpStatusCode.OK, (await member.Client.GetAsync("api/v1/tasks/board")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await member.Client.GetAsync("api/v1/notifications")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await member.Client.GetAsync("api/v1/me")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await member.Client.GetAsync($"api/v1/users/{member.UserId}")).StatusCode);
        }

        [Fact]
        public void EveryRoutePolicy_IsARegisteredPermission()
        {
            var unknown = RoutePolicies()
                .SelectMany(r => r.Policies.Select(p => $"{r.Route} -> {p}"))
                .Where(p => !Permissions.All.Contains(p[(p.IndexOf("-> ", StringComparison.Ordinal) + 3)..]))
                .ToList();

            Assert.Empty(unknown);
        }

        // Fails if a route Admin must keep (profile, workflow, accounts) starts
        // requiring a permission Admin no longer holds, or if a task/report
        // route becomes reachable for Admin again.
        [Fact]
        public void AdminReachableRoutes_MatchTheReviewedAllowList()
        {
            var adminPermissions = RolePolicies.Admin.AllowedPermissions.ToHashSet();

            var reachable = RoutePolicies()
                .Where(r => r.Policies.All(adminPermissions.Contains))
                .Select(r => r.Route)
                .Order(StringComparer.Ordinal)
                .ToArray();

            var expected = ExpectedAdminReachableRoutes.Order(StringComparer.Ordinal).ToArray();
            Assert.True(
                expected.SequenceEqual(reachable),
                "Admin-reachable routes changed. Actual list:\n" + string.Join("\n", reachable.Select(r => $"\"{r}\",")));
        }

        // f12 §8.4: a token issued before RemoveAdminProjectPermissions was
        // applied still carries the old task claims, and the server honours
        // them until the token expires (≤15 min, Jwt:ExpirationMinutes). This
        // is accepted, not revoked (no deny-list, ADR 0006). The next login or
        // refresh re-reads RoleClaims and drops them.
        [Fact]
        public async Task AdminTokenIssuedBeforePr1_KeepsTaskAccessUntilItExpires_ThenANewTokenDoesNot()
        {
            var admin = await CreateUserAndLoginAsync("Admin");
            string[] preF12AdminClaims =
            [
                Permissions.Members.ViewMembers, Permissions.Members.CreateMembers, Permissions.Members.DeleteMembers,
                Permissions.Members.UpdateMembers, Permissions.Reports.ManageReports, Permissions.Tasks.ViewTasks,
                Permissions.Tasks.CreateTasks, Permissions.Tasks.UpdateTasks, Permissions.Tasks.MoveTasks,
                Permissions.Tasks.AssignTasks, Permissions.Tasks.DeleteTasks, Permissions.Tasks.ReopenTasks,
                Permissions.Tasks.PlanTasks, Permissions.Tasks.AssignAnyone, Permissions.Users.ManageUsers,
                Permissions.Reports.ViewReports, Permissions.Reports.ExportReports, Permissions.Tasks.ReviewTasks,
            ];
            var oldToken = MintAccessToken(admin.UserId, preF12AdminClaims, DateTimeOffset.UtcNow.AddMinutes(15));
            var oldClient = _factory.CreateClient();
            oldClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", oldToken);

            var withOldToken = await oldClient.GetAsync("api/v1/tasks/board");
            var withNewToken = await admin.Client.GetAsync("api/v1/tasks/board");

            Assert.Equal(HttpStatusCode.OK, withOldToken.StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, withNewToken.StatusCode);
        }

        // ---- Helpers ----

        private List<(string Route, string[] Policies)> RoutePolicies()
        {
            var dataSource = _factory.Services.GetRequiredService<EndpointDataSource>();

            return dataSource.Endpoints
                .OfType<RouteEndpoint>()
                .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() == null)
                .Select(e =>
                {
                    var verbs = e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [];
                    var route = $"{string.Join(",", verbs)} {e.RoutePattern.RawText}".Trim();
                    var policies = e.Metadata.GetOrderedMetadata<IAuthorizeData>()
                        .Select(a => a.Policy)
                        .OfType<string>()
                        .Distinct()
                        .ToArray();
                    return (route, policies);
                })
                .Distinct()
                .ToList();
        }

        private string MintAccessToken(long userId, string[] permissions, DateTimeOffset expiresAt)
        {
            var configuration = _factory.Services.GetRequiredService<IConfiguration>();
            var secret = configuration.GetSection("Security:Jwt:Secret").Get<string>()!;

            var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId.ToString()) };
            claims.AddRange(permissions.Select(p => new Claim(RolePolicies.ClaimType, p)));

            var tokenDescriptor = new SecurityTokenDescriptor
            {
                Subject = new ClaimsIdentity(claims),
                NotBefore = DateTime.UtcNow.AddMinutes(-1),
                Expires = expiresAt.UtcDateTime,
                SigningCredentials = new SigningCredentials(
                    new SymmetricSecurityKey(Encoding.ASCII.GetBytes(secret)), SecurityAlgorithms.HmacSha512Signature),
                Audience = configuration.GetSection("Security:Jwt:Audience").Get<string>(),
                Issuer = configuration.GetSection("Security:Jwt:Issuer").Get<string>(),
            };

            var tokenHandler = new JwtSecurityTokenHandler();
            return tokenHandler.WriteToken(tokenHandler.CreateToken(tokenDescriptor));
        }

        private async Task<(HttpClient Client, long UserId, string UserName, string Token, string[] Permissions)> CreateUserAndLoginAsync(string roleName)
        {
            var userName = $"f12pr1-{roleName.ToLowerInvariant()}-{Guid.NewGuid():N}"[..40];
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
                await context.SaveChangesAsync();
            }

            var client = _factory.CreateClient();
            var loginResponse = await client.PostAsJsonAsync("api/v1/auth/login", new { deviceGuid = Guid.NewGuid(), username = userName, password = TestPassword });
            var loginBody = await loginResponse.Content.ReadFromJsonAsync<ResultRes<LoginRes>>();
            Assert.True(loginResponse.IsSuccessStatusCode, $"login failed: {loginBody?.Error}");

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", loginBody!.Result!.Token);
            return (client, userId, userName, loginBody.Result.Token!, loginBody.Result.Permissions);
        }
    }
}
