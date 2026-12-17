using SignalRTask.Models;

namespace SignalRTask.Hubs;

public interface IChatClient
{
    Task ReceiveMessage(ChatMessage message);
    Task ReceiveHistory(string roomName, IReadOnlyList<ChatMessage> history);
    Task ReceivePrivateMessage(PrivateMessageDto message);
    Task UserTyping(string username, string roomName);
    Task UserCountChanged(int count);
    Task PresenceChanged(int userId, string username, bool online, int onlineCount);
}