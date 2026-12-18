using CyberManagement.Application.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using System.ComponentModel.DataAnnotations;

namespace CyberManagement.API.ExceptionHandling;

// Ánh xạ lỗi Application sang HTTP; lỗi hệ thống chỉ ghi log, không lộ chi tiết nội bộ cho client.
public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && context.RequestAborted.IsCancellationRequested)
            return false;

        if (exception is OpggProviderException provider)
        {
            if (provider.RetryAfter is { } retryAfter) context.Response.Headers.RetryAfter = retryAfter;
            else if (provider.Status == 429) context.Response.Headers.RetryAfter = "60";
            await Results.Json(new { message = provider.Message }, statusCode: provider.Status).ExecuteAsync(context);
            return true;
        }

        if (exception is TeamBalanceException balance)
        {
            var code = balance.Code;
            var httpStatus = code switch
            {
                "ValidationError" => 400, "TournamentNotFound" => 404,
                "VersionConflict" or "TeamPlanInvalid" or "TeamSizeMismatch" or "TeamsAlreadyFormed" or "TournamentLocked"
                    or "TeamNameConflict" or "TeamPlanMismatch" or "InvalidPlanToken" or "IdempotencyConflict" => 409,
                "UNSUPPORTED_GAME_OR_SIZE" or "STATS_UNAVAILABLE" or "STATS_STALE" or "STATS_SCOPE_MISMATCH" or "ROLE_CONSTRAINT_UNSATISFIABLE" => 422,
                "MODEL_UNAVAILABLE" or "PreviewUnavailable" => 503,
                _ => 500
            };
            await Results.Problem(statusCode: httpStatus, detail: balance.Message, instance: context.Request.Path,
                extensions: new Dictionary<string, object?> { ["code"] = code, ["traceId"] = context.TraceIdentifier }).ExecuteAsync(context);
            return true;
        }

        var status = exception switch
        {
            PaymentUnavailableException => StatusCodes.Status503ServiceUnavailable,
            EntityNotFoundException => StatusCodes.Status404NotFound,
            BusinessRuleException => StatusCodes.Status409Conflict,
            ConflictException => StatusCodes.Status409Conflict,
            ValidationException => StatusCodes.Status400BadRequest,
            ArgumentException => StatusCodes.Status400BadRequest,
            UnauthorizedAccessException => context.User.Identity?.IsAuthenticated == true
                ? StatusCodes.Status403Forbidden : StatusCodes.Status401Unauthorized,
            _ => StatusCodes.Status500InternalServerError
        };
        var title = status switch
        {
            400 => "Dữ liệu không hợp lệ",
            401 => "Chưa đăng nhập",
            403 => "Không có quyền truy cập",
            404 => "Không tìm thấy dữ liệu",
            409 => "Không thể thực hiện thao tác",
            503 => "Cổng thanh toán chưa sẵn sàng",
            _ => "Lỗi hệ thống"
        };
        if (status == 500)
            logger.LogError(exception, "Lỗi xử lý API {Path}; TraceId: {TraceId}", context.Request.Path, context.TraceIdentifier);

        var extensions = new Dictionary<string, object?> { ["traceId"] = context.TraceIdentifier };
        if (exception is OrderRuleException orderError) extensions["code"] = orderError.Code;
        await Results.Problem(statusCode: status, title: title,
            detail: status == 500 ? "Đã xảy ra lỗi hệ thống. Vui lòng thử lại sau." : exception.Message,
            instance: context.Request.Path,
            extensions: extensions)
            .ExecuteAsync(context);
        return true;
    }
}
