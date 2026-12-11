using TaskFlow.Common.Constants;
using TaskFlow.Common.Enums;

namespace TaskFlow.BusinessLogic.Dtos.Projects
{
    // f12 §4.1: what the caller may do in one project, resolved from the
    // ProjectMembers row on every request - never from the token.
    public sealed class ProjectAccess(long projectId, ProjectRole role)
    {
        public long ProjectId { get; } = projectId;

        public ProjectRole Role { get; } = role;

        public string[] Permissions { get; } = ProjectRolePolicies.For(role);

        public bool Has(string permission) => Permissions.Contains(permission);
    }
}
