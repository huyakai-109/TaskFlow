using System.ComponentModel.DataAnnotations;

namespace TaskFlow.Api.Models.Requests.Projects
{
    // DELETE projects/{projectId}/members/{userId}?version=
    public class ProjectMemberRemoveReq
    {
        [Required]
        public Guid? Version { get; set; }
    }
}
