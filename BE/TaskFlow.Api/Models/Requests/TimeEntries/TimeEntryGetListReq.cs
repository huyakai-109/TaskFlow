using TaskFlow.Common.Constants;

namespace TaskFlow.Api.Models.Requests.TimeEntries
{
    // f11 Endpoint 5: same paging vocabulary as every other list (start = 1-
    // based page number, length = page size).
    public class TimeEntryGetListReq
    {
        public int Start { get; set; } = GlobalConstants.PageConfig.Start;

        public int Length { get; set; } = GlobalConstants.PageConfig.Length;
    }
}
