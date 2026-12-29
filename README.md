# Sheepshead

Five-handed [Sheepshead](https://en.wikipedia.org/wiki/Sheepshead_(card_game)) for Windows: you against four computer players.

- Partner by **called ace** or **jack of diamonds**
- Optional rules: leaster, doubler, redeal or forced pick when everyone passes, calling up, going alone, double on the bump, cracking and blitzing
- Three strengths of computer players, and hints
- Results and statistics for every player, kept between sessions
- Replay: play any of your recent hands again without counting it
- Four card designs, in a window that scales

Not included: three- and four-handed play.

## Play

You need Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download) or later. In the folder with this file:

    dotnet run --project src/Sheepshead.App -c Release

The Rules button in the game explains everything. Rule changes in Settings apply from the next hand.

## Develop

    dotnet test -c Release

- `src/Sheepshead.Core`: cards, rules, scoring and computer players, without any interface code
- `src/Sheepshead.App`: the window (WPF)
- `tests/Sheepshead.Tests`: checks of the rules and the computer players
- `tools/Sheepshead.Match`: measures how much better Expert plays than Strong, over thousands of hands
- `tools/Sheepshead.Tune`: tunes the numbers Expert plays by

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
