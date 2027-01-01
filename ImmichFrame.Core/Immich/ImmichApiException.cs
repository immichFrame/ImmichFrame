using ImmichFrame.Core.Exceptions;

namespace ImmichFrame.Core.Immich;

/// <summary>A call to the Immich API failed: a non-success status code or an unusable response.</summary>
public class ImmichApiException(string operation, int statusCode, string? response, string? message = null)
    : ImmichFrameException(message ?? $"Immich returned HTTP {statusCode} for {operation}.")
{
    public string Operation { get; } = operation;

    public int StatusCode { get; } = statusCode;

    /// <summary>The response body, if Immich sent one.</summary>
    public string? Response { get; } = response;
}
