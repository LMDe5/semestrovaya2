using DotAndGame.Shared;
using System.Net.Sockets;

namespace GameAndDot.Services
{
    /// <summary>
    /// TCP-клиент «Тайного Грааля»: свои бинарные кадры + AES-256-CBC.
    /// Шлёт и читает <see cref="GameMessage"/> в фоновом потоке.
    /// </summary>
    public sealed class GraalClient : IDisposable
    {
        private TcpClient? _client;
        private NetworkStream? _stream;
        private readonly SemaphoreSlim _send = new(1, 1);
        private bool _disposed;

        /// <summary>Пришло игровое сообщение от сервера.</summary>
        public event Action<GameMessage>? MessageReceived;

        /// <summary>Соединение потеряно.</summary>
        public event Action? ConnectionLost;

        /// <summary>Подключиться и отправить никнейм (первое сообщение).</summary>
        public async Task ConnectAsync(string host, int port, string name, string email)
        {
            if (_client != null)
                throw new InvalidOperationException("Клиент уже подключён.");

            var client = new TcpClient();
            try
            {
                await client.ConnectAsync(host, port);

                _stream = client.GetStream();
                _client = client;

                // Первое сообщение — никнейм и почта (регистрация в комнате).
                await SendAsync(new GameMessage { Type = "join", Name = name, Email = email });

                _ = ReceiveLoopAsync();
            }
            catch
            {
                client.Dispose();
                throw;
            }
        }

        /// <summary>Отправить игровое сообщение.</summary>
        public async Task SendAsync(GameMessage msg)
        {
            if (_stream == null)
                throw new InvalidOperationException("Нет подключения к серверу.");

            await _send.WaitAsync();
            try
            {
                await GraalProtocol.WriteAsync(_stream, msg);
            }
            finally { _send.Release(); }
        }

        public Task SendAsync(string type) =>
            SendAsync(new GameMessage { Type = type });

        private async Task ReceiveLoopAsync()
        {
            try
            {
                while (_stream != null)
                {
                    var msg = await GraalProtocol.ReadAsync(_stream);
                    if (msg == null)
                    {
                        // сервер закрыл соединение (например, отказ в никнейме)
                        ConnectionLost?.Invoke();
                        break;
                    }
                    MessageReceived?.Invoke(msg);
                }
            }
            catch (IOException) { ConnectionLost?.Invoke(); }
            catch (ObjectDisposedException) { /* закрыли сами */ }
            catch (InvalidOperationException) { /* закрыли сами */ }
            catch (InvalidDataException) { ConnectionLost?.Invoke(); }
            finally
            {
                // соединение закончено — разрешаем подключиться заново
                _stream = null;
                _client = null;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            try { _stream?.Dispose(); _client?.Dispose(); }
            catch { /* уже закрыто */ }

            _stream = null;
            _client = null;
        }
    }
}
