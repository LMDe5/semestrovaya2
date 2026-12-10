using System.Buffers.Binary;
using System.Text.Json;

namespace DotAndGame.Shared
{
    /// <summary>Типы сообщений протокола «Тайный Грааль».</summary>
    public enum GraalMessageType : byte
    {
        Join = 1, Welcome = 2, Players = 3, Start = 4, State = 5,
        Ready = 6, Team = 7, Card = 8, Leader = 9, Accuse = 10,
        Say = 11, Quest = 12, Over = 13, Error = 14, Ping = 15,
        EndDiscussion = 16,
    }

    /// <summary>
    /// Свой бинарный протокол поверх TCP + шифрование.
    /// Кадр:  [0xAF 0xAA 0xAF][type:1][len:4 big-endian][payload].
    /// Провод: [encryptedLen:4 big-endian][encrypted = salt(32)+iv(16)+cipher].
    /// </summary>
    public static class GraalProtocol
    {
        public const string PassPhrase = "2e985f930";
        private static readonly byte[] Magic = { 0xAF, 0xAA, 0xAF };

        public static async Task WriteAsync(Stream stream, GraalMessageType type, byte[] payload)
        {
            var frame = new byte[8 + payload.Length];
            frame[0] = Magic[0];
            frame[1] = Magic[1];
            frame[2] = Magic[2];
            frame[3] = (byte)type;
            BinaryPrimitives.WriteInt32BigEndian(frame.AsSpan(4, 4), payload.Length);
            payload.CopyTo(frame, 8);

            var encrypted = CryptoHelper.Encrypt(frame, PassPhrase);

            var len = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(len, encrypted.Length);

            await stream.WriteAsync(len);
            await stream.WriteAsync(encrypted);
            await stream.FlushAsync();
        }

        public static async Task WriteAsync(Stream stream, GameMessage msg)
        {
            if (msg.Type == null) throw new InvalidDataException("Нет типа сообщения.");
            var type = MapType(msg.Type);
            var payload = JsonSerializer.SerializeToUtf8Bytes(msg);
            await WriteAsync(stream, type, payload);
        }

        public static async Task<GameMessage?> ReadAsync(Stream stream)
        {
            var lenBuf = new byte[4];
            if (!await ReadExactAsync(stream, lenBuf)) return null;

            var len = BinaryPrimitives.ReadInt32BigEndian(lenBuf);
            if (len <= 0 || len > 10_000_000)
                throw new InvalidDataException("Плохая длина кадра: " + len);

            var encrypted = new byte[len];
            if (!await ReadExactAsync(stream, encrypted)) return null;

            var frame = CryptoHelper.Decrypt(encrypted, PassPhrase);
            if (frame.Length < 8)
                throw new InvalidDataException("Слишком короткий кадр.");
            if (frame[0] != Magic[0] || frame[1] != Magic[1] || frame[2] != Magic[2])
                throw new InvalidDataException("Не тот маркер кадра.");

            var payload = new byte[frame.Length - 8];
            Array.Copy(frame, 8, payload, 0, payload.Length);
            return JsonSerializer.Deserialize<GameMessage>(payload);
        }

        public static GraalMessageType MapType(string? type) => type switch
        {
            "join" => GraalMessageType.Join,
            "welcome" => GraalMessageType.Welcome,
            "players" => GraalMessageType.Players,
            "start" => GraalMessageType.Start,
            "state" => GraalMessageType.State,
            "ready" => GraalMessageType.Ready,
            "team" => GraalMessageType.Team,
            "card" => GraalMessageType.Card,
            "leader" => GraalMessageType.Leader,
            "accuse" => GraalMessageType.Accuse,
            "say" => GraalMessageType.Say,
            "quest" => GraalMessageType.Quest,
            "over" => GraalMessageType.Over,
            "error" => GraalMessageType.Error,
            "ping" => GraalMessageType.Ping,
            "enddiscussion" => GraalMessageType.EndDiscussion,
            _ => throw new InvalidDataException("Неизвестный тип: " + type),
        };

        private static async Task<bool> ReadExactAsync(Stream stream, byte[] buffer)
        {
            var read = 0;
            while (read < buffer.Length)
            {
                var n = await stream.ReadAsync(buffer.AsMemory(read, buffer.Length - read));
                if (n == 0) return false;
                read += n;
            }
            return true;
        }
    }
}
