using System.ComponentModel.DataAnnotations;
using TaskFlow.Common.Constants;

namespace TaskFlow.Api.Models.Requests.Projects
{
    public class ProjectMemberCandidatesReq
    {
        [Required]
        [MinLength(ProjectConstants.CandidateKeywordMinLength)]
        [MaxLength(ProjectConstants.CandidateKeywordMaxLength)]
        public string Keyword { get; set; } = string.Empty;
    }
}
