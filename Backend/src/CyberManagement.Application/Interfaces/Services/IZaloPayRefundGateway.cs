using CyberManagement.Application.DTOs.Payments;

namespace CyberManagement.Application.Interfaces.Services;

public interface IZaloPayRefundGateway
{
    bool Enabled { get; }
    int AppId { get; }
    Task<GatewayRefundResult> RefundAsync(int appId, string merchantRefundId, string originalTransactionId,
        decimal amount, CancellationToken ct);
    Task<GatewayRefundResult> QueryRefundAsync(int appId, string merchantRefundId, CancellationToken ct);
}
