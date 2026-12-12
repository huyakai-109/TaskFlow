namespace TaskFlow.Api.Models.Requests.Tasks
{
    // f12 "Task search (topbar)". Both are checked in the service so each
    // failure has its own Task.Search.* code; no [Required]/[Range] here.
    public class TaskSearchReq
    {
        public string? Q { get; set; }

        public int? Limit { get; set; }
    }
}
