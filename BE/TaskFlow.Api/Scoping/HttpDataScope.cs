using TaskFlow.Common.Helpers;
using TaskFlow.DataAccess.Scoping;

namespace TaskFlow.Api.Scoping
{
    // f12 §4.2: the request's data scope. Reads the caller from
    // IHttpContextAccessor - the same source UnitOfWork already uses for the
    // audit stamps - unless the code running in this DI scope declared itself
    // explicitly (a Quartz job: RunAsSystem; the presence hub: RunAsUser).
    // No request and no override -> no user, not system: reads nothing
    // project-owned.
    public sealed class HttpDataScope(IHttpContextAccessor httpContextAccessor) : IDataScope, IDataScopeOverride
    {
        private bool _isSystem;
        private long? _userOverride;

        public long? UserId => _isSystem
            ? null
            : _userOverride ?? httpContextAccessor.HttpContext?.User.Claims.GetUserIdNullable();

        public bool IsSystem => _isSystem;

        public void RunAsSystem()
        {
            _isSystem = true;
            _userOverride = null;
        }

        public void RunAsUser(long userId)
        {
            _isSystem = false;
            _userOverride = userId;
        }
    }
}
