using GameAndDot.Client;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

Settings settings;

ReadJson();

IPAddress localAddress = IPAddress.Parse(settings.IpAddress);
int localPort = int.Parse(settings.Port);
Console.Write("Введите свое имя: ");
string? username = Console.ReadLine();
Console.WriteLine();

using UdpClient udpClient = new UdpClient(0);
await udpClient.SendAsync(Encoding.UTF8.GetBytes($"{username} вошел в чат"),
    new IPEndPoint(localPort, localPort));
await Task.Delay(100);
// запускаем получение сообщений
Task.Run(ReceiveMessageAsync);
// запускаем ввод и отправку сообщений
await SendMessageAsync();

// отправка сообщений в группу
async Task SendMessageAsync()
{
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
        // и отправляем на адрес
        await udpClient.SendAsync(data, new IPEndPoint(localAddress, localPort));
    }
}
// отправка сообщений
async Task ReceiveMessageAsync()
{
    while (true)
    {
        // получаем данные
        var result = await udpClient.ReceiveAsync();
        var message = Encoding.UTF8.GetString(result.Buffer);
        // выводим сообщение
        Console.WriteLine(message);
    }
}

void ReadJson()
{
    string jsonString = File.ReadAllText("Settings.Json");
    settings = JsonSerializer.Deserialize<Settings>(jsonString);
}