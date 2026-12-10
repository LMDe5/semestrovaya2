using GameAndDot.Server;
using System.Text.Json;
using DotAndGame.Shared;

Settings settings = ReadJson();

ServerObject server = new ServerObject();// создаем сервер
await server.ListenAsync(); // запускаем сервер

Settings ReadJson()
{
    string jsonString = File.ReadAllText("Settings.Json");
    return JsonSerializer.Deserialize<Settings>(jsonString);
}