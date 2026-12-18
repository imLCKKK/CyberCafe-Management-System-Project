namespace CyberManagement.Application.Exceptions;

public sealed class OpggProviderException(int status, string message, string? retryAfter = null) : Exception(message)
{
    public int Status { get; } = status;
    public string? RetryAfter { get; } = retryAfter;
}
