using System;

public enum WorldActionKind
{
    MoveToPOI,
    LookAt,
    PlayEmote,
    Speak,
    Wait
}

public enum WorldActionStatus
{
    Success,
    Failure,
    Cancelled
}

public sealed class WorldActionRequest
{
    public string RequestId { get; }
    public WorldActionKind Kind { get; }
    public string POIId { get; }
    public string Parameter { get; }
    public float DurationSeconds { get; }
    public float TimeoutSeconds { get; }
    internal VendingAnimationPlayback.Request VendingAnimation { get; set; }

    public WorldActionRequest(
        WorldActionKind kind,
        string poiId = null,
        string parameter = null,
        float durationSeconds = 0f,
        float timeoutSeconds = 12f,
        string requestId = null)
    {
        RequestId = requestId ?? Guid.NewGuid().ToString("N");
        Kind = kind;
        POIId = poiId;
        Parameter = parameter;
        DurationSeconds = durationSeconds;
        TimeoutSeconds = timeoutSeconds;
    }
}

public sealed class WorldActionResult
{
    public string RequestId { get; }
    public WorldActionStatus Status { get; }
    public string Detail { get; }

    public WorldActionResult(
        string requestId,
        WorldActionStatus status,
        string detail)
    {
        RequestId = requestId;
        Status = status;
        Detail = detail;
    }
}
