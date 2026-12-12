using AutoMapper;
using TaskFlow.Api.Models.Responses.Base;
using TaskFlow.Common.Constants.Messages;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TaskFlow.Api.Controllers
{
    [Authorize]
    [ApiController]
    public class BaseController(
        ILogger<BaseController> logger,
        IMapper mapper) : ControllerBase
    {
        protected IMapper Mapper { get; } = mapper;
        protected ILogger<BaseController> Logger { get; } = logger;

        [NonAction]
        protected IActionResult InternalServerError(object? data)
        {
            if (data is ExecutionRes apiResult)
            {
                apiResult.Error = string.IsNullOrEmpty(apiResult.Error)
                    ? "Something went wrong. Please try again later"
                    : apiResult.Error;
            }

            return StatusCode(StatusCodes.Status500InternalServerError, data);
        }

        // f12 §4.1: a project member whose project role lacks the permission
        // gets 403 + Project.Access.Forbidden; every other business failure
        // keeps the house 400 + error code (not-found included, spec §14).
        [NonAction]
        protected IActionResult BusinessFailure(ExecutionRes response)
        {
            if (response.ErrorCode == ProjectControllerMS.Access.Forbidden)
            {
                return StatusCode(StatusCodes.Status403Forbidden, response);
            }

            return BadRequest(response);
        }
    }
}
