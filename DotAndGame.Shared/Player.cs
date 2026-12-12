using System.Text.Json.Serialization;
using DotAndGame.Shared.Game;

namespace DotAndGame.Shared
{
    public class Player
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Email { get; set; } = "";
        public bool Ready { get; set; }
        public PlayerFlags Flags { get; set; }

        [JsonIgnore]
        public Role Role { get; set; }

        // true, если у игрока жетон магии (для подсветки в UI)
        [JsonIgnore]
        public bool HasMagicToken => (Flags & PlayerFlags.HasMagic) != 0;

        // Текст флагов для списка игроков (чтобы не тащить конвертер в DataTemplate).
        [JsonIgnore]
        public string FlagsText
        {
            get
            {
                var parts = new List<string>();
                if (Flags.HasFlag(PlayerFlags.IsLeader)) parts.Add("лидер");
                if (Flags.HasFlag(PlayerFlags.HasVeteran)) parts.Add("ветеран");
                if (Flags.HasFlag(PlayerFlags.IsTeamMember)) parts.Add("в отряде");
                if (Flags.HasFlag(PlayerFlags.HasPicked)) parts.Add("карта сыграна");
                if (Flags.HasFlag(PlayerFlags.Accused)) parts.Add("обвинён");
                return string.Join(" · ", parts);
            }
        }
    }
}
