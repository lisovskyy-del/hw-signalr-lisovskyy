namespace SignalRTask.Models;

public enum MessageType
{
    Chat = 0,
    System = 1,
    Error = 2
}

public class AppUser
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;

    public string PasswordHash { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class StoredChatMessage
{
    public int Id { get; set; }
    public string? RoomName { get; set; }
    public int SenderUserId { get; set; }
    public string SenderUsername { get; set; } = string.Empty;
    public int? RecipientUserId { get; set; }
    public string Text { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public record ChatMessage(
    string Id,
    string Username,
    string Text,
    MessageType Type,
    DateTimeOffset Timestamp,
    string? RoomName = null
)
{
    public static ChatMessage CreateSystem(string text, string? roomName = null) => new(
        Id: Guid.NewGuid().ToString("N")[..8],
        Username: "System",
        Text: text,
        Type: MessageType.System,
        Timestamp: DateTimeOffset.UtcNow,
        RoomName: roomName
    );

    public static ChatMessage CreateChat(
        string username,
        string text,
        string? roomName = null,
        DateTimeOffset? timestamp = null) => new(
        Id: Guid.NewGuid().ToString("N")[..8],
        Username: username,
        Text: text,
        Type: MessageType.Chat,
        Timestamp: timestamp ?? DateTimeOffset.UtcNow,
        RoomName: roomName
    );
}

public record PrivateMessageDto(
    int Id,
    int SenderUserId,
    string SenderUsername,
    int RecipientUserId,
    string Text,
    DateTimeOffset CreatedAt
);

public record UserSummaryDto(
    int Id,
    string Username,
    bool Online
);

public record AuthRequest(string Username, string Password);

public record AuthResponse(string AccessToken, UserSummaryDto User);

public record AnnounceRequest(string Text, string? Room = null);