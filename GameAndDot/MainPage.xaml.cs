using DotAndGame.Shared;
using DotAndGame.Shared.Game;
using GameAndDot.Services;
using System.Collections.ObjectModel;

namespace GameAndDot
{
    public partial class MainPage : ContentPage
    {
        private readonly GraalClient _client = new();
        private readonly ObservableCollection<Player> _players = new();
        private readonly ObservableCollection<string> _messages = new();
        private readonly HashSet<string> _selected = new();
        private readonly Dictionary<string, Button> _toggleButtons = new();

        private string _myId = "";
        private string _magicId = "";
        private GameMessage? _state;
        private bool _ready;
        private bool _joined;
        private bool _cardAnimating;
        private bool _discussionVoted;   // нажал ли «Окончить беседу» в текущем обсуждении
        private readonly Dictionary<CardChoice, Image> _questCards = new();
        private HorizontalStackLayout? _cardRow;

        public MainPage()
        {
            InitializeComponent();

            PlayersCollectionView.ItemsSource = _players;
            MessagesCollectionView.ItemsSource = _messages;

            _client.MessageReceived += OnMessageReceived;
            _client.ConnectionLost += OnConnectionLost;

            // список игроков занимает место над чатом и поджимается под кнопки действий
            GameScroll.SizeChanged += (_, _) => { FitGrid(); FitPlayers(); };
            ActionsStack.SizeChanged += (_, _) => FitPlayers();
        }

        // ==================== Подключение ====================

        private async void ConnectButton_Clicked(object sender, EventArgs e)
        {
            var name = UserNameEntry.Text?.Trim();
            if (string.IsNullOrEmpty(name))
            {
                await DisplayAlertAsync("Ошибка", "Введите никнейм", "ОК");
                return;
            }

            var email = EmailEntry.Text?.Trim();
            if (string.IsNullOrEmpty(email))
            {
                await DisplayAlertAsync("Ошибка", "Введите e-mail", "ОК");
                return;
            }

            // сброс состояния (важно при переподключении)
            _players.Clear();
            _messages.Clear();
            _myId = "";
            _ready = false;
            _joined = false;

            try
            {
                // TODO: при игре по LAN поменяйте адрес на IP сервера.
                await _client.ConnectAsync("127.0.0.1", 8888, name, email);

                LoginLayout.IsVisible = false;
                GameScroll.IsVisible = true;
            }
            catch (Exception ex)
            {
                await DisplayAlertAsync("Ошибка подключения", ex.Message, "ОК");
            }
        }

        // ==================== Приём сообщений ====================

        private void OnMessageReceived(GameMessage msg)
        {
            switch (msg.Type)
            {
                case "welcome":
                    _myId = msg.PlayerId ?? "";
                    _joined = true;
                    AddMessage("Вы подключены как " + msg.Name);
                    break;

                case "players":
                    SetPlayers(msg.Players);
                    break;

                case "start":
                    AddMessage("Ваша роль: " + RoleName(msg.Role));
                    ShowRoleCard(msg.Role);
                    break;

                case "state":
                    MainThread.BeginInvokeOnMainThread(() => ApplyState(msg));
                    break;

                case "quest":
                    AddMessage(msg.Success
                        ? $"Поход {msg.Quest}: успех!"
                        : $"Поход {msg.Quest}: провал ({CardsText(msg.Cards)})");
                    break;

                case "leader":
                    AddMessage("Новый лидер: " + PlayerName(msg.Next));
                    break;

                case "over":
                    MainThread.BeginInvokeOnMainThread(async () =>
                    {
                        RoleCardBorder.IsVisible = false;
                        await DisplayAlertAsync("Партия окончена", msg.Reason, "ОК");

                        // через 5 секунд — обратно в меню регистрации (ввод ника)
                        await Task.Delay(5000);
                        BackToLogin();
                    });
                    break;

                case "error":
                    MainThread.BeginInvokeOnMainThread(async () =>
                        await DisplayAlertAsync("Ошибка", msg.Reason, "ОК"));
                    break;

                case "say":
                    AddMessage($"{msg.Name}: {msg.Text}");
                    break;
            }
        }

        private void OnConnectionLost()
        {
            MainThread.BeginInvokeOnMainThread(async () =>
            {
                // если вход не был принят — ошибку уже показали, второй алерт не нужен
                if (_joined)
                    await DisplayAlertAsync("Соединение", "Подключение с сервером потеряно", "ОК");

                BackToLogin();
            });
        }

        // ==================== Возврат в меню регистрации ====================

        private void BackToLogin()
        {
            _joined = false;
            _myId = "";
            _players.Clear();
            _messages.Clear();
            _ready = false;
            _state = null;
            _selected.Clear();
            _toggleButtons.Clear();
            _questCards.Clear();
            _cardRow = null;
            _magicId = "";
            _discussionVoted = false;

            RoleCardBorder.IsVisible = false;
            LoginLayout.IsVisible = true;
            GameScroll.IsVisible = false;

            // разрыв соединения: сервер уберёт игрока и вернёт комнату в лобби
            _client.Dispose();
        }

        // ==================== Карточка роли ====================

        private static string RoleImage(int role) => ((Role)role) switch
        {
            Role.Arthur => "artur.png",
            Role.Merlin => "merlin.png",
            Role.Percival => "percival.png",
            Role.Morgana => "morgana.png",
            Role.Mordred => "mordred.png",
            Role.Killer => "killer.png",
            _ => "artur.png",
        };

        private void ShowRoleCard(int role)
        {
            MainThread.BeginInvokeOnMainThread(async () =>
            {
                RoleCard.Source = ImageSource.FromFile(RoleImage(role));
                RoleCardBorder.IsVisible = true;
                RoleCardBorder.TranslationX = 400;
                RoleCardBorder.Rotation = -12;

                await RoleCardBorder.TranslateToAsync(0, 0, 450, Easing.CubicOut);
                await RoleCardBorder.RotateToAsync(0, 250, Easing.CubicOut);
            });
        }

        private async void RoleCard_Tapped(object sender, TappedEventArgs e)
        {
            await RoleCardBorder.TranslateToAsync(400, 0, 300, Easing.CubicIn);
            RoleCardBorder.IsVisible = false;
        }

        // ==================== Состояние ====================

        private void SetPlayers(List<Player>? players)
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                _players.Clear();
                if (players == null) return;
                foreach (var p in players) _players.Add(p);

                UpdateReady();
                if (_state != null && (GamePhase)_state.Phase == GamePhase.Lobby)
                    RebuildActions();
            });
        }

        private void ApplyState(GameMessage msg)
        {
            _state = msg;

            if (msg.Players != null)
            {
                _players.Clear();
                foreach (var p in msg.Players) _players.Add(p);
            }

            PhaseLabel.Text = "Фаза: " + PhaseName(msg.Phase);

            var magic = msg.Magic == _myId ? "   •   жетон магии у вас" : "";
            RoleLabel.Text = "Ваша роль: " + RoleName(msg.MyRole) + magic;

            UpdateReady();
            if (!_cardAnimating)
                RebuildActions();
        }

        // Внутренняя сетка должна быть не ниже экрана — иначе чат и кнопки уезжают в центр.
        private void FitGrid()
        {
            if (GameGrid == null || GameScroll == null || GameScroll.Height <= 0) return;
            var need = GameScroll.Height;
            if (GameGrid.Height < need) GameGrid.HeightRequest = need;
            else GameGrid.HeightRequest = -1;
        }

        // Список игроков заполняет место над чатом. Когда появляются кнопки действий,
        // список сжимается, и чат уезжает вверх — как до прокрутки.
        private void FitPlayers()
        {
            if (GameScroll == null || GameScroll.Height <= 0) return;

            var reserved = PhaseLabel.Height + RoleLabel.Height
                         + MessagesCollectionView.Height + InputRow.Height
                         + ActionsStack.Height + 40;   // отступы
            PlayersCollectionView.HeightRequest = Math.Max(110, GameScroll.Height - reserved);
        }

        // ==================== Кнопки действий ====================

        private void RebuildActions()
        {
            ActionsStack.Children.Clear();
            _toggleButtons.Clear();
            _questCards.Clear();
            _cardRow = null;
            _selected.Clear();
            _magicId = "";

            // голос за «Окончить беседу» живёт только внутри фазы обсуждения
            if (_state == null || (GamePhase)_state.Phase != GamePhase.FinalDiscussion)
                _discussionVoted = false;

            if (_state == null) return;

            switch ((GamePhase)_state.Phase)
            {
                case GamePhase.Lobby:
                    AddReadyButton();
                    break;

                case GamePhase.TeamSelection:
                    if (_state.Leader == _myId)
                    {
                        AddLabel($"Соберите отряд из {_state.Size} чел. Нажмите по игрокам.");
                        AddPlayerToggles(exceptMe: false, single: false, max: _state.Size);
                        AddButton("Магия: не выбрана", CycleMagic);
                        AddButton("Подтвердить отряд", ConfirmTeam);
                    }
                    else AddLabel("Лидер собирает отряд…");
                    break;

                case GamePhase.Quest:
                    if ((_state.Team ?? new List<string>()).Contains(_myId))
                    {
                        if (_state.MyChoice != 0)
                            AddLabel("Карта сыграна. Ждём остальных…");
                        else
                        {
                            AddLabel("Выберите карту:");
                            _cardRow = new HorizontalStackLayout
                            {
                                Spacing = 14,
                                HorizontalOptions = LayoutOptions.Center,
                            };
                            ActionsStack.Children.Add(_cardRow);
                            AddQuestCard(CardChoice.Success, "uspeh.png");
                            AddQuestCard(CardChoice.Fail, "proval.png");
                        }
                    }
                    else AddLabel("Вы не в отряде. Ждём…");
                    break;

                case GamePhase.LeaderSelection:
                    if (_state.Leader == _myId)
                    {
                        // те, кто был лидером в последних LeaderCooldown походах, недоступны
                        var recent = _state.Leaders?
                            .TakeLast(GameRules.LeaderCooldown).ToHashSet()
                            ?? new HashSet<string>();

                        AddLabel("Выберите следующего лидера (недавних лидеров нельзя).");
                        AddPlayerToggles(exceptMe: true, single: true, forbidden: recent);
                        AddButton("Передать лидерство", ConfirmLeader);
                    }
                    else AddLabel("Выбор следующего лидера…");
                    break;

                case GamePhase.FinalDiscussion:
                    AddLabel("Финальное обсуждение…");
                    if (_discussionVoted)
                        AddLabel("Вы проголосовали за окончание. Ждём остальных…");
                    else
                        AddButton($"Окончить беседу ({_state.DiscussionVotes}/{_state.DiscussionNeeded})",
                                  EndDiscussion);
                    break;

                case GamePhase.Accusation:
                    {
                        // кто уже обвинил — больше не видит кнопок обвинения
                        var me = _players.FirstOrDefault(p => p.Id == _myId);
                        if (me != null && (me.Flags & PlayerFlags.Accused) != 0)
                        {
                            AddLabel("Вы уже обвинили. Ждём остальных…");
                            break;
                        }

                        AddLabel("Выберите двух подозреваемых.");
                        AddPlayerToggles(exceptMe: true, single: false, max: 2);
                        AddButton("Обвинить", ConfirmAccuse);
                        break;
                    }

                case GamePhase.Finished:
                    AddLabel("Партия окончена.");
                    break;
            }
        }

        private void AddLabel(string text) =>
            ActionsStack.Children.Add(new Label { Text = text, FontSize = 13, TextColor = Color.FromArgb("#FFFFFF") });

        private void AddButton(string text, Action action)
        {
            var b = new Button { Text = text };
            b.Clicked += (s, e) => action();
            ActionsStack.Children.Add(b);
        }

        private void UpdateReady()
        {
            var me = _players.FirstOrDefault(p => p.Id == _myId);
            _ready = me?.Ready ?? false;
        }

        private void AddReadyButton()
        {
            var b = new Button { Text = _ready ? "Готов ✓" : "Готов" };
            if (_ready)
            {
                b.BackgroundColor = Color.FromArgb("#1A1D23");
                b.TextColor = Color.FromArgb("#C9A227");
            }
            b.Clicked += (s, e) =>
            {
                _ready = !_ready;
                Send(new GameMessage { Type = "ready", Ready = _ready });
                RebuildActions();
            };
            ActionsStack.Children.Add(b);
        }

        private void AddQuestCard(CardChoice choice, string file)
        {
            var card = new Image
            {
                Source = ImageSource.FromFile(file),
                WidthRequest = 110,
                HeightRequest = 165,
                Aspect = Aspect.AspectFit,
            };

            var tap = new TapGestureRecognizer();
            tap.Tapped += async (s, e) =>
            {
                if (_cardAnimating) return;
                _cardAnimating = true;

                Send(new GameMessage { Type = "card", Choice = (int)choice });

                // нажатая: вверх — медленнее, растворение — быстрее (параллельно)
                var move = card.TranslateToAsync(0, -600, 600, Easing.CubicIn);
                var fade = card.FadeToAsync(0, 150, Easing.CubicIn);
                await Task.WhenAll(move, fade);
                card.IsVisible = false;

                // вторая уезжает вниз за экран
                var other = _questCards.Values.FirstOrDefault(c => c != card);
                if (other != null)
                {
                    await other.TranslateToAsync(0, 800, 380, Easing.CubicIn);
                    other.IsVisible = false;
                }

                _cardAnimating = false;
                RebuildActions();
            };
            card.GestureRecognizers.Add(tap);

            _questCards[choice] = card;
            if (_cardRow  != null)
            {
                _cardRow.Children.Add(card);
            }
            else
            {
                ActionsStack.Children.Add(card);
            }
        }

        private void AddPlayerToggles(bool exceptMe, bool single,
                                      HashSet<string>? forbidden = null, int? max = null)
        {
            foreach (var p in _players)
            {
                if (exceptMe && p.Id == _myId) continue;
                if (forbidden != null && forbidden.Contains(p.Id))
                {
                    continue;
                }

                var btn = new Button { Text = p.Name };
                _toggleButtons[p.Id] = btn;

                btn.Clicked += (s, e) =>
                {
                    if (single)
                    {
                        _selected.Clear();
                        _selected.Add(p.Id);
                    }
                    else if (!_selected.Remove(p.Id))
                    {
                        if (max.HasValue && _selected.Count >= max.Value)
                        {
                            return;
                        }
                        _selected.Add(p.Id);
                    }
                    UpdateToggleMarks();
                };

                ActionsStack.Children.Add(btn);
            }
        }

        private void UpdateToggleMarks()
        {
            foreach (var kv in _toggleButtons)
            {
                var name = kv.Value.Text.TrimStart('✔', ' ').Trim();
                kv.Value.Text = _selected.Contains(kv.Key)
                    ? "✔ " + name
                    : name;
            }

            SyncMagic();
        }

        // жетон нельзя отдать тому, кого уже нет в отряде:
        // владелец всегда равен одному из выбранных (иначе — первый из отряда)
        private void SyncMagic()
        {
            if (_selected.Count == 0)
            {
                _magicId = "";
            }
            else if (string.IsNullOrEmpty(_magicId) || !_selected.Contains(_magicId))
            {
                _magicId = _players.Where(p => _selected.Contains(p.Id))
                                   .Select(p => p.Id)
                                   .FirstOrDefault() ?? "";
            }

            UpdateMagicButton();
        }

        private void UpdateMagicButton()
        {
            var text = string.IsNullOrEmpty(_magicId)
                ? "Магия: не выбрана"
                : "Магия: " + PlayerName(_magicId);

            foreach (var child in ActionsStack.Children.OfType<Button>())
                if (child.Text.StartsWith("Магия:"))
                    child.Text = text;
        }

        private void CycleMagic()
        {
            if (_selected.Count == 0) return;

            var list = _selected.ToList();
            var idx = list.IndexOf(_magicId);
            _magicId = list[(idx + 1) % list.Count];

            UpdateMagicButton();
        }

        private void EndDiscussion()
        {
            if (_discussionVoted) return;

            _discussionVoted = true;
            Send(new GameMessage { Type = "enddiscussion" });
            RebuildActions();
        }

        // ==================== Подтверждения ====================

        private void ConfirmTeam()
        {
            if (_state == null) return;

            if (_selected.Count != _state.Size)
            {
                DisplayAlertAsync("Отряд", $"Нужно выбрать ровно {_state.Size} игроков.", "ОК");
                return;
            }

            var team = _selected.ToList();
            var magic = team.Contains(_magicId) ? _magicId : team[0];

            Send(new GameMessage { Type = "team", Team = team, Magic = magic });
        }

        private void ConfirmLeader()
        {
            if (_selected.Count != 1)
            {
                DisplayAlertAsync("Лидер", "Выберите одного игрока.", "ОК");
                return;
            }

            Send(new GameMessage { Type = "leader", Next = _selected.First() });
        }

        private void ConfirmAccuse()
        {
            if (_selected.Count != 2)
            {
                DisplayAlertAsync("Обвинение", "Выберите ровно двух игроков.", "ОК");
                return;
            }

            Send(new GameMessage { Type = "accuse", Suspects = _selected.ToList() });
        }

        // ==================== Чат ====================

        private void MessageEntry_Completed(object sender, EventArgs e) =>
            SendChat();

        private void SendButton_Clicked(object sender, EventArgs e) => SendChat();

        private async void SendChat()
        {
            var text = MessageEntry.Text?.Trim();
            if (string.IsNullOrEmpty(text)) return;

            MessageEntry.Text = string.Empty;
            try { await _client.SendAsync(new GameMessage { Type = "say", Text = text }); }
            catch (Exception ex) { await DisplayAlertAsync("Ошибка", ex.Message, "ОК"); }
        }

        // ==================== Служебное ====================

        private void Send(GameMessage msg) => _ = SendAsync(msg);

        private async Task SendAsync(GameMessage msg)
        {
            try { await _client.SendAsync(msg); }
            catch (Exception ex) { await DisplayAlertAsync("Ошибка", ex.Message, "ОК"); }
        }

        private void AddMessage(string text) =>
            MainThread.BeginInvokeOnMainThread(() => _messages.Add(text));

        private static string PhaseName(int phase) => phase switch
        {
            0 => "Лобби",
            1 => "Сбор отряда",
            2 => "Поход",
            3 => "Выбор лидера",
            4 => "Финальное обсуждение",
            5 => "Обвинение",
            6 => "Партия окончена",
            _ => "?"
        };

        private static string RoleName(int role) => ((Role)role).GetDisplayName();

        private static string CardsText(List<int>? cards)
        {
            if (cards == null) return "";
            return string.Join(", ", cards.Select(c => c == 1 ? "успех" : "провал"));
        }

        private string PlayerName(string? id)
        {
            var p = _players.FirstOrDefault(x => x.Id == id);
            return p?.Name ?? "?";
        }
    }
}
