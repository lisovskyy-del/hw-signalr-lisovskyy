using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using SignalRTask.Data;
using SignalRTask.Models;
using SignalRTask.Services;

namespace SignalRTask.Hubs;

[Authorize]
public class ChatHub : Hub<IChatClient>
{
    private readonly PresenceTracker _presence;
    private readonly AppDbContext _db;

    public ChatHub(PresenceTracker presence, AppDbContext db)
    {
        _presence = presence;
        _db = db;
    }

    private int GetUserId()
    {
        var raw = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(raw, out var userId))
            throw new HubException("Не вдалося визначити ідентифікатор користувача.");
        return userId;
    }

    private string GetUsername()
    {
        return Context.User?.FindFirstValue(ClaimTypes.Name)
            ?? throw new HubException("Не вдалося визначити ім'я користувача.");
    }

    public async Task JoinRoom(string roomName)
    {
        if (string.IsNullOrWhiteSpace(roomName))
            throw new HubException("Назва кімнати не може бути порожньою.");

        var room = roomName.Trim();
        var username = GetUsername();

        await Groups.AddToGroupAsync(Context.ConnectionId, room);

        var recentStored = await _db.Messages
            .AsNoTracking()
            .Where(m => m.RoomName == room && m.RecipientUserId == null)
            .OrderByDescending(m => m.Id)
            .Take(20)
            .ToListAsync();

        recentStored.Reverse();

        var history = recentStored
            .Select(m => ChatMessage.CreateChat(m.SenderUsername, m.Text, m.RoomName, m.CreatedAt))
            .ToList();

        await Clients.Caller.ReceiveHistory(room, history);

        await Clients.Group(room).ReceiveMessage(
            ChatMessage.CreateSystem($"{username} увійшов до кімнати «{room}»", room));
    }

    public async Task LeaveRoom(string roomName)
    {
        if (string.IsNullOrWhiteSpace(roomName))
            return;

        var room = roomName.Trim();
        var username = GetUsername();

        await Groups.RemoveFromGroupAsync(Context.ConnectionId, room);
        await Clients.Group(room).ReceiveMessage(
            ChatMessage.CreateSystem($"{username} покинув кімнату «{room}»", room));
    }

    public async Task SendMessageToRoom(string roomName, string text)
    {
        if (string.IsNullOrWhiteSpace(roomName))
            throw new HubException("Назва кімнати обов'язкова.");

        var trimmed = text?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed))
            throw new HubException("Повідомлення не може бути порожнім.");

        if (trimmed.Length > 1000)
            throw new HubException("Довжина повідомлення не повинна перевищувати 1000 символів.");

        var room = roomName.Trim();
        var userId = GetUserId();
        var username = GetUsername();

        var entity = new StoredChatMessage
        {
            RoomName = room,
            SenderUserId = userId,
            SenderUsername = username,
            RecipientUserId = null,
            Text = trimmed,
            CreatedAt = DateTimeOffset.UtcNow
        };

        _db.Messages.Add(entity);
        await _db.SaveChangesAsync();

        var dto = ChatMessage.CreateChat(username, trimmed, room, entity.CreatedAt);
        await Clients.Group(room).ReceiveMessage(dto);
    }

    public async Task SendPrivateMessage(int recipientUserId, string text)
    {
        var trimmed = text?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed))
            throw new HubException("Приватне повідомлення не може бути порожнім.");

        if (trimmed.Length > 1000)
            throw new HubException("Довжина повідомлення не повинна перевищувати 1000 символів.");

        var senderId = GetUserId();
        var senderUsername = GetUsername();

        var recipientExists = await _db.Users.AnyAsync(u => u.Id == recipientUserId);
        if (!recipientExists)
            throw new HubException("Користувача-отримувача не знайдено.");

        var entity = new StoredChatMessage
        {
            RoomName = null,
            SenderUserId = senderId,
            SenderUsername = senderUsername,
            RecipientUserId = recipientUserId,
            Text = trimmed,
            CreatedAt = DateTimeOffset.UtcNow
        };

        _db.Messages.Add(entity);
        await _db.SaveChangesAsync();

        var dto = new PrivateMessageDto(
            entity.Id,
            senderId,
            senderUsername,
            recipientUserId,
            trimmed,
            entity.CreatedAt
        );

        await Clients.User(recipientUserId.ToString()).ReceivePrivateMessage(dto);
        if (senderId != recipientUserId)
        {
            await Clients.User(senderId.ToString()).ReceivePrivateMessage(dto);
        }
    }

    public async Task StartTyping(string roomName)
    {
        if (string.IsNullOrWhiteSpace(roomName))
            return;

        var username = GetUsername();
        await Clients.OthersInGroup(roomName.Trim()).UserTyping(username, roomName.Trim());
    }

    public override async Task OnConnectedAsync()
    {
        var userId = GetUserId();
        var username = GetUsername();
        var (becameOnline, onlineCount) = _presence.UserConnected(userId.ToString(), Context.ConnectionId);

        if (becameOnline)
        {
            await Clients.All.PresenceChanged(userId, username, true, onlineCount);
        }

        await Clients.All.UserCountChanged(onlineCount);
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var rawUserId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        var username = Context.User?.FindFirstValue(ClaimTypes.Name) ?? "Користувач";

        if (int.TryParse(rawUserId, out var userId))
        {
            var (becameOffline, onlineCount) = _presence.UserDisconnected(userId.ToString(), Context.ConnectionId);
            if (becameOffline)
            {
                await Clients.All.PresenceChanged(userId, username, false, onlineCount);
            }

            await Clients.All.UserCountChanged(onlineCount);
        }

        await base.OnDisconnectedAsync(exception);
    }
}