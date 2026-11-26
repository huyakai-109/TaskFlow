namespace TaskFlow.Common.Helpers
{
    // f11 Amendment A1 "Common": extracted from TaskService.DisplayNameOrUserName
    // (second real use, coding-standards.md 2.5 - an abstraction at the
    // second real use). ReportService's own "?? " fallback is a different,
    // looser rule (blank DisplayName is not treated as absent there) and is
    // deliberately left as-is (f11 contradiction 12 / "Common" note).
    public static class PersonNameHelper
    {
        public static string Label(string? displayName, string userName)
        {
            return string.IsNullOrWhiteSpace(displayName) ? userName : displayName;
        }
    }
}
