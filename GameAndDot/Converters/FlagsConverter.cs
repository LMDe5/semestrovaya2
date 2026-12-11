using DotAndGame.Shared.Game;
using System.Globalization;

namespace GameAndDot.Converters
{
    /// <summary>
    /// Превращает флаги игрока (PlayerFlags) в читаемый текст.
    /// Раньше здесь был просто номер — поэтому «счёт» в 25/27 и т.п.
    /// </summary>
    public class FlagsConverter : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            PlayerFlags f = value switch
            {
                PlayerFlags pf => pf,
                int i => (PlayerFlags)i,
                _ => PlayerFlags.None,
            };

            if (f == PlayerFlags.None) return "";

            var parts = new List<string>();
            if (f.HasFlag(PlayerFlags.IsLeader)) parts.Add("лидер");
            if (f.HasFlag(PlayerFlags.HasVeteran)) parts.Add("ветеран");
            if (f.HasFlag(PlayerFlags.IsTeamMember)) parts.Add("в отряде");
            // жетон магии показывается отдельно справа от ника
            if (f.HasFlag(PlayerFlags.HasPicked)) parts.Add("карта сыграна");
            if (f.HasFlag(PlayerFlags.Accused)) parts.Add("обвинён");

            return string.Join(" · ", parts);
        }

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}