namespace DefaulterDetectionSystem.Models;

public sealed record Actor(Guid UserId, Guid? BusinessId, string Role);
