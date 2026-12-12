using AutoMapper;
using TaskFlow.Api.Models.Requests.Projects;
using TaskFlow.Api.Models.Responses.Projects;
using TaskFlow.BusinessLogic.Dtos.Projects;

namespace TaskFlow.Api.Mappers
{
    public class ProjectMapper : Profile
    {
        public ProjectMapper()
        {
            CreateMap<ProjectCreateReq, ProjectCreateReqDto>();
            CreateMap<ProjectUpdateReq, ProjectUpdateReqDto>();
            CreateMap<ProjectMemberAddReq, ProjectMemberAddReqDto>();
            CreateMap<ProjectMemberRoleReq, ProjectMemberRoleReqDto>();

            CreateMap<ProjectListItemResDto, ProjectListItemRes>();
            CreateMap<ProjectResDto, ProjectRes>();
            CreateMap<ProjectMemberResDto, ProjectMemberRes>();
            CreateMap<ProjectMemberCandidateResDto, ProjectMemberCandidateRes>();
            CreateMap<ProjectMemberRemovedResDto, ProjectMemberRemovedRes>();
        }
    }
}
