using GameAndDot.Server;
using System.Text.Json;

Settings settings;
ReadJson();

ServerObject server = new ServerObject();// создаем сервер
await server.ListenAsync(); // запускаем сервер

void ReadJson()
{
    string jsonString = File.ReadAllText("Settings.Json");
    settings = JsonSerializer.Deserialize<Settings>(jsonString);
}