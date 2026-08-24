<p align="center">
  <img src="docs/icon.png" width="128" alt="Иконка Gmail Trash Cleaner" />
</p>

<h1 align="center">Gmail Trash Cleaner</h1>

<p align="center">
  <a href="https://github.com/idev-oss/GmailTrashCleaner/actions/workflows/ci.yml"><img src="https://github.com/idev-oss/GmailTrashCleaner/actions/workflows/ci.yml/badge.svg" alt="CI" /></a>
  <img src="https://img.shields.io/badge/.NET-10-512BD4" alt=".NET 10" />
  <img src="https://img.shields.io/badge/Avalonia-12-8B44AC" alt="Avalonia 12" />
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-green" alt="Лицензия MIT" /></a>
</p>

<p align="center">
  Небольшая кроссплатформенная десктоп-утилита, которая <b>непрерывно выгребает корзину Gmail по IMAP</b> —
  для ящиков с миллионами писем, на которых кнопка «Empty Trash now» в веб-интерфейсе виснет и обрывается.
  <br /><br />
  <a href="README.md">English version</a>
</p>

![Главное окно](docs/screenshot.png)

## Зачем

На очень больших ящиках кнопка «Очистить корзину» в Gmail ненадёжна: операция висит, обрывается, её приходится запускать заново вручную. Эта утилита подключается по IMAP и, пока запущена, удаляет содержимое корзины порциями — переживая обрывы соединения, троттлинг Gmail и многочасовые сессии без присмотра. Корзина может пополняться извне (например, вы продолжаете удалять письма в веб-интерфейсе) — программа просто продолжает её опустошать.

## Возможности

- **Порционное удаление** — `STORE +FLAGS.SILENT (\Deleted)` + `EXPUNGE` по sequence-номерам, от 1 до 10 000 писем за приём (по умолчанию 1000).
- **Работает часами без присмотра** — автоматическое переподключение через 30 с после обрыва; пауза 120 с при `[ALERT] Too many simultaneous connections`; число попыток не ограничено.
- **Знает повадки Gmail** — спорадические ответы `NO System Error (Failure)` на STORE/EXPUNGE считаются штатными: строка в лог, цикл продолжается.
- **Одно IMAP-соединение** и для удаления, и для счётчиков — лимит Gmail (~15 одновременных подключений) делится с другими вашими почтовыми клиентами.
- **Живая статистика** — осталось в корзине, писем в All Mail, удалено за сессию, скорость (писем/мин) и ETA.
- **График в реальном времени** — количество писем в корзине и в All Mail по времени (ScottPlot).
- **Лог-панель** — таймстампы, автопрокрутка, последние 500 строк.
- **Пустая корзина — не повод выходить** — опрос каждые 15 с и автоматическое возобновление удаления, как только корзина пополнилась.
- **Мягкая остановка** — Stop (и закрытие окна) дожидается конца текущей IMAP-операции, а не рвёт соединение на полуслове.

## Модель безопасности

- Программа **изменяет только `[Gmail]/Trash`**. All Mail лишь читается через `STATUS` — никаких операций записи.
- Пароль **нигде не сохраняется** — вводится при каждом запуске. На диск пишутся только email и размер порции.
- Удаление из корзины через EXPUNGE **безвозвратно**. В этом и смысл утилиты — но убедитесь, что вам нужно именно это.

## Требования

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- Аккаунт Gmail, в котором:
  - включён IMAP (Gmail → Настройки → *Пересылка и POP/IMAP*),
  - создан [пароль приложения](https://support.google.com/accounts/answer/185833) (нужна двухэтапная аутентификация) — OAuth сознательно не используется,
  - корзина видна по IMAP (Gmail → Настройки → *Ярлыки* → Корзина → *Показывать в IMAP*).

## Сборка и запуск

```bash
dotnet run --project src/GmailTrashCleaner
```

Работает на Windows, macOS и Linux (Avalonia UI, без платформо-специфичных зависимостей).

## Как это работает

```text
цикл, пока не остановлен:
    SELECT "[Gmail]/Trash"                    -> count
    если count == 0: обновить счётчики, подождать 15 с, continue
    n = min(count, размер порции)
    STORE 1:n +FLAGS.SILENT (\Deleted)        # sequence-номера, не UID
    EXPUNGE
    обновить статистику и график
```

- IMAP: `imap.gmail.com:993`, SSL-on-connect, LOGIN с паролем приложения.
- Таймаут сокета 300 с — операции Gmail на огромных папках законно занимают минуты.
- Счётчики (`STATUS "[Gmail]/All Mail"` / количество в корзине) обновляются примерно раз в 30 с и после каждой удалённой порции, тем же соединением.

## Настройки

Email и размер порции хранятся в:

| ОС      | Путь                                                     |
| ------- | -------------------------------------------------------- |
| Windows | `%APPDATA%\GmailTrashCleaner\settings.json`               |
| Linux   | `~/.config/GmailTrashCleaner/settings.json`               |
| macOS   | `~/Library/Application Support/GmailTrashCleaner/settings.json` |

Пароль на диск не пишется никогда.

## Стек

[Avalonia UI 12](https://avaloniaui.net/) · [MailKit](https://github.com/jstedfast/MailKit) · [ScottPlot 5](https://scottplot.net/) · [CommunityToolkit.Mvvm](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/) · .NET 10

## Лицензия

[MIT](LICENSE)
