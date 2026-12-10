namespace DotAndGame.Shared
{
    public class GameMessage
    {
        public string? Type { get; set; }

        // служебное
        public string? Reason { get; set; }
        public string? Name { get; set; }
        public string? PlayerId { get; set; }
        public List<Player>? Players { get; set; }

        // лобби
        public bool Ready { get; set; }

        // старт / роли
        public int Role { get; set; }
        public List<string>? Known { get; set; }

        // состояние
        public int Phase { get; set; }
        public int Quest { get; set; }
        public string? Leader { get; set; }
        public string? Magic { get; set; }
        public int Size { get; set; }
        public List<string>? Team { get; set; }
        public List<int>? Results { get; set; }
        public int MyRole { get; set; }
        public int MyChoice { get; set; }
        public List<string>? Leaders { get; set; }
        public int Time { get; set; }
        public int Ends { get; set; }

        // досрочное завершение финального обсуждения: сколько нажали / сколько нужно
        public int DiscussionVotes { get; set; }
        public int DiscussionNeeded { get; set; }

        // поход
        public bool Success { get; set; }
        public List<int>? Cards { get; set; }
        public int Choice { get; set; }

        // финал
        public bool Good { get; set; }
        public List<string>? Winners { get; set; }
        public List<RoleDto>? Roles { get; set; }
        public string? Next { get; set; }
        public List<string>? Suspects { get; set; }

        // чат
        public string? Text { get; set; }
        public long Ts { get; set; }
    }

    public class RoleDto
    {
        public string? Id { get; set; }
        public int Role { get; set; }
    }
}
