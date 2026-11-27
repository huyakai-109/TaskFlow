using System.ComponentModel.DataAnnotations;
using Asp.Versioning;
using AutoMapper;
using TaskFlow.Api.Models.Requests.TimeEntries;
using TaskFlow.Api.Models.Responses.Base;
using TaskFlow.Api.Models.Responses.TimeEntries;
using TaskFlow.BusinessLogic.Dtos.TimeEntries;
using TaskFlow.BusinessLogic.Services;
using TaskFlow.Common.Constants;
using TaskFlow.Common.Constants.Messages;
using TaskFlow.Common.Helpers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TaskFlow.Api.Controllers.V1
{
    // f11 Endpoints 5-9 (Gate 2): one controller/service pair for the feature,
    // modelled on NotificationsController/NotificationService. Policy
    // ViewTasks everywhere; R9 (who may log) is enforced in the service.
    [ApiVersion("1.0")]
    [Route("api/v{version:apiVersion}/tasks/{taskId:long}/time-entries")]
    public class TimeEntriesController(
        ILogger<TimeEntriesController> logger,
        IMapper mapper,
        ITimeEntryService timeEntryService) : BaseController(logger, mapper)
    {
        [HttpGet]
        [Route("")]
        [Authorize(Policy = Permissions.Tasks.ViewTasks)]
        [ProducesResponseType(typeof(PaginationResultRes<List<TimeEntryRes>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetList([FromRoute] long taskId, [FromQuery] TimeEntryGetListReq request)
        {
            var response = new PaginationResultRes<List<TimeEntryRes>>();

            try
            {
                var actorUserId = this.User.Claims.GetUserId();

                var (errorCode, page) = await timeEntryService.GetList(taskId, actorUserId, request.Start, request.Length);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;
                    return BadRequest(response);
                }

                response.Success = true;
                response.Result = Mapper.Map<List<TimeEntryRes>>(page!.Items);
                response.Pagination = new PaginationRes(page.TotalItems, page.Items.Count, (page.PageNumber - 1) * page.PageSize, page.PageSize);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = TimeEntryControllerMS.GetList.Exception;
                Logger.LogError(ex, "Get time entries for task {TaskId} failed", taskId);
                return InternalServerError(response);
            }
        }

        // f11 Endpoint 6: a sibling of time-entries, not nested under it -
        // absolute route override, same controller/service pair.
        [HttpGet]
        [Route("~/api/v{version:apiVersion}/tasks/{taskId:long}/time-summary")]
        [Authorize(Policy = Permissions.Tasks.ViewTasks)]
        [ProducesResponseType(typeof(ResultRes<TimeSummaryRes>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetSummary([FromRoute] long taskId)
        {
            var response = new ResultRes<TimeSummaryRes>();

            try
            {
                var actorUserId = this.User.Claims.GetUserId();

                var (errorCode, summary) = await timeEntryService.GetSummary(taskId, actorUserId);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;
                    return BadRequest(response);
                }

                response.Success = true;
                response.Result = Mapper.Map<TimeSummaryRes>(summary);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = TimeEntryControllerMS.GetSummary.Exception;
                Logger.LogError(ex, "Get time summary for task {TaskId} failed", taskId);
                return InternalServerError(response);
            }
        }

        [HttpPost]
        [Route("")]
        [Authorize(Policy = Permissions.Tasks.ViewTasks)]
        [ProducesResponseType(typeof(ResultRes<TimeEntryRes>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Create([FromRoute] long taskId, TimeEntryCreateReq request)
        {
            var response = new ResultRes<TimeEntryRes>();

            try
            {
                var actorUserId = this.User.Claims.GetUserId();

                var (errorCode, entry) = await timeEntryService.Create(taskId, Mapper.Map<TimeEntryCreateReqDto>(request), actorUserId);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;
                    return BadRequest(response);
                }

                response.Success = true;
                response.Result = Mapper.Map<TimeEntryRes>(entry);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = TimeEntryControllerMS.Create.Exception;
                Logger.LogError(ex, "Create time entry for task {TaskId} failed", taskId);
                return InternalServerError(response);
            }
        }

        [HttpPut]
        [Route("{id:long}")]
        [Authorize(Policy = Permissions.Tasks.ViewTasks)]
        [ProducesResponseType(typeof(ResultRes<TimeEntryRes>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Update([FromRoute] long taskId, [FromRoute] long id, TimeEntryUpdateReq request)
        {
            var response = new ResultRes<TimeEntryRes>();

            try
            {
                var actorUserId = this.User.Claims.GetUserId();

                var (errorCode, entry) = await timeEntryService.Update(taskId, id, Mapper.Map<TimeEntryUpdateReqDto>(request), actorUserId);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;
                    return BadRequest(response);
                }

                response.Success = true;
                response.Result = Mapper.Map<TimeEntryRes>(entry);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = TimeEntryControllerMS.Update.Exception;
                Logger.LogError(ex, "Update time entry {Id} for task {TaskId} failed", id, taskId);
                return InternalServerError(response);
            }
        }

        [HttpDelete]
        [Route("{id:long}")]
        [Authorize(Policy = Permissions.Tasks.ViewTasks)]
        [ProducesResponseType(typeof(ExecutionRes), StatusCodes.Status200OK)]
        public async Task<IActionResult> Delete([FromRoute] long taskId, [FromRoute] long id, [FromQuery] [Required] Guid version)
        {
            var response = new ExecutionRes();

            try
            {
                var actorUserId = this.User.Claims.GetUserId();

                var errorCode = await timeEntryService.Delete(taskId, id, version, actorUserId);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;
                    return BadRequest(response);
                }

                response.Success = true;
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = TimeEntryControllerMS.Delete.Exception;
                Logger.LogError(ex, "Delete time entry {Id} for task {TaskId} failed", id, taskId);
                return InternalServerError(response);
            }
        }
    }
}
