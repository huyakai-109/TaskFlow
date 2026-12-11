namespace TaskFlow.Common.Constants.Messages
{
    // HubException messages of PresenceHub (f07-presence.md, f12 §4.3).
    public static class PresenceHubMS
    {
        public struct Join
        {
            public const string InvalidScope = "Presence.Join.InvalidScope";
            public const string TooManyScopes = "Presence.Join.TooManyScopes";
            public const string NotFound = "Presence.Join.NotFound";
        }
    }
}
