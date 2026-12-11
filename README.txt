Запуск
------

  # сервер
  назначить в качестве запускаемого проекта GameAndDot.Server
  запустить

  #после

  # клиент 
  назначить в качество запускаемого проекта GameAndDot
  запустить Windows Machine  


Топология
---------

- Сервер слушает 0.0.0.0:8888 (порт в GameAndDot.Server/Settings.Json), принимает до 4 игроков.
- Клиент подключается, шлёт никнейм, дальше обменивается сообщениями.
- Клиент «тонкий»: отображает state и отправляет намерения игрока. Проверка всех правил - на сервере.

  MainPage -> GraalClient -> GraalProtocol <-> TCP <-> GraalProtocol -> ClientObject -> GameRoom


Сетевой код
-----------

  Файл                                        Роль
  ------------------------------------------  ------------------------------------------
  DotAndGame.Shared/GraalProtocol.cs          упаковка/распаковка кадра, типы сообщений
  DotAndGame.Shared/CryptoHelper.cs           AES-256-CBC + PBKDF2
  GameAndDot/Services/GraalClient.cs          клиент: сокет, фоновый поток чтения
  GameAndDot.Server/ServerObject.cs           приём подключений, списки, рассылка
  GameAndDot.Server/ClientObject.cs           одно соединение: чтение/запись кадров
  GameAndDot.Server/Game/GameRoom.cs          обработка команд, бизнес-логика


Кадр
----

Заголовок 8 байт + пейлоад (JSON):

  AF AA AF | тип (1) | длина (4, big-endian) | пейлоад (len байт)

- Маркер AF AA AF - сигнатура кадра, проверяется после расшифровки.
- Тип - 1 байт, распознаёт сообщение без разбора JSON.
- Длина - 4 байта big-endian, задаёт границу сообщения в потоке TCP.

Чтение идёт через ReadExactAsync: Stream.ReadAsync не гарантирует вернуть весь
запрошенный объём, поэтому байты добираются в цикле. 0 байт = соединение закрыто.


Типы сообщений
--------------

  Код  Тип        Направление  Смысл
  ----  ---------  -----------  ------------------------------------
     1  join       К→С          никнейм (первое сообщение)
     2  welcome    С→К          подтверждение, свой PlayerId
     3  players    С→все        список игроков
     4  start      С→К          роль, известные, лидер
     5  state      С→К          полное состояние партии
     6  ready      К→С          «готов»
     7  team       К→С          отряд + жетон магии
     8  card       К→С          карта похода (успех/провал)
     9  leader     К→С          передача лидерства
    10  accuse     К→С          обвинение (двое)
    11  say        обе          чат
    12  quest      С→все        итог похода
    13  over       С→все        конец партии, победители
    14  error      С→К          текст ошибки
    15  ping       обе          проверка связи
    16  enddiscussion  К→С  досрочное завершение финального обсуждения


Где типы заданы и где используются
----------------------------------

- DotAndGame.Shared/GraalProtocol.cs - enum GraalMessageType: общий словарь всех
  15 типов протокола. Задаются здесь.

- GameAndDot.Server/ClientObject.cs - читает кадр и обрабатывает входящее join
  (первое сообщение, до основного цикла). Дальше просто передаёт сообщение ServerObject.

- GameAndDot.Server/ServerObject.cs - приём подключений, списки игроков, рассылка.
  Команды пробрасывает в GameRoom без обработки.

- GameAndDot.Server/Game/GameRoom.cs - HandleAsync маршрутизирует входящие
  команды клиента: ready, team, card, accuse, say, ping.

- Остальные типы (welcome, players, start, state, quest, over, error) -
  исходящие: их формируют ServerObject и GameRoom и рассылают клиентам.

Итого: 1 (join) + 6 (команды клиента) + 7 (исходящие) + 1 (зарезервированный leader) = 15.
Поэтому в GameRoom перечислено меньше типов, чем в словаре протокола:
GameRoom обрабатывает только входящие команды, а исходящие - создаёт.


Цепочка одного сообщения (пример: игрок нажал «Готов»)
------------------------------------------------------

Шаг 1. Клиент отправляет
  GameAndDot/MainPage.xaml.cs:310   Send(msg) -> :312 SendAsync
  GameAndDot/Services/GraalClient.cs:50   SendAsync
  GraalClient.cs:58   await GraalProtocol.WriteAsync(_stream, msg);
  DotAndGame.Shared/GraalProtocol.cs:44 WriteAsync -> :24 сборка кадра -> :39-40 запись в сокет

Шаг 2. Сервер ЧИТАЕТ кадр
  GameAndDot.Server/ClientObject.cs:33   ProcessAsync   (запускается из ServerObject.cs:138)
  ClientObject.cs:52   var incoming = await GraalProtocol.ReadAsync(stream);
  DotAndGame.Shared/GraalProtocol.cs:52 ReadAsync -> принимаем сообщения

Шаг 3. ClientObject просто передаёт
  ClientObject.cs:56   await server.HandleGameMessageAsync(player, incoming);

Шаг 4. ServerObject просто передаёт
  ServerObject.cs:96-97   => gameRoom.HandleAsync(player, msg);

Шаг 5. GameRoom выбирает обработчик
  GameRoom.cs:28   HandleAsync
  GameRoom.cs:33   switch (msg.Type)
  GameRoom.cs:35   case "ready": await OnReadyAsync(player, msg); break;

Шаг 6. GameRoom ВЫПОЛНЯЕТ логику
  GameRoom.cs:80   OnReadyAsync
  GameRoom.cs:81   player.Ready = msg.Ready;
  GameRoom.cs:83   await server.BroadcastAsync(... "players" ...);
  GameRoom.cs:96   await StartGameAsync();

Шаг 7. Рассылка обратно
  GameRoom.cs:142  "start"    GameRoom.cs:419  "state"
  ServerObject.cs:38  SendToPlayerAsync -> :42 client.SendAsync(msg)
  ClientObject.cs:22  SendAsync -> :27 GraalProtocol.WriteAsync(stream, msg)

Шаг 8. Клиент ЧИТАЕТ и рисует
  GraalClient.cs:70  ReceiveLoopAsync   (запущен на :41 после join на :38)
  GraalClient.cs:72  var msg = await GraalProtocol.ReadAsync(_stream);
  GraalClient.cs:74  MessageReceived?.Invoke(msg);
  MainPage.xaml.cs:60 OnMessageReceived -> case "state" :77 -> ApplyState :125

Итог
----
  ClientObject.cs   читает (:52), пишет (:27), логики нет — только передаёт (:56)
  GraalClient.cs    читает (:72), пишет (:58), логики нет — только передаёт (:74)
  ServerObject.cs   только передаёт/рассылает
  GameRoom.cs       выполняет логику


Шифрование
----------

Кадр шифруется целиком. На проводе:

  длина блока (4) | salt (32) | iv (16) | шифртекст

- AES-256-CBC, заполнение PKCS7;
- ключ - PBKDF2-HMAC-SHA256, 10 000 итераций, из общей фразы (GraalProtocol.PassPhrase);
- salt и iv - новые на каждое сообщение, передаются открыто (нужны получателю);
- секретен только шифртекст.
