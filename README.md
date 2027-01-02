# Sheepshead

Five-handed [Sheepshead](https://en.wikipedia.org/wiki/Sheepshead_(card_game)) for Windows: you against four computer players.

![The table during a hand](docs/screenshot.png)

## Download

1. Get the `win-x64` zip from the [latest release](https://github.com/alanschrank/SheepsheadCardGame/releases/latest), right-click it and choose **Extract All**.
2. Open the extracted folder and start `Sheepshead.exe`.

You need 64-bit Windows 10 or 11 and nothing else. There is also a `win-arm64` zip, made for PCs with an ARM processor, such as a Snapdragon; if you are not sure, take `win-x64`. The program is not digitally signed, so Windows may show "Windows protected your PC". If you trust the download, choose **More info**, then **Run anyway**.

**Played a few hands?** I'd like to hear how it went, good or bad, and which house rules you play by: [open an issue](https://github.com/alanschrank/SheepsheadCardGame/issues). You need a free GitHub account, and issues are public.

## Features

- Partner by **called ace** or **jack of diamonds**
- Optional rules: leaster, doubler, redeal or forced pick when everyone passes or a player is dealt nothing, calling up, going alone, double on the bump, cracking and blitzing
- Three levels of computer players, set for each one, and hints
- Named configurations, to switch between sets of house rules and other settings
- Results and statistics for every player, kept between sessions
- Replay: play any of your recent hands again without counting it, also against players of other levels
- Four card designs, in a window that scales

Not included: three- and four-handed play.

## Play

Rules in the Help menu (F1) explains the rules, the levels and the keys. Settings and Replay are in the Game menu. Rule changes in Settings apply from the next hand.

When you pick, the two cards from the blind are outlined in blue in your hand until you have buried.
The two cards a picker buried lie face down beside them. Right-click your own to look at them for a few seconds; a setting turns this off.
The picker, the partner once known and the first player to crack are highlighted in gold, blue and red, and the dealer in violet until the first card is played. Another setting leaves only their badges.
When everyone passes and a leaster is played, the table says so and turns dark red until the hand is over.
Whoever takes a trick flashes twice before the next lead, unless a setting is off.

The panel on the right, with the hand's details and what has happened, can be unpinned with the pin in its corner or Ctrl+D. Then only a narrow tab shows, which also says what the hand counts if that is more than ×1. Click the tab to open the panel for a moment, and the pin to keep it open.

### House rules

All of these are in Settings:

| Setting | Choices | At first |
|---|---|---|
| Partner | Called ace, or jack of diamonds | Called ace |
| If everyone passes | Leaster; deal again with the next hand doubled; deal again; dealer must pick | Leaster |
| Passed hands double | Again each time, up to ×32; only once; one more hand each (with the next hand doubled only) | Again each time |
| Holding the J♦, the picker calls the next jack | On or off (jack of diamonds only) | On |
| Turn up the picker's face-down card when it is played | On or off (called ace only) | Off |
| The picker may go alone | On or off | On |
| Double on the bump | On or off | On |
| Deal again if a player gets no trump and no points | On or off | Off |
| Cracking, with recrack and re-recrack | Off; opponents who had not passed; any opponent | Off |
| Blitzing | Any of black queens, red queens, black jacks, red jacks | None |
| Blitzing while passing on the blind | On or off | Off |

### Computer players

Each computer player has a level, shown below its name:

- **Casual** goes by rules of thumb.
- **Strong** also plays out random deals that fit what it has seen.
- **Expert** looks at more deals, trusts those that explain the play so far, and works out the last tricks exactly.

None of them can see hidden cards. They were tuned on simulated hands and do not change with the games you play.

### Replays

While replaying a hand, right-click a computer player to change its level for that replay.

## Develop

You need Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download) or later. In the folder with this file, start the game or run the tests:

    dotnet run --project src/Sheepshead.App -c Release
    dotnet test -c Release

- `src/Sheepshead.Core`: cards, rules, scoring and computer players, without any interface code
- `src/Sheepshead.App`: the window (WPF)
- `tests/Sheepshead.Tests`: checks of the rules and the computer players
- `tools/Sheepshead.Match`: measures how much better Expert plays than Strong, over thousands of hands
- `tools/Sheepshead.Tune`: tunes the numbers Expert plays by
- `tools/package.ps1`: builds the zip for players, in `artifacts`; add `-Architecture arm64` for ARM PCs
- `tools/check-package.ps1`: unpacks that zip, starts the game and closes it again

To release a version, set it and its date in `src/Sheepshead.App/Sheepshead.App.csproj`, describe it in `docs/releases`, and push a tag such as `v0.9.0`. GitHub then runs the tests on an x64 and an ARM64 PC, builds and starts the game on each, and drafts the release with both zips, to be checked and published by hand.

The game keeps its settings (`settings.json`), named configurations (`configurations.json`), results (`history.jsonl`) and recent deals (`deals.json`) in `%APPDATA%\Sheepshead`,
and sends nothing anywhere. Set the environment variable `SHEEPSHEAD_DATA` to use another folder.

## References

Sheepshead has many house rules. These describe the game and its variants:

- [Sheepshead (card game)](https://en.wikipedia.org/wiki/Sheepshead_(card_game)) on Wikipedia
- [Sheepshead](https://www.pagat.com/schafkopf/shep.html) on Pagat, the card game rules site

No text or images from them are used. The cards are drawn by the program itself.

## Credits

The game uses only [.NET](https://github.com/dotnet/runtime) and [WPF](https://github.com/dotnet/wpf) (MIT License).

These are used only to run the tests, are downloaded from NuGet when needed, and are not part of the game:

| Library | License |
|---|---|
| [xUnit.net](https://github.com/xunit/xunit) and its [Visual Studio runner](https://github.com/xunit/visualstudio.xunit) | Apache 2.0 |
| [Microsoft.NET.Test.Sdk](https://github.com/microsoft/vstest) | MIT |
| [Coverlet](https://github.com/coverlet-coverage/coverlet) | MIT |

## License

[MIT](LICENSE). Copyright (c) 2026 Alan Schrank.
