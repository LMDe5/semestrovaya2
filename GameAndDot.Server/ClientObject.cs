using DotAndGame.Shared;
using System.Net.Sockets;

namespace GameAndDot.Server
{
    public class ClientObject
    {
        protected internal string Id { get; } = Guid.NewGuid().ToString();

        private readonly TcpClient client;
        private readonly ServerObject server;
        private readonly NetworkStream stream;
        private readonly SemaphoreSlim send = new(1, 1);

        public ClientObject(TcpClient tcpClient, ServerObject serverObject)
        {
            client = tcpClient;
            server = serverObject;
            stream = tcpClient.GetStream();
        }

        protected internal async Task SendAsync(GameMessage msg)
        {
            await send.WaitAsync();
            try
            {
                await GraalProtocol.WriteAsync(stream, msg);
                await stream.FlushAsync();
            }
            finally { send.Release(); }
        }

        public async Task ProcessAsync()
        {
            Player? player = null;
            try
            {
                var join = await GraalProtocol.ReadAsync(stream);
                if (join == null || string.IsNullOrWhiteSpace(join.Name)) return;

                player = new Player
                {
                    Id = Id,
                    Name = join.Name.Trim(),
                    Email = join.Email?.Trim() ?? "",
                };

                var error = await server.AddPlayerAsync(player, this);
                if (error != null)
                {
                    await Task.Delay(300);
                    return;
                }

                while (true)
                {
                    var incoming = await GraalProtocol.ReadAsync(stream);
                    if (incoming == null) break;

                    // фильтровать типы не нужно: GameRoom сам игнорирует чужие
                    await server.HandleGameMessageAsync(player, incoming);
                }
            }
            catch (Exception e)
            {
                Console.WriteLine(e.Message);
            }
            finally
            {
                await server.RemoveConnectionAsync(Id);
            }
        }

        protected internal void Close()
        {
            try { stream.Close(); client.Close(); }
            catch { }
        }
    }
}
