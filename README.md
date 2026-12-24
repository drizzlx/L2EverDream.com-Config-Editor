# L2Everdream Config

**Change every setting of your own L2Everdream world and your Lineage 2 client, without opening a single config file.**

[L2Everdream](https://l2everdream.com) lets you run a full Lineage 2 Interlude world on your own PC. That world is controlled by well
over a thousand settings spread across dozens of `.ini` files, some encrypted, some quietly rewritten by the launcher, and all named
things like `RateDropSpoil` or `AltPartyRange2`.

L2Everdream Config puts all of them in one window, with plain-English names, grouped by what they do, and limited to values the server
accepts. It also edits your characters' adena and inventories, and backs up everything before it changes anything.

![The Server tab](docs/images/server.png)

> **For your local world only.** It edits the world and the client **on your own computer**. It cannot touch the public L2Everdream
> servers, and it never starts, stops or controls your world, its database or the game — that stays the launcher's job.
>
> **📖 [Full guides and a reference for all 1,409 settings are here](docs/wiki/Home.md).**

## Download and run

Get the latest version from the [Releases page](https://github.com/drizzlx/L2EverDream.com-Config-Editor/releases/latest):

| Download | Size | |
|---|---|---|
| **standalone** | 54 MB | Nothing else to install. **Pick this one.** |
| **needs-dotnet** | 1 MB | Smaller, but needs the [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0) first. |

Unzip anywhere and run `L2EverdreamConfig.exe`. There is no installer. If Windows shows "Windows protected your PC", click **More
info** → **Run anyway** (it appears for any program without a paid code-signing certificate).

The first time, each tab asks for a folder: your L2Everdream install (usually `%LOCALAPPDATA%\L2Everdream`) and your
Lineage 2 client. From the install folder the program finds the world version the launcher is running, and follows it after
updates. Nothing is written until you click **Save changes**.

→ [Installation and first run](docs/wiki/Installation-and-First-Run.md)

## What you can do

| | |
|---|---|
| **[Server settings](docs/wiki/Server-Settings.md)** | 1,322 game and login settings plus the launcher's world settings, in 16 categories with search, filters and plain-English names. Every value is checked before it is saved. |
| **[Rates](docs/wiki/Rates-and-Drops.md)** | One number sets how fast your world is — experience, drops, spoil, adena and quest rewards together — split between drop chance and drop amount so none of it is wasted. |
| **[Drops](docs/wiki/Rates-and-Drops.md#the-drops-tab)** | Every monster in your world: what it gives, how often and how much, at retail rates, at your world's rates, or at a rate you are thinking about. The monster and the item icons are drawn from your own game client. |
| **[Custom skill durations](docs/wiki/Custom-Skill-Durations.md)** | Make buffs, songs and dances last longer (or shorter), one by one or hundreds at a time. |
| **[Client settings](docs/wiki/Client-Settings.md)** | Graphics, sound, interface and connection settings, including the encrypted `l2.ini`. |
| **[How settings affect each other](docs/wiki/How-Settings-Affect-Each-Other.md)** | Cards say what a setting depends on, when it has no effect right now, and what it controls. |
| **[Custom Config](docs/wiki/Custom-Config.md)** | A read-only view of how L2Everdream differs from stock L2J Mobius. |
| **[Characters and inventories](docs/wiki/Characters-and-Inventories.md)** | Adena, items and enchant levels of logged-out characters. New items are handed to the server to deliver, never written behind its back, and inventory limits are enforced as the server counts them. |
| **[GM shop](docs/wiki/GM-Shop.md)** | A shopkeeper beside the gatekeeper in every town, selling your world's own items at your world's own prices. It writes files of its own that an L2Everdream update leaves alone, and takes every one of them back out when you want it gone. |
| **[Backups and restore](docs/wiki/Backups-and-Restore.md)** | Every save, character change and restore is backed up first, and can be put back. |
| **[Full backups](docs/wiki/Full-Backups-and-Launcher-Updates.md)** | Back up every settings file before an L2Everdream update, then compare afterwards and tick what you want restored. |

![The Rates tab](docs/images/rates.png)

![The Drops tab](docs/images/drops.png)

![The GM Shop tab](docs/images/gm-shop.png)

![Comparing a full backup with the files after an L2Everdream update](docs/images/full-backup-compare.png)

## Safety

- Nothing is written until you save (or confirm a character change or restore).
- Everything is backed up first, so any change can be put back.
- Values the server would reject are refused, with a plain reason.
- Client settings are never saved while the game is running, files are never restored while the world runs, and characters are only
  changed while they're logged out.
- The few values the launcher rewrites on every start are shown locked, with the reason.

→ [Privacy and safety](docs/wiki/Privacy-and-Safety.md) · [Troubleshooting and FAQ](docs/wiki/Troubleshooting-and-FAQ.md)

## Privacy

It never connects to the internet: no update checks, no analytics, no telemetry. Its only connections are to your own PC — checking
whether your world is running, and reading your world's database for the Characters tab.

## For developers

Requires Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```
git clone https://github.com/drizzlx/L2EverDream.com-Config-Editor.git
cd L2EverDream.com-Config-Editor
dotnet build L2EverdreamConfig.slnx
dotnet test tests/L2Config.Core.Tests
dotnet run --project src/L2Config.App
```

| Project | What it is |
|---|---|
| `src/L2Config.Core` | No UI: catalog, INI editing and the client ini codec, saving, backups and restore, world database, skill and item catalogs |
| `src/L2Config.App` | The WPF app (MVVM, no UI libraries) |
| `tests/L2Config.Core.Tests` | 150 xUnit tests |
| `catalog/` | The friendly layer: curated names and relations, the Python generators, the generated catalog |
| `docs/wiki/` | The source of the [guides](docs/wiki/Home.md), including the generated settings reference |

The only third-party runtime package is [MySqlConnector](https://mysqlconnector.net/) (MIT).
[`PROJECT.md`](PROJECT.md) is the full project guide, and
[`research/L2EVERDREAM-KNOWLEDGE.md`](research/L2EVERDREAM-KNOWLEDGE.md) documents how L2Everdream, its launcher and the client work.
More in [For developers](docs/wiki/For-Developers.md).

## Licence

[MIT](LICENSE) — use it, change it, share it. Attribution is the only condition, and there is no warranty.

## Credits

L2Everdream Config was created by **[PlexXoniC](https://github.com/PlexXoniC/L2EverDream.com-Config-Editor)**. This copy continues that work under the same licence.

Thanks to the **L2Everdream** project for making a local Lineage 2 world easy to run, and for knowing this tool was being built, and to
the **L2J Mobius** project, whose server this is built on and whose config comments are the source of most setting descriptions.

This is an independent tool. It is **not an official L2Everdream product** and is not endorsed by the L2Everdream or L2J Mobius
projects. Please don't send them support requests about it. For this tool, tell us in the L2Everdream Discord.

Lineage II is a trademark of NCSOFT Corporation. This project is not affiliated with or endorsed by NCSOFT.
