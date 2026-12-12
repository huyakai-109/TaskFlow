using System.Text.RegularExpressions;

namespace TaskFlow.Tests.Common
{
    // f12 §4.2 / Gate A Q5: IgnoreQueryFilters() drops the soft-delete AND the
    // membership half of the TaskItem / TimeEntry / Project filters, so every
    // call site is reviewed and listed here, keyed by file with its exact
    // count. A new call site - or one removed - fails this test until the
    // list is updated with a reason. Scans BusinessLogic, Repositories and
    // Api (wider than the spec's BusinessLogic/Repositories: the Development
    // seed in Api uses it too). Comments are ignored; obj/bin are skipped.
    public class IgnoreQueryFiltersAllowListTests
    {
        private static readonly Regex CallPattern = new(@"\.IgnoreQueryFilters\s*\(", RegexOptions.Compiled);

        private static readonly Dictionary<string, (int Count, string Why)> AllowList = new()
        {
            ["TaskFlow.BusinessLogic/Services/ProjectAccessService.cs"] = (4,
                "The access check itself: reads ProjectMembers/Projects/Tasks for an explicit (userId, projectId or taskId), excludes deleted projects and (unless includeDeleted for F04) deleted tasks by hand, and returns null for Admin."),
            ["TaskFlow.BusinessLogic/Services/TaskService.cs"] = (2,
                "F02 capacity count is global per person (R21) and returns only a number; the other is a User-name lookup (Users has only the soft-delete filter) so a since-deleted person still renders."),
            ["TaskFlow.BusinessLogic/Services/TimeEntryService.cs"] = (2,
                "F11 daily cap sums all of the person's entries across projects (R21) and returns only a number; the other is a User-name lookup."),
            ["TaskFlow.BusinessLogic/Services/ReportService.cs"] = (4,
                "Report facts include soft-deleted tasks, so the filter is dropped and ProjectId is re-applied explicitly after ForProject (two queries); two User-name lookups for people no longer active."),
            ["TaskFlow.BusinessLogic/Services/NotificationService.cs"] = (1,
                "User-name lookup for the actor of a visible notification row."),
            ["TaskFlow.BusinessLogic/Services/TaskHistoryService.cs"] = (1,
                "User-name lookup for history actors; the task itself was checked with ForTask(includeDeleted: true)."),
            ["TaskFlow.BusinessLogic/Services/UserService.cs"] = (1,
                "soleManagerOfProjectCount for Admin (ManageUsers): counts live projects by hand (!IsDeleted re-applied), returns only a number, never names or ids (§4.5)."),
            ["TaskFlow.Api/Configurations/DevelopmentSeedConfiguration.cs"] = (1,
                "Development-only seed, system scope: finds project 1 even if soft-deleted so it is never inserted twice."),
        };

        [Fact]
        public void IgnoreQueryFilters_CallSites_MatchTheReviewedAllowList()
        {
            var root = FindBackendRoot();
            var actual = new SortedDictionary<string, int>(StringComparer.Ordinal);

            foreach (var project in new[] { "TaskFlow.BusinessLogic", "TaskFlow.Repositories", "TaskFlow.Api" })
            {
                foreach (var file in Directory.EnumerateFiles(Path.Combine(root, project), "*.cs", SearchOption.AllDirectories))
                {
                    var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                    if (relative.Contains("/obj/") || relative.Contains("/bin/"))
                    {
                        continue;
                    }

                    var count = File.ReadLines(file).Sum(line => CallPattern.Matches(StripComment(line)).Count);
                    if (count > 0)
                    {
                        actual[relative] = count;
                    }
                }
            }

            var expected = new SortedDictionary<string, int>(AllowList.ToDictionary(e => e.Key, e => e.Value.Count), StringComparer.Ordinal);
            Assert.True(
                expected.SequenceEqual(actual),
                "IgnoreQueryFilters call sites changed. Review each new one (does it re-check access?) and update the allow-list. Actual:\n"
                + string.Join("\n", actual.Select(e => $"{e.Key} = {e.Value}")));
        }

        // Only whole-line and trailing // comments; the code base has no
        // "//" inside string literals on a line that also calls the method.
        private static string StripComment(string line)
        {
            var index = line.IndexOf("//", StringComparison.Ordinal);
            return index < 0 ? line : line[..index];
        }

        private static string FindBackendRoot()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null && !File.Exists(Path.Combine(directory.FullName, "TaskFlow.sln")))
            {
                directory = directory.Parent;
            }

            return directory?.FullName ?? throw new InvalidOperationException("TaskFlow.sln not found above the test output folder.");
        }
    }
}
