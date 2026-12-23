<p align="center">
  <img src="docs/icon.png" width="128" alt="Gmail Trash Cleaner icon" />
</p>

<h1 align="center">Gmail Trash Cleaner</h1>

<p align="center">
  <a href="https://github.com/ArdanOne/GmailTrashCleaner/actions/workflows/ci.yml"><img src="https://github.com/ArdanOne/GmailTrashCleaner/actions/workflows/ci.yml/badge.svg" alt="CI" /></a>
  <img src="https://img.shields.io/badge/.NET-10-512BD4" alt=".NET 10" />
  <img src="https://img.shields.io/badge/Avalonia-12-8B44AC" alt="Avalonia 12" />
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-green" alt="MIT license" /></a>
</p>

<p align="center">
  A small cross-platform desktop utility that <b>continuously empties the Gmail Trash folder over IMAP</b> —
  built for mailboxes with millions of messages, where the web UI's “Empty Trash now” hangs and gives up.
  <br /><br />
  <a href="README.ru.md">Русская версия</a>
</p>

![Main window](docs/screenshot.png)

## Why

On very large mailboxes Gmail's “Empty Trash now” button is unreliable: the operation stalls, times out and has to be restarted by hand. This tool connects over IMAP and grinds through the Trash in batches for as long as it is running — surviving connection drops, Gmail throttling errors and hour-long sessions without supervision. The Trash may keep being refilled from outside (e.g. you keep deleting mail in the web UI); the cleaner just keeps draining it.

## Features

- **Batch deletion** — `STORE +FLAGS.SILENT (\Deleted)` + `EXPUNGE` by sequence numbers, 1–10 000 messages per batch (default 1000).
- **Runs unattended for hours** — automatic reconnect 30 s after a connection drop; 120 s backoff on Gmail's `[ALERT] Too many simultaneous connections`; unlimited retries.
- **Gmail-aware error handling** — sporadic `NO System Error (Failure)` responses on STORE/EXPUNGE are treated as routine: logged, then the loop continues.
- **Single IMAP connection** for both the cleaning worker and the counters — Gmail's ~15-connection limit is shared with your other mail clients.
- **Live statistics** — messages left in Trash, messages in All Mail, deleted this session, speed (messages/min) and ETA.
- **Real-time chart** — Trash and All Mail counts over time (ScottPlot).
- **Log panel** — timestamped, auto-scrolling, last 500 lines.
- **Idle-aware** — when the Trash is empty it keeps polling every 15 s and resumes deleting as soon as the Trash refills.
- **Soft stop** — Stop (or closing the window) waits for the current IMAP operation to finish instead of killing the connection mid-command.

## Safety model

- The app **only ever modifies `[Gmail]/Trash`**. All Mail is read with `STATUS` — never written.
- The password is **never stored** — you type it on every launch. Only the email and batch size are saved to a local JSON file.
- Expunging messages from Trash is **permanent**. That is the entire point of this tool — but make sure it is what you want.

## Requirements

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- A Gmail account with:
  - IMAP access enabled (Gmail → Settings → *Forwarding and POP/IMAP*),
  - an [App Password](https://support.google.com/accounts/answer/185833) (requires 2-Step Verification) — OAuth is deliberately not used,
  - the Trash folder visible over IMAP (Gmail → Settings → *Labels* → Trash → *Show in IMAP*).

## Build and run

```bash
dotnet run --project src/GmailTrashCleaner
```

Works on Windows, macOS and Linux (Avalonia UI, no platform-specific dependencies).

## How it works

```text
loop while not stopped:
    SELECT "[Gmail]/Trash"                    -> count
    if count == 0: update counters, wait 15 s, continue
    n = min(count, batch size)
    STORE 1:n +FLAGS.SILENT (\Deleted)        # sequence numbers, not UIDs
    EXPUNGE
    update statistics and chart
```

- IMAP endpoint: `imap.gmail.com:993`, SSL-on-connect, LOGIN with the app password.
- Socket timeout is 300 s — Gmail operations on huge folders can legitimately take minutes.
- Counters (`STATUS "[Gmail]/All Mail"` / Trash count) refresh roughly every 30 s and after every deleted batch, over the same connection.

## Settings

Email and batch size are stored in:

| OS      | Path                                                     |
| ------- | -------------------------------------------------------- |
| Windows | `%APPDATA%\GmailTrashCleaner\settings.json`               |
| Linux   | `~/.config/GmailTrashCleaner/settings.json`               |
| macOS   | `~/Library/Application Support/GmailTrashCleaner/settings.json` |

The password is never written to disk.

## Tech stack

[Avalonia UI 12](https://avaloniaui.net/) · [MailKit](https://github.com/jstedfast/MailKit) · [ScottPlot 5](https://scottplot.net/) · [CommunityToolkit.Mvvm](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/) · .NET 10

## License

[MIT](LICENSE)
