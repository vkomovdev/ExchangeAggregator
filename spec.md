# Spec: тестовое задание Senior C# Developer — сервер агрегации биржевых данных

Этот документ фиксирует исходное задание и то, что по нему реализовано,
пункт за пунктом, со ссылками на конкретный код. `README.md` описывает
проект «снаружи» (как запустить, инженерные решения и trade-offs); этот
файл — трассировка «требование → реализация» для проверки полноты покрытия.

## Формулировка задания

> Разработать имитацию системы сбора, обработки и хранения ценовых данных с
> нескольких бирж в реальном времени. Система состоит из двух частей:
> 1. Имитаторы бирж (WebSocket-серверы) — 2–3 сервера, каждый со своим
>    форматом потока котировок.
> 2. Сервер-агрегатор — подключается ко всем имитаторам, собирает,
>    обрабатывает и сохраняет данные.
>
> Важен не объём кода, а инженерные решения под нагрузкой и при сбоях:
> обрывы соединений, всплески, проблемы с БД.

---

## Часть 1. Имитаторы бирж

| Требование | Реализовано | Где в коде |
|---|---|---|
| 2–3 WebSocket-сервера | 3 биржи: **Bybit**, **Binance**, **Polygon** — один и тот же проект, запущенный 3 раза с разным профилем (`Simulator__Profile`), а не 3 копипасты | `src/ExchangeAggregator.Simulator`, `docker-compose.yml` (сервисы `simulator-bybit`/`simulator-binance`/`simulator-polygon`) |
| Поток котировок: тикер, цена, объём, timestamp | Случайное блуждание цены по 5 тикерам (AAPL, MSFT, GOOG, TSLA, AMZN), настраиваемая частота (`RatePerSecond`, по умолчанию 250/сек на биржу) | `Simulator/QuoteGenerator.cs`, `Simulator/Services/QuoteBroadcastService.cs` |
| Форматы заметно отличаются: разные имена полей | `ticker`/`symbol`/`instrument`, `price`/`p`/`last`, `volume`/`qty`/`size` | `Simulator/Profiles/BybitProfile.cs`, `BinanceProfile.cs`, `PolygonProfile.cs` |
| Разные типы (цена строкой vs числом) | Bybit/Polygon — число, Binance — строка (`"123.45"`) | там же |
| Разный формат времени | Bybit: Unix-мс числом · Binance: ISO-8601 строкой · Polygon: Unix-секунды дробным числом | там же |
| Команда на сбой: разрыв соединения | `{"command":"disconnect"}` через `/control` → `ConnectionRegistry.CloseAllAsync()` разрывает все текущие сокеты | `Simulator/Services/ConnectionRegistry.cs`, `Simulator/Services/FaultController.cs`, `Simulator/Program.cs` (`/control`) |
| Команда на сбой: периодический дубликат | `{"command":"duplicate","count":N}` → повторно рассылает последние N котировок из кольцевого буфера, побайтово идентичные | `Simulator/Services/RecentQuoteBuffer.cs`, `Simulator/Services/QuoteBroadcastService.cs` |
| *(доп., не в задании, но нужно для 2.2)* команда `pause` — данные перестают идти, сокет остаётся открытым | Имитирует «зависшее» соединение для проверки idle-watchdog агрегатора | `FaultController.RequestPause` |

---

## Часть 2. Сервер-агрегатор

### 2.1. Сбор данных

| Требование | Реализовано | Где в коде |
|---|---|---|
| Параллельные WebSocket-подключения ко всем имитаторам одновременно | `ExchangeSupervisor` создаёт по одному `ExchangeConnector` на биржу из конфига и запускает их как независимые `Task` через `Task.WhenAll` | `Aggregator/Connectivity/ExchangeSupervisor.cs` |
| Проблема одного источника не останавливает остальные | `ExchangeConnector.RunAsync` не выбрасывает исключений наружу (кроме отмены) — все сбои перехватываются внутри собственного цикла; `RunIsolatedAsync` — защитный внешний слой на случай бага | `Aggregator/Connectivity/ExchangeConnector.cs`, `ExchangeSupervisor.RunIsolatedAsync` |

### 2.2. Переподключение

| Требование | Реализовано | Где в коде |
|---|---|---|
| Автоматическое переподключение с экспоненциальным backoff | `ComputeBackoffDelay`: `ReconnectBaseDelayMs × 2^attempt` (база 500мс), потолок `ReconnectMaxDelayMs` (30с), джиттер 0–250мс | `ExchangeConnector.ComputeBackoffDelay` |
| Работает многократно, не один раз | Бесконечный `while (!ct.IsCancellationRequested)` в `RunAsync`; счётчик попыток сбрасывается только при успешном коннекте | `ExchangeConnector.RunAsync` |
| Обнаружение «зависшего» соединения по idle-таймауту | Отдельная задача-watchdog на `PeriodicTimer`, проверяет каждую секунду разрыв между `now` и временем последнего сообщения; при превышении `IdleTimeoutSeconds` (10с) отменяет связанный токен и форсирует reconnect, не дожидаясь TCP-таймаута | `ExchangeConnector.RunIdleWatchdogAsync` |

### 2.3. Обработка потока

| Требование | Реализовано | Где в коде |
|---|---|---|
| Нормализация к единому формату (тикер, цена, объём, timestamp, источник) | `NormalizedTick` — общая запись; по парсеру на биржу (`IQuoteParser`), различаются только форматом входа | `Common/NormalizedTick.cs`, `Aggregator/Parsing/{Bybit,Binance,Polygon}QuoteParser.cs` |
| Дедупликация: описан ключ и окно в README | Ключ: `Source\|Ticker\|Timestamp\|Price\|Volume`. Окно: 5 секунд, скользящее. Описано в README, раздел «Дедупликация» | `Common/NormalizedTick.cs` (`DedupKey`), `Aggregator/Dedup/SlidingWindowDeduplicator.cs`, `README.md` |
| Потокобезопасность дедупликации под конкуренцией нескольких источников | `ConcurrentDictionary<string, long>` + CAS-цикл (`TryUpdate`/`TryAdd`) вместо `lock` — конкурентные писатели никогда не блокируют друг друга на мьютексе | `Aggregator/Dedup/SlidingWindowDeduplicator.cs` |

### 2.4. Хранение в БД

| Требование | Реализовано | Где в коде |
|---|---|---|
| Сохранение обработанных тиков в БД | PostgreSQL, таблица `ticks` (`ticker`, `price`, `volume`, `ts`, `source`, `received_at`) | `Aggregator/Storage/PostgresTickRepository.cs` |
| Батчинг, без поштучной вставки | Батч по 200 тиков или 500мс (что раньше), запись через бинарный `COPY` Npgsql | `Aggregator/Storage/BatchWriterService.cs` (сборка батча), `PostgresTickRepository.WriteBatchAsync` |
| Поведение при ошибке записи — не проглоченное исключение | 1) ретрай батча ×3 с backoff → 2) ограниченный in-memory overflow-буфер (50 батчей) с дренированием на следующих циклах → 3) только при заполнении overflow — явный drop со `LogError` и счётчиком `Metrics.DbDropped`. Описано в README, раздел «Обработка ошибок БД» | `BatchWriterService.FlushWithRetryAsync`, `TryDrainOverflowAsync` |

### 2.5. Мониторинг

| Требование | Реализовано | Где в коде |
|---|---|---|
| Логирование подключений/отключений/ошибок | `ILogger` с префиксом `[{Exchange}]` на каждом переходе состояния коннектора; отдельные логи на провал записи в БД, overflow, drop | `ExchangeConnector`, `BatchWriterService` |
| Счётчик обработанных и записанных тиков | `Received`, `Duplicates`, `ParseFailures`, `Written`, `DbDropped`, `Reconnects` — `Interlocked`-счётчики | `Aggregator/Monitoring/Metrics.cs` |
| Индикатор заполненности очереди/канала | Периодическая (5с) строка лога с `IngestQueue`/`StorageQueue`/`OverflowBatches`; та же информация — в `GET /api/metrics` для дашборда | `Aggregator/Monitoring/MetricsReporterService.cs` |

---

## Проверенные сценарии

| # | Сценарий | Как проверено |
|---|---|---|
| 1 | Умеренная нагрузка 500–1000 тиков/сек, без роста памяти, без молчаливых потерь | Вручную: 3 биржи по ~250/сек = ~750/сек суммарно, устойчиво в течение теста; `IngestQueue`/`StorageQueue` держались на 0/20000 — пайплайн не подпирает |
| 2 | Обрыв источника — переподключение, остальные источники продолжают работать | Вручную через `/control` (`disconnect`) и через панель управления в дашборде; автотест `ExchangeConnectorReconnectTests` — «нестабильная» биржа рвётся дважды подряд, «здоровая» не замирает ни на миг |
| 3 | Дубликаты после переподключения отсеиваются | Вручную: команда `duplicate` — в метриках `Duplicates` растёт ровно на отправленное количество, `Unique`/`Written` не меняются |
| 4 | Ошибка/недоступность БД — без молчаливых потерь | Вручную: остановил Postgres под нагрузкой → overflow-буфер заполнился, ретраи шли в лог → поднял Postgres → буфер полностью дочитался, `DbDropped` зафиксировал точное число отброшенного, если overflow успевал переполниться |

### Graceful shutdown

Требование: прекратить приём, дослать в БД уже принятые тики, drain с разумным таймаутом, без потери накопленного в памяти.

Реализовано через порядок регистрации hosted-сервисов (Generic Host
останавливает их в обратном порядке) + игнорирование `stoppingToken` в
основных циклах чтения каналов (`DeduplicationStage`, `BatchWriterService`)
в пользу естественного завершения через `Channel.Complete()` —
подробное обоснование в README, раздел «Graceful shutdown».

Проверено вручную: `SIGTERM` под нагрузкой ~750 тиков/сек — итоговое число
строк в Postgres точно совпало со счётчиком `Metrics.Written` (без потерь).
Отдельно обнаружен и исправлен нюанс: `stop_grace_period` Docker по
умолчанию (10с) короче внутреннего `HostOptions.ShutdownTimeout` (20с) —
исправлено в `docker-compose.yml` (`stop_grace_period: 30s`).

---

## Требования к качеству

| Требование | Как выполнено |
|---|---|
| Чистая архитектура, SOLID | Интерфейсы на границах: `IQuoteParser`, `IExchangeProfile`, `IDeduplicator`, `ITickRepository`. Каждый класс — одна ответственность (коннектор ≠ парсер ≠ дедупликатор ≠ запись в БД) |
| Расширяемость — новая биржа без переписывания существующего кода | Добавление биржи = новый `IQuoteParser` + одна строка DI + одна запись в конфиге. `ExchangeConnector`, каналы, дедупликация, хранение не знают о конкретных биржах. Подробный чек-лист — в README и разобран отдельно в диалоге |
| Потокобезопасность общего состояния | Дедупликатор — `ConcurrentDictionary`+CAS; счётчики — `Interlocked`; каналы — `System.Threading.Channels` (потокобезопасны по конструкции); overflow-буфер — `ConcurrentQueue` |
| Аккуратная работа с `CancellationToken`, без fire-and-forget/`.Result`/`.Wait()` | Везде `async`/`await` до самого верха; единственный сознательно fire-and-forget путь — рассылка в `LiveTickHub` (UI-наблюдение, явно задокументирован и не участвует в пути тика к БД) |

---

## Тестирование

18 тестов, `dotnet test`:

| Категория | Файл | Что проверяет |
|---|---|---|
| Нормализация | `Parsing/BybitQuoteParserTests.cs`, `BinanceQuoteParserTests.cs`, `PolygonQuoteParserTests.cs` | Штатный разбор + некорректный/неполный JSON для каждой биржи |
| Дедупликация — корректность | `Dedup/SlidingWindowDeduplicatorTests.cs` | Приём/отказ в пределах окна, повторный приём после истечения окна, выборочная зачистка просроченных |
| **Ломающий сценарий 1** | `Dedup/SlidingWindowDeduplicatorTests.cs` (`TryAdmit_ConcurrentWritesFromManyThreads_...`) | 200 ключей × 50 конкурентных попыток каждый из пула потоков — ровно один победитель на ключ, без потерянных/задвоенных допусков |
| **Ломающий сценарий 2** | `Connectivity/ExchangeConnectorReconnectTests.cs` | Поддельный WebSocket-сервер (`FakeExchangeServer`) рвётся дважды подряд, пока второй непрерывно стримит — здоровый коннектор не замирает, нестабильный переподключается оба раза |

---

## README

Присутствует (`README.md`), на русском, содержит:
- как поднять БД, имитаторы, агрегатор (Docker Compose и локально через dotnet);
- ключевые инженерные решения с обоснованием: модель дедупликации (ключ,
  окно), стратегия батчинга и записи в БД, поведение при ошибке БД,
  переподключение и backoff;
- раздел «Известные ограничения» — что осознанно не доделано и почему.

---

## Сделано сверх формулировки задания

Не требовалось явно, но добавлено по ходу работы и упомянуто отдельно —
не заменяет пункты выше, а дополняет их для удобства проверки:

- **HTTP/WebSocket API на агрегаторе** (`GET /api/exchanges`, `GET /api/metrics`,
  `GET /api/ticks/recent`, `WS /ws/live`, `POST /api/control/{exchange}/{command}`) —
  чисто наблюдательный слой поверх существующего пайплайна, ничего не меняет
  в логике сбора/обработки/хранения.
- **Дашборд на Vue 3** (`frontend/dashboard`) — статусы бирж, метрики в
  реальном времени, живые графики по тикерам, панель управления сбоями
  (те же команды `/control`, что и для ручной проверки).
- **Docker Compose для всего стека**, включая дашборд (nginx с
  reverse-proxy на агрегатор).
- **Микробенчмарки** (`benchmarks/ExchangeAggregator.Benchmarks`,
  BenchmarkDotNet) для горячего пути на каждый тик — парсинг и дедупликация.

## Известные ограничения

Полный список — в `README.md`, раздел «Известные ограничения» (overflow-буфер
только в памяти, нет автотеста на idle-watchdog целиком, дашборд без
аутентификации, нет партиционирования таблицы `ticks` и т.д.).

## Срок выполнения

См. `README.md`, раздел «Срок выполнения».
