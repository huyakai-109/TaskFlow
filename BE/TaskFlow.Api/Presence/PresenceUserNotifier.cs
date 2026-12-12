using TaskFlow.BusinessLogic.Ports;

namespace TaskFlow.Api.Presence
{
    // The Api-layer implementation of the BusinessLogic-defined port -
    // registered in Program.cs. See IUserPresenceNotifier for why this
    // indirection exists.
    public class PresenceUserNotifier(IPresenceTracker tracker) : IUserPresenceNotifier
    {
        public void NotifyDeactivated(long userId) => tracker.AbortUserConnections(userId);

        // f12 §5.7: aborts every connection of the user, not only the ones in
        // this project's rooms - the client reconnects and its Join on this
        // project's scopes then fails the membership check (D3, AC16).
        public void NotifyProjectAccessRevoked(long userId, long projectId) => tracker.AbortUserConnections(userId);
    }
}
