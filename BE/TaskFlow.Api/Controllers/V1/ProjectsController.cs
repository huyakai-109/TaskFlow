using Asp.Versioning;
using AutoMapper;
using TaskFlow.Api.Models.Requests.Projects;
using TaskFlow.Api.Models.Responses.Base;
using TaskFlow.Api.Models.Responses.Projects;
using TaskFlow.BusinessLogic.Dtos.Projects;
using TaskFlow.BusinessLogic.Services;
using TaskFlow.Common.Constants;
using TaskFlow.Common.Constants.Messages;
using TaskFlow.Common.Helpers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TaskFlow.Api.Controllers.V1
{
    // f12 §3 (PR2): projects and membership. Authenticated (BaseController);
    // only POST carries a policy, because CreateProjects is the one system
    // permission here (from the token). Everything else is decided by the
    // caller's ProjectMembers row in the service: a non-member gets the
    // operation's NotFound (400, R14), a member without the project
    // permission 403 + Project.Access.Forbidden.
    [ApiVersion("1.0")]
    [Route("api/v{version:apiVersion}/projects")]
    public class ProjectsController(
        ILogger<ProjectsController> logger,
        IMapper mapper,
        IProjectService projectService) : BaseController(logger, mapper)
    {
        [HttpGet]
        [Route("")]
        [ProducesResponseType(typeof(ResultRes<List<ProjectListItemRes>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetList()
        {
            var response = new ResultRes<List<ProjectListItemRes>>();

            try
            {
                var actorUserId = this.User.Claims.GetUserId();

                var projects = await projectService.GetList(actorUserId);

                response.Success = true;
                response.Result = Mapper.Map<List<ProjectListItemRes>>(projects);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = ProjectControllerMS.GetList.Exception;
                Logger.LogError(ex, "Get project list failed");
                return InternalServerError(response);
            }
        }

        [HttpPost]
        [Route("")]
        [Authorize(Policy = Permissions.Projects.CreateProjects)]
        [ProducesResponseType(typeof(ResultRes<ProjectRes>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Create(ProjectCreateReq request)
        {
            var response = new ResultRes<ProjectRes>();

            try
            {
                request = (ProjectCreateReq)request.TrimData();
                var actorUserId = this.User.Claims.GetUserId();

                var (errorCode, project) = await projectService.Create(Mapper.Map<ProjectCreateReqDto>(request), actorUserId);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;
                    return BusinessFailure(response);
                }

                response.Success = true;
                response.Result = Mapper.Map<ProjectRes>(project);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = ProjectControllerMS.Create.Exception;
                Logger.LogError(ex, "Create project failed");
                return InternalServerError(response);
            }
        }

        [HttpGet]
        [Route("{projectId:long}")]
        [ProducesResponseType(typeof(ResultRes<ProjectRes>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Get([FromRoute] long projectId)
        {
            var response = new ResultRes<ProjectRes>();

            try
            {
                var actorUserId = this.User.Claims.GetUserId();

                var (errorCode, project) = await projectService.Get(projectId, actorUserId);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;
                    return BusinessFailure(response);
                }

                response.Success = true;
                response.Result = Mapper.Map<ProjectRes>(project);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = ProjectControllerMS.Get.Exception;
                Logger.LogError(ex, "Get project {ProjectId} failed", projectId);
                return InternalServerError(response);
            }
        }

        [HttpPut]
        [Route("{projectId:long}")]
        [ProducesResponseType(typeof(ResultRes<ProjectRes>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Update([FromRoute] long projectId, ProjectUpdateReq request)
        {
            var response = new ResultRes<ProjectRes>();

            try
            {
                request = (ProjectUpdateReq)request.TrimData();
                var actorUserId = this.User.Claims.GetUserId();

                var (errorCode, project) = await projectService.Update(projectId, Mapper.Map<ProjectUpdateReqDto>(request), actorUserId);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;
                    return BusinessFailure(response);
                }

                response.Success = true;
                response.Result = Mapper.Map<ProjectRes>(project);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = ProjectControllerMS.Update.Exception;
                Logger.LogError(ex, "Update project {ProjectId} failed", projectId);
                return InternalServerError(response);
            }
        }

        [HttpGet]
        [Route("{projectId:long}/members")]
        [ProducesResponseType(typeof(ResultRes<List<ProjectMemberRes>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetMembers([FromRoute] long projectId)
        {
            var response = new ResultRes<List<ProjectMemberRes>>();

            try
            {
                var actorUserId = this.User.Claims.GetUserId();

                var (errorCode, members) = await projectService.GetMembers(projectId, actorUserId);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;
                    return BusinessFailure(response);
                }

                response.Success = true;
                response.Result = Mapper.Map<List<ProjectMemberRes>>(members);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = ProjectControllerMS.Members.Exception;
                Logger.LogError(ex, "Get members of project {ProjectId} failed", projectId);
                return InternalServerError(response);
            }
        }

        [HttpGet]
        [Route("{projectId:long}/member-candidates")]
        [ProducesResponseType(typeof(ResultRes<List<ProjectMemberCandidateRes>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetMemberCandidates([FromRoute] long projectId, [FromQuery] ProjectMemberCandidatesReq request)
        {
            var response = new ResultRes<List<ProjectMemberCandidateRes>>();

            try
            {
                request = (ProjectMemberCandidatesReq)request.TrimData();
                var actorUserId = this.User.Claims.GetUserId();

                var (errorCode, users) = await projectService.GetMemberCandidates(projectId, request.Keyword, actorUserId);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;
                    return BusinessFailure(response);
                }

                response.Success = true;
                response.Result = Mapper.Map<List<ProjectMemberCandidateRes>>(users);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = ProjectControllerMS.Members.Exception;
                Logger.LogError(ex, "Get member candidates of project {ProjectId} failed", projectId);
                return InternalServerError(response);
            }
        }

        [HttpPost]
        [Route("{projectId:long}/members")]
        [ProducesResponseType(typeof(ResultRes<ProjectMemberRes>), StatusCodes.Status200OK)]
        public async Task<IActionResult> AddMember([FromRoute] long projectId, ProjectMemberAddReq request)
        {
            var response = new ResultRes<ProjectMemberRes>();

            try
            {
                var actorUserId = this.User.Claims.GetUserId();

                var (errorCode, member) = await projectService.AddMember(projectId, Mapper.Map<ProjectMemberAddReqDto>(request), actorUserId);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;
                    return BusinessFailure(response);
                }

                response.Success = true;
                response.Result = Mapper.Map<ProjectMemberRes>(member);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = ProjectControllerMS.Members.Exception;
                Logger.LogError(ex, "Add member to project {ProjectId} failed", projectId);
                return InternalServerError(response);
            }
        }

        [HttpPut]
        [Route("{projectId:long}/members/{userId:long}/role")]
        [ProducesResponseType(typeof(ResultRes<ProjectMemberRes>), StatusCodes.Status200OK)]
        public async Task<IActionResult> ChangeMemberRole([FromRoute] long projectId, [FromRoute] long userId, ProjectMemberRoleReq request)
        {
            var response = new ResultRes<ProjectMemberRes>();

            try
            {
                var actorUserId = this.User.Claims.GetUserId();

                var (errorCode, member) = await projectService.ChangeMemberRole(projectId, userId, Mapper.Map<ProjectMemberRoleReqDto>(request), actorUserId);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;
                    return BusinessFailure(response);
                }

                response.Success = true;
                response.Result = Mapper.Map<ProjectMemberRes>(member);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = ProjectControllerMS.Members.Exception;
                Logger.LogError(ex, "Change role of member {UserId} in project {ProjectId} failed", userId, projectId);
                return InternalServerError(response);
            }
        }

        [HttpDelete]
        [Route("{projectId:long}/members/{userId:long}")]
        [ProducesResponseType(typeof(ResultRes<ProjectMemberRemovedRes>), StatusCodes.Status200OK)]
        public async Task<IActionResult> RemoveMember([FromRoute] long projectId, [FromRoute] long userId, [FromQuery] ProjectMemberRemoveReq request)
        {
            var response = new ResultRes<ProjectMemberRemovedRes>();

            try
            {
                var actorUserId = this.User.Claims.GetUserId();

                var (errorCode, result) = await projectService.RemoveMember(projectId, userId, request.Version!.Value, actorUserId);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;
                    return BusinessFailure(response);
                }

                response.Success = true;
                response.Result = Mapper.Map<ProjectMemberRemovedRes>(result);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = ProjectControllerMS.Members.Exception;
                Logger.LogError(ex, "Remove member {UserId} from project {ProjectId} failed", userId, projectId);
                return InternalServerError(response);
            }
        }
    }
}
