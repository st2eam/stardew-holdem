![Stardew Hold'em — One more hand before 2 AM.](docs/images/banner.png)

# Stardew Hold'em

**English** · [简体中文](README.zh-CN.md) · [Nexus Mods](https://www.nexusmods.com/stardewvalley/mods/57768) · [Download v1.1.1](https://github.com/st2eam/stardew-holdem/releases/download/v1.1.1/StardewHoldem-1.1.1.zip) · [Release notes](https://github.com/st2eam/stardew-holdem/releases/tag/v1.1.1)

Play no-limit Texas Hold'em with villagers and friends at the Stardrop Saloon. The poker table replaces the pool table. It seats **2 to 6 players**, including villagers.

Two villagers can start a game while you are away. Watch a hand for free or join the next one. Villagers bluff and joke about their cards. When a villager says “Just a pair,” do you call?

> **Bets affect your farm's gold.** Each chip costs 1 G of in-game gold. On a farm with a shared wallet, all players use the same gold.

| The Stardrop Saloon | An all-in bet on the river |
| --- | --- |
| ![Villagers at the poker table beside the arcade machines](docs/images/saloon.png) | ![Six seats, five community cards and a decision to call or fold](docs/images/river.png) |

## What's new in 1.1.1

SMAPI can now check Nexus Mods and GitHub for updates to Stardew Hold'em. This fixes the `No update keys` warning. If you're on 1.0.0 or 1.1.0, install this update manually to get future notifications.

## What's new in 1.1.0

- **Freeze game time in single-player.** Open **Settings → Freeze game time** at the table or use Generic Mod Config Menu. A pause icon appears next to the clock. Time resumes when you close the table or turn the option off. The setting is off by default and saves automatically. Online and split-screen games keep their shared clock.
- **Villagers say goodbye.** After the six-second result, departing villagers take turns explaining why they're leaving. They share up to 2.5 seconds before seats change. You can see the bubbles in the saloon too. If everyone stays, the next hand starts on the usual schedule.
- **“I wanna see those cards!”** You might hear this when a villager calls on the river or calls to reach showdown. The usual rules for showing cards still apply.

## Install

Use **Stardew Valley 1.6.15** on PC and [SMAPI](https://www.nexusmods.com/stardewvalley/mods/2400) **4.5.2 or later**. For online play, the host and each player must install the same version of Stardew Hold'em.

1. Close the game.
2. Download [`StardewHoldem-1.1.1.zip`](https://github.com/st2eam/stardew-holdem/releases/download/v1.1.1/StardewHoldem-1.1.1.zip) from the release assets.
3. Extract the `StardewHoldem` folder into the game's `Mods` folder.
4. Check that `Mods/StardewHoldem/manifest.json` exists.
5. Start the game with SMAPI.

**Upgrading?** Extract the new files over the existing mod folder and keep your `config.json`. Everyone playing online should update together.

You can use Generic Mod Config Menu to change the table settings. Stardew Hold'em also works with Stardew Valley Expanded 1.15.11. Both are optional.

## Play your first hand

1. Go to the game room on the right side of the saloon.
2. Stand beside the poker table and interact with it.
3. Select **Watch for free** to see the game. To play, check the price and select **Buy & join**.
4. If a hand is in progress, wait for it to end. If six people are already playing, you join the queue.
5. Select **Leave** when you finish. After the hand ends, the game pays 1 G for each chip you have left.

If the table is empty, the host can select **Invite villagers**. This works even when the host watches. Invite one available villager to play with you. Invite two to watch them play.

**You have 30 seconds to act, even when the game clock is frozen.** If you run out of time, the game checks for you when possible. Otherwise, it folds your hand. At 1 AM, invitations close. No new hands start after that time.

## Gold and chips

You pay when you select **Buy & join**. If you are still in the queue, select **Cancel request** for a full refund.

Each buy-in gives you 100 big blinds. The default is **1,000 G**. The host can change the price before a player pays. The price stays fixed while a player has a seat or waits in the queue.

| Buy-in (G) | Small blind | Big blind |
| ---: | ---: | ---: |
| 200 | 1 | 2 |
| **1,000** | **5** | **10** |
| 10,000 | 50 | 100 |
| 100,000 | 500 | 1,000 |
| 1,000,000 | 5,000 | 10,000 |

For a custom buy-in, enter an amount from 200 to 100,000,000 G. The game rounds the amount to the nearest 200 G. For example, if you enter 1,743 G, you pay 1,800 G.

## Controls

| Action | How to do it |
| --- | --- |
| Fold | Press **F**. |
| Check or call | Press **C**. |
| Bet or raise | Select the amount. Press **R** to confirm. |
| Go all in | Select **All in**, then **Confirm all in**. |
| Review a hand | Open **History & odds** to see bets, pot odds and payouts. The timer keeps running. |

Use the mouse, keyboard or controller. The quick bets are ¼, ½, 100%, 150% and 200% of the pot. At showdown, the table highlights the best five cards and shows who won each pot.

<details>
<summary>More screenshots · Invitations, buy-in, table talk, showdown and split-screen play</summary>

| Invite villagers | Choose a buy-in |
| --- | --- |
| ![Available villagers and their locations](docs/images/invite.png) | ![Buy-in presets and wallet balance](docs/images/buy-in.png) |
| **Table talk** | **Showdown** |
| ![A villager talks during a bet](docs/images/talk.png) | ![Two pair wins the main pot](docs/images/showdown.png) |
| **Watch in Japanese** | **Local split-screen** |
| ![Five villagers play while you watch](docs/images/watch-ja.png) | ![Two players see their own cards at the same table](docs/images/split-screen.png) |

</details>

## Languages and multiplayer

The menus and dialogue use each player’s game language. The mod supports English, Simplified Chinese, Japanese, Korean, French, German, Spanish, Brazilian Portuguese and Russian.

Online and local split-screen games support shared and separate wallets. If you lose the connection while seated, you have 30 seconds to reconnect.

## Build and test

Use the .NET 10 SDK and PowerShell 7. The mod targets .NET 6. To run the automated tests without the game, run this command from the repository root.

```powershell
dotnet run --project tests/StardewHoldem.Tests -c Release
```

To build the mod, replace the example path with your game folder. The folder must contain SMAPI.

```powershell
./scripts/Build.ps1 -GamePath 'C:\Games\Stardew Valley'
```

The script runs the tests and writes the ZIP to `artifacts/`. See the [technical guide in Chinese](docs/guide.zh-CN.md) for the poker rules, source layout and test procedures.

## Credits

[st2eam](https://github.com/st2eam) adapted the poker engine from the boardgames project. The mod reads villager portraits from the game at run time. Villager decisions run locally.

OpenAI Codex and ChatGPT helped create the code, translations, dialogue, tests and documentation. The banner is AI-generated. The screenshots show the mod in the game.
