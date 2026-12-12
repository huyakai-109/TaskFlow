using System.ComponentModel.DataAnnotations;
using Asp.Versioning;
using AutoMapper;
using TaskFlow.Api.Models.Requests.Tasks;
using TaskFlow.Api.Models.Responses.Base;
using TaskFlow.Api.Models.Responses.Tasks;
using TaskFlow.BusinessLogic.Dtos.Tasks;
using TaskFlow.BusinessLogic.Services;
using TaskFlow.Common.Constants;
using TaskFlow.Common.Constants.Messages;
using TaskFlow.Common.Enums;
using TaskFlow.Common.Helpers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TaskFlow.Api.Controllers.V1
{
    [ApiVersion("1.0")]
    [Route("api/v{version:apiVersion}/tasks")]
    public class TasksController(
        ILogger<TasksController> logger,
        IMapper mapper,
        ITaskService taskService) : BaseController(logger, mapper)
    {
        // f12 §3: POST projects/{projectId}/tasks; POST tasks is the Q13
        // compat route, bound to Default until PR3 removes it.
        [HttpPost]
        [Route("")]
        [Route("~/api/v{version:apiVersion}/projects/{projectId:long}/tasks")]
        [ProducesResponseType(typeof(ResultRes<TaskDetailRes>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Create(TaskCreateReq request, [FromRoute] long? projectId = null)
        {
            var response = new ResultRes<TaskDetailRes>();

            try
            {
                var actorUserId = this.User.Claims.GetUserId();

                var (errorCode, task) = await taskService.Create(projectId ?? ProjectConstants.DefaultProjectId, Mapper.Map<TaskCreateReqDto>(request), actorUserId);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;
                    return BusinessFailure(response);
                }

                response.Success = true;
                response.Result = Mapper.Map<TaskDetailRes>(task);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = TaskControllerMS.Create.Exception;
                Logger.LogError(ex, "Create task failed");
                return InternalServerError(response);
            }
        }

        [HttpPut]
        [Route("{id:long}/status")]
        [ProducesResponseType(typeof(ResultRes<TaskDetailRes>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Move([FromRoute] long id, TaskMoveReq request)
        {
            var response = new ResultRes<TaskDetailRes>();

            try
            {
                var actorUserId = this.User.Claims.GetUserId();

                var (errorCode, task, errorMessage) = await taskService.Move(id, Mapper.Map<TaskMoveReqDto>(request), actorUserId);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;

                    // f02-capacity.md Technical contract T4 [SIGN-OFF]:
                    // *.CapacityReached fills the envelope's Error with the
                    // formatted message naming the assignee and the limit;
                    // every other code keeps its default message.
                    if (!string.IsNullOrEmpty(errorMessage))
                    {
                        response.Error = errorMessage;
                    }

                    return BusinessFailure(response);
                }

                response.Success = true;
                response.Result = Mapper.Map<TaskDetailRes>(task);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = TaskControllerMS.Move.Exception;
                Logger.LogError(ex, "Move task {Id} failed", id);
                return InternalServerError(response);
            }
        }

        [HttpPut]
        [Route("{id:long}/reopen")]
        [ProducesResponseType(typeof(ResultRes<TaskDetailRes>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Reopen([FromRoute] long id, TaskReopenReq request)
        {
            var response = new ResultRes<TaskDetailRes>();

            try
            {
                var actorUserId = this.User.Claims.GetUserId();

                var (errorCode, task) = await taskService.Reopen(id, Mapper.Map<TaskReopenReqDto>(request), actorUserId);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;
                    return BusinessFailure(response);
                }

                response.Success = true;
                response.Result = Mapper.Map<TaskDetailRes>(task);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = TaskControllerMS.Reopen.Exception;
                Logger.LogError(ex, "Reopen task {Id} failed", id);
                return InternalServerError(response);
            }
        }

        [HttpGet]
        [Route("{id:long}")]
        [ProducesResponseType(typeof(ResultRes<TaskDetailRes>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Get([FromRoute] long id)
        {
            var response = new ResultRes<TaskDetailRes>();

            try
            {
                var actorUserId = this.User.Claims.GetUserId();

                var (errorCode, task) = await taskService.Get(id, actorUserId);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;
                    return BusinessFailure(response);
                }

                response.Success = true;
                response.Result = Mapper.Map<TaskDetailRes>(task);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = TaskControllerMS.Get.Exception;
                Logger.LogError(ex, "Get task {Id} failed", id);
                return InternalServerError(response);
            }
        }

        // f12 §3: GET projects/{projectId}/tasks/board; GET tasks/board is the
        // Q13 compat route, bound to Default until PR3 removes it.
        [HttpGet]
        [Route("board")]
        [Route("~/api/v{version:apiVersion}/projects/{projectId:long}/tasks/board")]
        [ProducesResponseType(typeof(ResultRes<BoardRes>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetBoard([EnumDataType(typeof(TaskSortOrder))] TaskSortOrder sort = TaskSortOrder.Priority, [FromRoute] long? projectId = null)
        {
            var response = new ResultRes<BoardRes>();

            try
            {
                var actorUserId = this.User.Claims.GetUserId();

                var (errorCode, board) = await taskService.GetBoard(projectId ?? ProjectConstants.DefaultProjectId, actorUserId, sort);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;
                    return BusinessFailure(response);
                }

                response.Success = true;
                response.Result = Mapper.Map<BoardRes>(board);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = TaskControllerMS.GetBoard.Exception;
                Logger.LogError(ex, "Get board failed");
                return InternalServerError(response);
            }
        }

        [HttpGet]
        [Route("")]
        [ProducesResponseType(typeof(PaginationResultRes<List<TaskSummaryRes>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetList([FromQuery] TaskGetListReq request)
        {
            var response = new PaginationResultRes<List<TaskSummaryRes>>();

            try
            {
                var actorUserId = this.User.Claims.GetUserId();

                var page = await taskService.GetList(request.Status, request.IsOverdue, request.AssigneeId, request.ReviewQueue, request.ReviewerId, request.ProjectId, request.Start, request.Length, actorUserId, request.Sort);

                response.Success = true;
                response.Result = Mapper.Map<List<TaskSummaryRes>>(page.Items);
                response.Pagination = new PaginationRes(page.TotalItems, page.Items.Count, (page.PageNumber - 1) * page.PageSize, page.PageSize);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = TaskControllerMS.GetList.Exception;
                Logger.LogError(ex, "Get task list failed");
                return InternalServerError(response);
            }
        }

        // f12 §3: one project's tasks, the same filters as GET tasks (the
        // request's own projectId is ignored: the route names the project).
        // A non-member gets Project.Get.NotFound, never an empty page.
        [HttpGet]
        [Route("~/api/v{version:apiVersion}/projects/{projectId:long}/tasks")]
        [ProducesResponseType(typeof(PaginationResultRes<List<TaskSummaryRes>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetProjectList([FromRoute] long projectId, [FromQuery] TaskGetListReq request)
        {
            var response = new PaginationResultRes<List<TaskSummaryRes>>();

            try
            {
                var actorUserId = this.User.Claims.GetUserId();

                var (errorCode, page) = await taskService.GetProjectList(projectId, request.Status, request.IsOverdue, request.AssigneeId, request.ReviewQueue, request.ReviewerId, request.Start, request.Length, actorUserId, request.Sort);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;
                    return BusinessFailure(response);
                }

                response.Success = true;
                response.Result = Mapper.Map<List<TaskSummaryRes>>(page!.Items);
                response.Pagination = new PaginationRes(page.TotalItems, page.Items.Count, (page.PageNumber - 1) * page.PageSize, page.PageSize);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = TaskControllerMS.GetList.Exception;
                Logger.LogError(ex, "Get project {ProjectId} task list failed", projectId);
                return InternalServerError(response);
            }
        }

        // f12 "Task search (topbar)": one project's tasks by title or #id. A
        // non-member and Admin get Project.Get.NotFound, like the list above.
        [HttpGet]
        [Route("~/api/v{version:apiVersion}/projects/{projectId:long}/tasks/search")]
        [ProducesResponseType(typeof(ResultRes<List<TaskSearchItemRes>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Search([FromRoute] long projectId, [FromQuery] TaskSearchReq request)
        {
            var response = new ResultRes<List<TaskSearchItemRes>>();

            try
            {
                var actorUserId = this.User.Claims.GetUserId();

                var (errorCode, items) = await taskService.Search(projectId, request.Q, request.Limit, actorUserId);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;
                    return BusinessFailure(response);
                }

                response.Success = true;
                response.Result = Mapper.Map<List<TaskSearchItemRes>>(items);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = TaskControllerMS.Search.Exception;
                Logger.LogError(ex, "Search tasks in project {ProjectId} failed", projectId);
                return InternalServerError(response);
            }
        }

        [HttpPut]
        [Route("{id:long}")]
        [ProducesResponseType(typeof(ResultRes<TaskDetailRes>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Update([FromRoute] long id, TaskUpdateReq request)
        {
            var response = new ResultRes<TaskDetailRes>();

            try
            {
                var actorUserId = this.User.Claims.GetUserId();

                var (errorCode, task) = await taskService.Update(id, Mapper.Map<TaskUpdateReqDto>(request), actorUserId);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;
                    return BusinessFailure(response);
                }

                response.Success = true;
                response.Result = Mapper.Map<TaskDetailRes>(task);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = TaskControllerMS.Update.Exception;
                Logger.LogError(ex, "Update task {Id} failed", id);
                return InternalServerError(response);
            }
        }

        [HttpPut]
        [Route("{id:long}/priority")]
        [ProducesResponseType(typeof(ResultRes<TaskDetailRes>), StatusCodes.Status200OK)]
        public async Task<IActionResult> UpdatePriority([FromRoute] long id, TaskUpdatePriorityReq request)
        {
            var response = new ResultRes<TaskDetailRes>();

            try
            {
                var actorUserId = this.User.Claims.GetUserId();

                var (errorCode, task) = await taskService.UpdatePriority(id, Mapper.Map<TaskUpdatePriorityReqDto>(request), actorUserId);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;
                    return BusinessFailure(response);
                }

                response.Success = true;
                response.Result = Mapper.Map<TaskDetailRes>(task);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = TaskControllerMS.UpdatePriority.Exception;
                Logger.LogError(ex, "Update priority of task {Id} failed", id);
                return InternalServerError(response);
            }
        }

        [HttpPut]
        [Route("{id:long}/due-date")]
        [ProducesResponseType(typeof(ResultRes<TaskDetailRes>), StatusCodes.Status200OK)]
        public async Task<IActionResult> UpdateDueDate([FromRoute] long id, TaskUpdateDueDateReq request)
        {
            var response = new ResultRes<TaskDetailRes>();

            try
            {
                var actorUserId = this.User.Claims.GetUserId();

                var (errorCode, task) = await taskService.UpdateDueDate(id, Mapper.Map<TaskUpdateDueDateReqDto>(request), actorUserId);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;
                    return BusinessFailure(response);
                }

                response.Success = true;
                response.Result = Mapper.Map<TaskDetailRes>(task);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = TaskControllerMS.UpdateDueDate.Exception;
                Logger.LogError(ex, "Update due date of task {Id} failed", id);
                return InternalServerError(response);
            }
        }

        [HttpPut]
        [Route("{id:long}/assignee")]
        [ProducesResponseType(typeof(ResultRes<TaskDetailRes>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Assign([FromRoute] long id, TaskAssignReq request)
        {
            var response = new ResultRes<TaskDetailRes>();

            try
            {
                var actorUserId = this.User.Claims.GetUserId();

                var (errorCode, task, errorMessage) = await taskService.Assign(id, Mapper.Map<TaskAssignReqDto>(request), actorUserId);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;

                    // f02-capacity.md Technical contract T4 [SIGN-OFF]: same
                    // pattern as Move - *.CapacityReached fills the
                    // envelope's Error with the formatted message.
                    if (!string.IsNullOrEmpty(errorMessage))
                    {
                        response.Error = errorMessage;
                    }

                    return BusinessFailure(response);
                }

                response.Success = true;
                response.Result = Mapper.Map<TaskDetailRes>(task);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = TaskControllerMS.Assign.Exception;
                Logger.LogError(ex, "Assign task {Id} failed", id);
                return InternalServerError(response);
            }
        }

        // ADR 0009 / f11 R1: between Assign and Delete (f11-backend-lead.md
        // "Placement in TasksController.cs") - keeps clear of
        // chore/f01-trim-data's hunks in Create/Update/Reopen.
        [HttpPut]
        [Route("{id:long}/take-review")]
        [ProducesResponseType(typeof(ResultRes<TaskDetailRes>), StatusCodes.Status200OK)]
        public async Task<IActionResult> TakeReview([FromRoute] long id, TaskTakeReviewReq request)
        {
            var response = new ResultRes<TaskDetailRes>();

            try
            {
                var actorUserId = this.User.Claims.GetUserId();

                var (errorCode, task) = await taskService.TakeReview(id, Mapper.Map<TaskTakeReviewReqDto>(request), actorUserId);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;
                    return BusinessFailure(response);
                }

                response.Success = true;
                response.Result = Mapper.Map<TaskDetailRes>(task);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = TaskControllerMS.TakeReview.Exception;
                Logger.LogError(ex, "Take review of task {Id} failed", id);
                return InternalServerError(response);
            }
        }

        // ADR 0010 / f11 Amendment A1: between TakeReview and StepOffReview
        // (f11-backend-lead.md "Placement in TasksController.cs").
        [HttpPut]
        [Route("{id:long}/finish-review")]
        [ProducesResponseType(typeof(ResultRes<TaskDetailRes>), StatusCodes.Status200OK)]
        public async Task<IActionResult> FinishReview([FromRoute] long id, TaskFinishReviewReq request)
        {
            var response = new ResultRes<TaskDetailRes>();

            try
            {
                var actorUserId = this.User.Claims.GetUserId();

                var (errorCode, task) = await taskService.FinishReview(id, Mapper.Map<TaskFinishReviewReqDto>(request), actorUserId);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;
                    return BusinessFailure(response);
                }

                response.Success = true;
                response.Result = Mapper.Map<TaskDetailRes>(task);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = TaskControllerMS.FinishReview.Exception;
                Logger.LogError(ex, "Finish review of task {Id} failed", id);
                return InternalServerError(response);
            }
        }

        // f11 contradiction 8: chore/f01-trim-data is not in this branch (user-
        // confirmed), so this action follows main - no TrimData() call, unlike
        // Reopen would if that branch had landed. ADR 0010 / f11 Amendment A1:
        // renamed from ReleaseReview (route and codes - unreleased, no break).
        [HttpPut]
        [Route("{id:long}/step-off-review")]
        [ProducesResponseType(typeof(ResultRes<TaskDetailRes>), StatusCodes.Status200OK)]
        public async Task<IActionResult> StepOffReview([FromRoute] long id, TaskStepOffReviewReq request)
        {
            var response = new ResultRes<TaskDetailRes>();

            try
            {
                var actorUserId = this.User.Claims.GetUserId();

                var (errorCode, task) = await taskService.StepOffReview(id, Mapper.Map<TaskStepOffReviewReqDto>(request), actorUserId);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;
                    return BusinessFailure(response);
                }

                response.Success = true;
                response.Result = Mapper.Map<TaskDetailRes>(task);
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = TaskControllerMS.StepOffReview.Exception;
                Logger.LogError(ex, "Step off review of task {Id} failed", id);
                return InternalServerError(response);
            }
        }

        [HttpDelete]
        [Route("{id:long}")]
        [ProducesResponseType(typeof(ExecutionRes), StatusCodes.Status200OK)]
        public async Task<IActionResult> Delete([FromRoute] long id, [FromQuery] [Required] Guid version)
        {
            var response = new ExecutionRes();

            try
            {
                var actorUserId = this.User.Claims.GetUserId();

                var errorCode = await taskService.Delete(id, version, actorUserId);

                if (!string.IsNullOrEmpty(errorCode))
                {
                    response.ErrorCode = errorCode;
                    return BusinessFailure(response);
                }

                response.Success = true;
                return Ok(response);
            }
            catch (Exception ex)
            {
                response.ErrorCode = TaskControllerMS.Delete.Exception;
                Logger.LogError(ex, "Delete task {Id} failed", id);
                return InternalServerError(response);
            }
        }
    }
}
