# Sheepshead

Five-handed Sheepshead for Windows: you against four computer players. .NET 10, WPF.

Partner rule, chosen in Settings: **called ace** or **jack of diamonds**. Also there: what happens when everyone
passes (leaster, doubler, redeal, dealer must pick), calling up, going alone, double on the bump, cracking, blitzing, strength, speed, names, card designs.
Rule changes apply from the next hand. The Rules button in the game explains everything.

    dotnet run --project src/Sheepshead.App      play
    dotnet test -c Release                       check the rules and the computer players

- `src/Sheepshead.Core`: cards, rules, scoring and computer players, without any interface code
- `src/Sheepshead.App`: the window
- `tests/Sheepshead.Tests`

Settings (`settings.json`) and the results of every hand (`history.jsonl`) and the last deals (`deals.json`) are stored in `%APPDATA%\Sheepshead`.
The History button shows the results, and Replay lets you play a recent deal again without counting it; Settings has a button to clear them. Set the environment variable `SHEEPSHEAD_DATA` to use another folder. Not included: three- and four-handed play.
`Sheepshead THE Game` is a separate, older program; nothing here uses its files.
