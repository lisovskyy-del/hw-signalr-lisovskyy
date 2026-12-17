using System.Collections.Concurrent;

namespace SignalRTask.Services;

public class PresenceTracker
{
    private readonly ConcurrentDictionary<string, HashSet<string>> _userConnections = new();

    public (bool BecameOnline, int OnlineCount) UserConnected(string userId, string connectionId)
    {
        var becameOnline = false;

        lock (_userConnections)
        {
            if (!_userConnections.TryGetValue(userId, out var connections))
            {
                connections = new HashSet<string>();
                _userConnections[userId] = connections;
                becameOnline = true;
            }

            connections.Add(connectionId);
            return (becameOnline, _userConnections.Count);
        }
    }

    public (bool BecameOffline, int OnlineCount) UserDisconnected(string userId, string connectionId)
    {
        var becameOffline = false;

        lock (_userConnections)
        {
            if (_userConnections.TryGetValue(userId, out var connections))
            {
                connections.Remove(connectionId);
                if (connections.Count == 0)
                {
                    _userConnections.TryRemove(userId, out _);
                    becameOffline = true;
                }
            }

            return (becameOffline, _userConnections.Count);
        }
    }

    public bool IsOnline(int userId)
    {
        lock (_userConnections)
        {
            return _userConnections.ContainsKey(userId.ToString());
        }
    }

    public int OnlineUsersCount
    {
        get
        {
            lock (_userConnections)
            {
                return _userConnections.Count;
            }
        }
    }
}