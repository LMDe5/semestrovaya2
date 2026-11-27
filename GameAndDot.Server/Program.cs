using GameAndDot.Server;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

Settings settings;
List<IPEndPoint> clients = new List<IPEndPoint>();

ReadJson();

IPAddress localAddress = IPAddress.Parse(settings.IpAddress);
int localPort = int.Parse(settings.Port);
Console.Write("Введите свое имя: ");
string? username = Console.ReadLine();

Console.WriteLine();

Task.Run(ReceiveMessageAsync);
await SendMessageAsync();

// отправка сообщений в группу
async Task SendMessageAsync()
{
    using Socket sender = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
    Console.WriteLine("Для отправки сообщений введите сообщение и нажмите Enter");
    // отправляем сообщения
    while (true)
    {
        var message = Console.ReadLine(); // сообщение для отправки
        // если введена пустая строка, выходим из цикла и завершаем ввод сообщений
        if (string.IsNullOrWhiteSpace(message)) { break; }
        // иначе добавляем к сообщению имя пользователя
        message = $"{username}: {message}";
        byte[] data = Encoding.UTF8.GetBytes(message);
        // и отправляем всем клиентам :з
        foreach (var client  in clients.ToArray())
        {
            await sender.SendToAsync(data, client);
        }
    }
}
// отправка сообщений
async Task ReceiveMessageAsync()
{
    byte[] data = new byte[65535]; // буфер для получаемых данных
    // сокет для прослушки сообщений
    using Socket receiver = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
    // запускаем получение сообщений по адресу 127.0.0.1:localPort
    receiver.Bind(new IPEndPoint(localAddress, localPort));
    while (true)
    {
        // получаем данные в массив data
        var result = await receiver.ReceiveFromAsync(data, new IPEndPoint(IPAddress.Any, 0));
        var message = Encoding.UTF8.GetString(data, 0, result.ReceivedBytes);
        // выводим сообщение
        Console.WriteLine(message);

        var clientEndPoint = (IPEndPoint)result.RemoteEndPoint;
        if (!clients.Contains(clientEndPoint))
        {
            clients.Add(clientEndPoint);
        }

        byte[] sendData = Encoding.UTF8.GetBytes(message);
        foreach(var client in clients.ToArray())
        {
            await receiver.SendToAsync(sendData, client);
        }
    }
}

void ReadJson()
{
    string jsonString = File.ReadAllText("Settings.Json");
    settings = JsonSerializer.Deserialize<Settings>(jsonString);
}