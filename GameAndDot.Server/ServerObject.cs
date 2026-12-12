using DotAndGame.Shared;
using DotAndGame.Shared.Game;
using GameAndDot.Server.Game;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace GameAndDot.Server
{
    public class ServerObject
    {
        private readonly TcpListener listener;
        private readonly List<ClientObject> clients = new();
        private readonly List<Player> players = new();

        private readonly object sync = new();
        private readonly SemaphoreSlim order = new(1, 1);

        public GameRoom gameRoom { get; }

        public ServerObject()
        {
            Settings settings = ReadJson();
            listener = new TcpListener(IPAddress.Any, int.Parse(settings.Port!));
            gameRoom = new GameRoom(this);
        }

        protected internal List<Player> GetPlayers()
        {
            lock (sync) return players.ToList();
        }

        private ClientObject? FindClient(string playerId)
        {
            lock (sync) return clients.FirstOrDefault(c => c.Id == playerId);
        }

        protected internal async Task SendToPlayerAsync(string playerId, GameMessage msg)
        {
            var client = FindClient(playerId);
            if (client == null) return;
            try { await client.SendAsync(msg); }
            catch (Exception ex) { Console.WriteLine($"[send {playerId}] {ex.Message}"); }
        }

        protected internal async Task BroadcastAsync(GameMessage msg, string? exceptId = null)
        {
            List<ClientObject> snapshot;
            lock (sync) snapshot = clients.ToList();

            foreach (var client in snapshot)
            {
                if (client.Id == exceptId) continue;
                try { await client.SendAsync(msg); }
                catch (Exception ex) { Console.WriteLine($"[broadcast {client.Id}] {ex.Message}"); }
            }
        }

        protected internal async Task<string?> AddPlayerAsync(Player player, ClientObject joiningClient)
        {
            await order.WaitAsync();
            try
            {
                string? error = null;
                lock (sync)
                {
                    if (players.Count >= GameRules.PlayerCount)
                        error = "В игре уже 4 игрока.";
                    else if (!string.IsNullOrEmpty(player.Email)
                        && players.Any(p => p.Email.Equals(player.Email, StringComparison.OrdinalIgnoreCase)))
                        error = "Игрок с такой почтой уже подключён.";
                    else if (players.Any(p => p.Name.Equals(player.Name, StringComparison.OrdinalIgnoreCase)))
                        error = "Игрок с таким именем уже подключён.";
                    else
                        players.Add(player);
                }

                if (error != null)
                {
                    await joiningClient.SendAsync(
                        new GameMessage { Type = "error", Reason = error });
                    return error;
                }

                await SendToPlayerAsync(player.Id, new GameMessage
                {
                    Type = "welcome",
                    PlayerId = player.Id,
                    Name = player.Name,
                });

                await BroadcastAsync(new GameMessage { Type = "players", Players = GetPlayers() });
                await gameRoom.OnPlayerConnectedAsync(player);
                return null;
            }
            finally { order.Release(); }
        }

        protected internal Task HandleGameMessageAsync(Player player, GameMessage msg)
            => gameRoom.HandleAsync(player, msg);

        protected internal async Task RemoveConnectionAsync(string connectionId)
        {
            ClientObject? client;
            Player? player;

            await order.WaitAsync();
            try
            {
                lock (sync)
                {
                    client = clients.FirstOrDefault(c => c.Id == connectionId);
                    if (client != null) clients.Remove(client);

                    player = players.FirstOrDefault(p => p.Id == connectionId);
                    if (player != null) players.Remove(player);
                }

                client?.Close();

                if (player != null)
                    await gameRoom.OnPlayerDisconnectedAsync(player);

                await BroadcastAsync(new GameMessage { Type = "players", Players = GetPlayers() });
            }
            finally { order.Release(); }
        }

        protected internal async Task ListenAsync()
        {
            try
            {
                listener.Start();
                Console.WriteLine("Сервер запущен. Ожидание подключений...");

                while (true)
                {
                    var tcpClient = await listener.AcceptTcpClientAsync();
                    var client = new ClientObject(tcpClient, this);
                    lock (sync) clients.Add(client);
                    _ = client.ProcessAsync();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);
            }
            finally
            {
                Disconnect();
            }
        }

        protected internal void Disconnect()
        {
            lock (sync)
                foreach (var client in clients)
                    client.Close();
            listener.Stop();
        }

        protected Settings ReadJson()
        {
            var path = Path.Combine(AppContext.BaseDirectory, "Settings.Json");
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<Settings>(json)!;
        }
    }
}
