using DotAndGame.Shared;
using DotAndGame.Shared.Game;

namespace GameAndDot.Server.Game
{
    public sealed class GameRoom
    {
        private readonly ServerObject server;
        private readonly SemaphoreSlim gate = new(1, 1);

        private GamePhase phase = GamePhase.Lobby;
        private int questIndex = 1;
        private string? leaderId;
        private string? magicId;
        private readonly List<string> team = new();
        private readonly List<int> results = new() { 0, 0, 0, 0, 0 };
        private readonly List<string> leaders = new();
        private readonly Dictionary<string, int> choices = new();
        private readonly Dictionary<string, List<string>> accusations = new();
        private readonly HashSet<string> discussionVotes = new();
        private int phaseEndsAt;
        private Timer? discussionTimer;

        public GameRoom(ServerObject server)
        {
            this.server = server;
        }

        public async Task HandleAsync(Player player, GameMessage msg)
        {
            await gate.WaitAsync();
            try
            {
                switch (msg.Type)
                {
                    case "ready": await OnReadyAsync(player, msg); break;
                    case "team": await OnTeamAsync(player, msg); break;
                    case "card": await OnCardAsync(player, msg); break;
                    case "leader": await OnLeaderAsync(player, msg); break;
                    case "accuse": await OnAccuseAsync(player, msg); break;
                    case "enddiscussion": await OnEndDiscussionAsync(player); break;
                    case "say": await OnSayAsync(player, msg); break;
                    case "ping":
                        await server.SendToPlayerAsync(player.Id,
                            new GameMessage { Type = "ping", Ts = msg.Ts });
                        break;
                }
            }
            finally
            {
                gate.Release();
            }
        }
        public async Task OnPlayerConnectedAsync(Player player)
        {
            await gate.WaitAsync();
            try
            {
                await BroadcastStateAsync(); // новичок видит текущее состояние
            }
            finally { gate.Release(); }
        }
        public async Task OnPlayerDisconnectedAsync(Player player)
        {
            await gate.WaitAsync();
            try
            {
                if (phase != GamePhase.Lobby && phase != GamePhase.Finished)
                {
                    ResetToLobby();
                    await server.BroadcastAsync(new GameMessage
                    {
                        Type = "error",
                        Reason = "Игрок отключился — партия прервана.",
                    });
                    await BroadcastStateAsync();
                }
            }
            finally { gate.Release(); }
        }

        // ==================== Лобби / старт ====================
        private async Task OnReadyAsync(Player player, GameMessage msg)
        {
            player.Ready = msg.Ready;
            await server.BroadcastAsync(new GameMessage
            {
                Type = "players",
                Players = server.GetPlayers(),
            });

            var players = server.GetPlayers();
            if (players.Count < GameRules.PlayerCount)
                return;

            if ((phase == GamePhase.Lobby || phase == GamePhase.Finished)
                && players.All(p => p.Ready))
            {
                await StartGameAsync();
            }
        }

        private async Task StartGameAsync()
        {
            var players = server.GetPlayers();

            // сброс состояния
            choices.Clear();
            accusations.Clear();
            discussionVotes.Clear();
            team.Clear();
            leaders.Clear();
            results.Clear();
            results.AddRange(new int[5]);
            questIndex = 1;
            magicId = null;
            leaderId = null;
            phaseEndsAt = 0;
            discussionTimer?.Dispose();
            discussionTimer = null;

            foreach (var p in players)
            {
                p.Role = Role.Unknown;
                p.Flags = 0;
                p.Ready = false;
            }

            // раздача ролей: 2 добрых + 2 злых из расширенного пула (3+3)
            var good = GameRules.GoodRoles.ToList();
            var evil = GameRules.EvilRoles.ToList();
            Shuffle(good);
            Shuffle(evil);

            var roles = good.Take(GameRules.GoodCount)
                            .Concat(evil.Take(GameRules.EvilCount))
                            .ToList();
            Shuffle(roles);

            for (var i = 0; i < players.Count && i < roles.Count; i++)
                players[i].Role = roles[i];

            // лидер выбирается один раз на весь раунд
            var first = players[Random.Shared.Next(players.Count)];
            leaderId = first.Id;
            first.Flags |= PlayerFlags.IsLeader;
            leaders.Add(first.Id);

            phase = GamePhase.TeamSelection;

            // персональное приветствие с ролью
            foreach (var p in players)
            {
                await server.SendToPlayerAsync(p.Id, new GameMessage
                {
                    Type = "start",
                    Role = (int)p.Role,
                    Leader = leaderId,
                });
            }

            await BroadcastStateAsync();
        }

        // ==================== Фаза 1: сбор отряда ====================
        private async Task OnTeamAsync(Player player, GameMessage msg)
        {
            if (phase != GamePhase.TeamSelection || player.Id != leaderId)
                return;

            var selected = msg.Team ?? new List<string>();
            var magic = msg.Magic;
            var size = GameRules.QuestSize(questIndex);
            var players = server.GetPlayers();

            if (selected.Count != size) return;                 // неверный размер
            if (selected.Distinct().Count() != selected.Count) return; // дубли
            if (!selected.All(id => players.Any(p => p.Id == id))) return; // несуществующий игрок
            if (magic == null || !selected.Contains(magic)) return;       // магии нет в отряде

            team.Clear();
            team.AddRange(selected);
            magicId = magic;
            choices.Clear();

            foreach (var p in players)
            {
                p.Flags &= ~(PlayerFlags.IsTeamMember | PlayerFlags.HasMagic | PlayerFlags.HasPicked);
                if (team.Contains(p.Id)) p.Flags |= PlayerFlags.IsTeamMember;
                if (p.Id == magicId) p.Flags |= PlayerFlags.HasMagic;
            }

            phase = GamePhase.Quest;
            await BroadcastStateAsync();
        }

        // ==================== Фаза 2: поход ====================
        private async Task OnCardAsync(Player player, GameMessage msg)
        {
            if (phase != GamePhase.Quest) return;
            if (!team.Contains(player.Id)) return;
            if (choices.ContainsKey(player.Id)) return;

            var choice = msg.Choice;
            if (choice != (int)CardChoice.Success && choice != (int)CardChoice.Fail)
                return;

            // добрый обязан играть успех
            if (player.Role.GetAllegiance() == Allegiance.Good
                && choice == (int)CardChoice.Fail)
            {
                await SendErrorAsync(player, "Добрый персонаж обязан играть карту успеха.");
                return;
            }

            // жетон магии запрещает провал (кроме Леди Морганы)
            if (player.Id == magicId
                && !player.Role.IgnoreMagicToken()
                && choice == (int)CardChoice.Fail)
            {
                await SendErrorAsync(player, "Жетон магии не позволяет играть провал.");
                return;
            }

            choices[player.Id] = choice;
            player.Flags |= PlayerFlags.HasPicked;
            await BroadcastStateAsync();

            if (team.All(id => choices.ContainsKey(id)))
                await ResolveQuestAsync();
        }

        private async Task ResolveQuestAsync()
        {
            var cards = team.Select(id => choices[id]).ToList();
            var success = cards.All(c => c == (int)CardChoice.Success);
            results[questIndex - 1] = success
                ? (int)QuestResult.Success
                : (int)QuestResult.Fail;

            // важно: карты перемешиваются, авторство не раскрываем
            var revealed = cards.ToList();
            Shuffle(revealed);

            await server.BroadcastAsync(new GameMessage
            {
                Type = "quest",
                Quest = questIndex,
                Success = success,
                Cards = revealed,
            });

            var successes = results.Count(r => r == (int)QuestResult.Success);
            var fails = results.Count(r => r == (int)QuestResult.Fail);

            if (successes >= GameRules.SuccessesToWin)
            {
                await FinishAsync(true, "Добро провело 3 успешных похода.");
                return;
            }

            if (fails >= GameRules.FailuresToFinalConfrontation)
            {
                await StartFinalDiscussionAsync();
                return;
            }

            questIndex = Math.Min(questIndex + 1, 5);
            phase = GamePhase.LeaderSelection;   // лидер выбирается заново каждый поход
            await BroadcastStateAsync();
        }

        // ==================== Фаза 3: выбор следующего лидера ====================
        private async Task OnLeaderAsync(Player player, GameMessage msg)
        {
            if (phase != GamePhase.LeaderSelection || player.Id != leaderId)
                return;

            var target = server.GetPlayers().FirstOrDefault(p => p.Id == msg.Next);

            // нельзя выбрать того, кто был лидером в последних LeaderCooldown походах
            // (при 3: лидер 1-го похода вернётся только на 5-м)
            var recent = leaders.TakeLast(GameRules.LeaderCooldown);
            if (target == null || recent.Contains(target.Id)) return;

            foreach (var p in server.GetPlayers())
                p.Flags &= ~(PlayerFlags.IsLeader | PlayerFlags.IsTeamMember
                             | PlayerFlags.HasMagic | PlayerFlags.HasPicked);

            leaderId = target.Id;
            target.Flags |= PlayerFlags.IsLeader;
            leaders.Add(target.Id);

            team.Clear();
            magicId = null;
            choices.Clear();
            phase = GamePhase.TeamSelection;

            await server.BroadcastAsync(new GameMessage { Type = "leader", Next = target.Id });
            await BroadcastStateAsync();
        }

        // ==================== Финальное противостояние ====================
        private async Task StartFinalDiscussionAsync()
        {
            phase = GamePhase.FinalDiscussion;
            phaseEndsAt = Now() + GameRules.FinalDiscussionSeconds;
            discussionVotes.Clear();

            discussionTimer?.Dispose();
            discussionTimer = new Timer(async _ =>
            {
                try
                {
                    await gate.WaitAsync();
                    try
                    {
                        if (phase == GamePhase.FinalDiscussion)
                            await StartAccusationAsync();
                    }
                    finally { gate.Release(); }
                }
                catch (Exception ex)
                {
                    Console.WriteLine("[timer] " + ex.Message);
                }
            }, null, TimeSpan.FromSeconds(GameRules.FinalDiscussionSeconds),
                Timeout.InfiniteTimeSpan);

            await BroadcastStateAsync();
        }

        // ==================== Досрочное окончание обсуждения ====================
        private async Task OnEndDiscussionAsync(Player player)
        {
            if (phase != GamePhase.FinalDiscussion) return;

            discussionVotes.Add(player.Id);

            var needed = DiscussionNeeded(server.GetPlayers().Count);
            if (discussionVotes.Count >= needed)
            {
                // набрали 70% и больше — сразу идём в обвинение
                await StartAccusationAsync();
                return;
            }

            await BroadcastStateAsync();
        }

        private static int DiscussionNeeded(int count) =>
            (int)Math.Ceiling(count * GameRules.DiscussionVotePercent / 100.0);

        private async Task StartAccusationAsync()
        {
            phase = GamePhase.Accusation;
            phaseEndsAt = 0;
            accusations.Clear();
            foreach (var p in server.GetPlayers())
                p.Flags &= ~PlayerFlags.Accused;

            await BroadcastStateAsync();
        }

        private async Task OnAccuseAsync(Player player, GameMessage msg)
        {
            if (phase != GamePhase.Accusation) return;
            if ((player.Flags & PlayerFlags.Accused) != 0) return;

            var suspects = msg.Suspects ?? new List<string>();
            if (suspects.Count != 2) return;
            if (suspects.Distinct().Count() != 2) return;
            if (suspects.Contains(player.Id)) return;

            var players = server.GetPlayers();
            if (!suspects.All(id => players.Any(p => p.Id == id))) return;

            accusations[player.Id] = suspects;
            player.Flags |= PlayerFlags.Accused;
            await BroadcastStateAsync();

            if (players.All(p => (p.Flags & PlayerFlags.Accused) != 0))
                await EvaluateAsync();
        }

        private async Task EvaluateAsync()
        {
            var players = server.GetPlayers();
            var good = players.Where(p => p.Role.GetAllegiance() == Allegiance.Good).ToList();
            var evil = players.Where(p => p.Role.GetAllegiance() == Allegiance.Evil).ToList();
            var evilIds = evil.Select(p => p.Id).ToHashSet();

            var goodSuspects = new HashSet<string>();
            foreach (var p in good)
                if (accusations.TryGetValue(p.Id, out var list))
                    foreach (var id in list)
                        goodSuspects.Add(id);

            var goodWins = goodSuspects.SetEquals(evilIds);

            // исключение из правил: если все лидеры — злые, добро побеждает
            if (leaders.Count > 0
                && leaders.All(id => players
                    .FirstOrDefault(p => p.Id == id)?.Role.GetAllegiance() == Allegiance.Evil))
            {
                goodWins = true;
            }

            var reason = goodWins
                ? "Добро разоблачило всех приверженцев зла."
                : "Зло осталось нераскрытым.";

            await FinishAsync(goodWins, reason);
        }

        // ==================== Конец партии ====================
        private async Task FinishAsync(bool goodWins, string reason)
        {
            phase = GamePhase.Finished;
            phaseEndsAt = 0;
            discussionTimer?.Dispose();
            discussionTimer = null;

            var players = server.GetPlayers();
            var winners = players
                .Where(p => p.Role.GetAllegiance() == (goodWins ? Allegiance.Good : Allegiance.Evil))
                .Select(p => p.Id)
                .ToList();

            var names = players.Where(p => winners.Contains(p.Id)).Select(p => p.Name);
            var fullReason = $"{reason} Победители: {string.Join(", ", names)}.";

            await server.BroadcastAsync(new GameMessage
            {
                Type = "over",
                Good = goodWins,
                Reason = fullReason,
                Winners = winners,
                Roles = players.Select(p => new RoleDto { Id = p.Id, Role = (int)p.Role }).ToList(),
            });

            await BroadcastStateAsync();
        }

        // ==================== Обсуждение ====================
        private async Task OnSayAsync(Player player, GameMessage msg)
        {
            await server.BroadcastAsync(new GameMessage
            {
                Type = "say",
                PlayerId = player.Id,
                Name = player.Name,
                Text = msg.Text,
            });
        }

        // ==================== Служебное ====================
        private async Task SendErrorAsync(Player player, string text)
        {
            await server.SendToPlayerAsync(player.Id,
                new GameMessage { Type = "error", Reason = text });
        }

        private async Task BroadcastStateAsync()
        {
            foreach (var player in server.GetPlayers())
                await SendStateToAsync(player);
        }

        private async Task SendStateToAsync(Player player)
        {
            await server.SendToPlayerAsync(player.Id, new GameMessage
            {
                Type = "state",
                Phase = (int)phase,
                Quest = questIndex,
                Leader = leaderId,
                Magic = magicId,
                Size = GameRules.QuestSize(questIndex),
                Team = team.ToList(),
                Results = results.ToList(),
                Players = server.GetPlayers(),
                MyRole = (int)player.Role,
                MyChoice = (player.Flags & PlayerFlags.HasPicked) != 0
                    ? choices.GetValueOrDefault(player.Id, 0)
                    : 0,
                Leaders = leaders.ToList(),
                Time = Now(),
                Ends = phaseEndsAt,
                DiscussionVotes = discussionVotes.Count,
                DiscussionNeeded = DiscussionNeeded(server.GetPlayers().Count),
            });
        }

        private void ResetToLobby()
        {
            phase = GamePhase.Lobby;
            questIndex = 1;
            leaderId = null;
            magicId = null;
            team.Clear();
            choices.Clear();
            accusations.Clear();
            discussionVotes.Clear();
            leaders.Clear();
            results.Clear();
            results.AddRange(new int[5]);
            phaseEndsAt = 0;
            discussionTimer?.Dispose();
            discussionTimer = null;

            foreach (var p in server.GetPlayers())
            {
                p.Flags = 0;
                p.Ready = false;
                p.Role = Role.Unknown;
            }
        }

        private static int Now() => (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        private static void Shuffle<T>(IList<T> list)
        {
            for (var i = list.Count - 1; i > 0; i--)
            {
                var j = Random.Shared.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}
