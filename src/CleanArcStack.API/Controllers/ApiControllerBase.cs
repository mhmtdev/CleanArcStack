using CleanArcStack.API.Common;
using CleanArcStack.Application.Common.Models;
using Mediator;
using Microsoft.AspNetCore.Mvc;

namespace CleanArcStack.API.Controllers;

[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    private IMediator? _mediator;

    protected IMediator Sender =>
        _mediator ??= HttpContext.RequestServices.GetRequiredService<IMediator>();

    protected string TraceId => HttpContext.TraceIdentifier;

    protected IActionResult OkResponse<T>(T data) =>
        Ok(ApiResponse<T>.Ok(data, TraceId));

    protected IActionResult NoContentResponse() =>
        NoContent();

    protected IActionResult FromResult<T>(Result<T> result) =>
        result.IsSuccess
            ? OkResponse(result.Value)
            : ErrorResponse(result.Error);

    protected IActionResult FromResult(Result result) =>
        result.IsSuccess
            ? NoContentResponse()
            : ErrorResponse(result.Error);

    protected IActionResult CreatedResponse<T>(string routeName, object routeValues, T data) =>
        CreatedAtRoute(routeName, routeValues, ApiResponse<T>.Ok(data, TraceId));

    protected IActionResult PagedResponse<T>(PagedResult<T> paged) =>
        Ok(new ApiResponse<IReadOnlyList<T>>
        {
            Success = true,
            Data = paged.Items,
            TraceId = TraceId,
            Pagination = PaginationMeta.From(paged.Page, paged.PageSize, paged.TotalCount)
        });

    protected IActionResult ErrorResponse(Error error) =>
        StatusCode(MapStatus(error.Code),
            ApiResponse<object>.Fail(new ApiError(error.Code, error.Description), TraceId));

    private static int MapStatus(string code) => code switch
    {
        var c when c.EndsWith("NotFound")     => 404,
        var c when c.EndsWith("Conflict")     => 409,
        var c when c.EndsWith("Unauthorized") => 401,
        var c when c.EndsWith("Forbidden")    => 403,
        _                                     => 422
    };
}

