namespace DotAndGame.Shared.Game
{
    public enum Role
    {
        Unknown = 0,
        Arthur = 1,     // добрый
        Merlin = 2,      // добрый
        Percival = 3,   // добрый
        Morgana = 4,    // злой
        Mordred = 5,    // злой
        Killer = 6,     // злой
    }

    public enum Allegiance { Good, Evil }

    public enum GamePhase
    {
        Lobby = 0,
        TeamSelection = 1,
        Quest = 2,
        LeaderSelection = 3,
        FinalDiscussion = 4,
        Accusation = 5,
        Finished = 6,
    }

    public enum QuestResult { None = 0, Success = 1, Fail = 2 }

    public enum CardChoice { Success = 1, Fail = 2 }

    [Flags]
    public enum PlayerFlags
    {
        None = 0,
        IsLeader = 1 << 0,
        IsTeamMember = 1 << 1,
        HasMagic = 1 << 2,
        HasVeteran = 1 << 3,
        HasPicked = 1 << 4,
        Accused = 1 << 5,
    }

    public static class RoleExtensions
    {
        public static Allegiance GetAllegiance(this Role role) => role switch
        {
            Role.Arthur or Role.Merlin or Role.Percival => Allegiance.Good,
            Role.Morgana or Role.Mordred or Role.Killer => Allegiance.Evil,
            _ => Allegiance.Good,
        };

        public static string GetDisplayName(this Role role) => role switch
        {
            Role.Arthur => "Артур",
            Role.Merlin => "Мерлин",
            Role.Percival => "Персиваль",
            Role.Morgana => "Леди Моргана",
            Role.Mordred => "Мордред",
            Role.Killer => "Убийца",
            _ => "Неизвестно",
        };

        public static bool IgnoreMagicToken(this Role role) => role == Role.Morgana;
    }

    public static class GameRules
    {
        public const int PlayerCount = 4;
        public const int SuccessesToWin = 3;
        public const int FailuresToFinalConfrontation = 2;

        private const int discussionSeconds = 120;
        private const int leaderCooldown = 3;

        // сколько % игроков должны нажать «Окончить беседу», чтобы финальное
        // обсуждение закончилось досрочно (70% от 4 игроков = 3 голоса)
        public const int DiscussionVotePercent = 70;
        public static int FinalDiscussionSeconds =
            int.TryParse(Environment.GetEnvironmentVariable("GRAAL_DISCUSSION_SECONDS"), out var s) && s > 0
                ? s : discussionSeconds;

        // сколько последних походов нельзя быть лидером повторно:
        // при 3 лидер 1-го похода вернётся только на 5-м
        // (между его лидерствами пройдут 3 других лидера)
        public static int LeaderCooldown =
            int.TryParse(Environment.GetEnvironmentVariable("GRAAL_LEADER_COOLDOWN"), out var c) && c > 0
                ? c : leaderCooldown; //<--- вот тут задается

        // в партии 4 игрока: 2 добрых + 2 злых
        public const int GoodCount = 2;
        public const int EvilCount = 2;

        public static readonly Role[] GoodRoles =
        {
            Role.Arthur,
            Role.Merlin,
            Role.Percival,
        };

        public static readonly Role[] EvilRoles =
        {
            Role.Morgana,
            Role.Mordred,
            Role.Killer,
        };

        public static int QuestSize(int questIndex) => questIndex switch
        {
            1 => 2,
            2 => 3,
            3 => 3,
            4 => 2,
            _ => 2,
        };
    }
}
