namespace TaskFlow.BusinessLogic.Dtos.Users
{
    // f08-accounts-profile.md "Admin API" GET /users/{id} and every admin
    // mutation's success shape.
    public class UserAdminResDto
    {
        public long Id { get; set; }

        public string UserName { get; set; } = string.Empty;

        public string? DisplayName { get; set; }

        public string Role { get; set; } = string.Empty;

        public bool IsActive { get; set; }

        public DateTimeOffset? DeactivatedAt { get; set; }

        public bool MustChangePassword { get; set; }

        public bool IsLockedOut { get; set; }

        // f12 G1: end of the current lockout (UTC), null when not locked out.
        public DateTimeOffset? LockoutEnd { get; set; }

        public int AccessFailedCount { get; set; }

        // f12 §4.5 (Q7, amended after Gate A): non-deleted projects where this
        // user holds a Manager row and no OTHER active Manager exists, whatever
        // this user's own state. The only project information Admin gets: a
        // number, no names or ids.
        public int SoleManagerOfProjectCount { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        public string? AvatarUrl { get; set; }
    }

    public class UserCreatedResDto
    {
        public UserAdminResDto User { get; set; } = null!;

        public string TemporaryPassword { get; set; } = string.Empty;
    }

    public class UserCreateReqDto
    {
        public string UserName { get; set; } = string.Empty;

        public string? DisplayName { get; set; }

        public string Role { get; set; } = string.Empty;
    }
}
