namespace ServiceLib.Models.Dto;

/// <summary>
/// Result of a string download that also keeps the HTTP response headers
/// (subscription panels send traffic/expiry metadata in headers).
/// </summary>
/// <param name="Content">Response body, or null when nothing could be downloaded.</param>
/// <param name="Headers">Response and content headers, case-insensitive. Empty when unavailable.</param>
/// <param name="StatusCode">HTTP status of the direct request, or null when no response was received.</param>
public sealed record DownloadStringResult(
    string? Content,
    IReadOnlyDictionary<string, string> Headers,
    HttpStatusCode? StatusCode)
{
    /// <summary>True when the server answered (any status), i.e. the failure was not a network error.</summary>
    public bool ResponseReceived => StatusCode is not null || Content.IsNotEmpty();
}
