# Development

Made for Risk of Rain 2 1.5.1.1 (Unity 2021.3.45f2), BepInEx 5.4.2122 and HookGenPatcher 1.2.9.

## Build

The .NET 11 SDK is enough, on any system. The game isn't needed: its libraries come from NuGet.

```bash
dotnet build PersonalLoot.csproj -c Release    # bin/Release/netstandard2.1/PersonalLoot.dll
bash tools/pack.sh                             # dist/PersonalLoot-<version>.zip, to import in a mod manager
```

## What is where

| Path | Contents |
| --- | --- |
| `src/` | The mod. [How it works](DESIGN.md) goes through the main files. |
| `assets/` | Icons. `tools/make_icon.py` draws the one of the magnet. |
| `docs/images/` | Pictures of the README. |
| `tests/Program.cs` | Tests of the maths, without the game. |
| `tests/ingame/` | A second plugin that plays by itself and checks the mod in the real game. |
| `tools/pack.sh` | Builds the zip. |

## Tests

### The maths

```bash
dotnet run --project tests/BalanceTests.csproj
```

### In the game

One copy of the game starts a run, another one joins over the local network, and the host does the checks. Both write what happens in a shared folder, `bus/`.

> **Never install the test plugin in a profile you play with, and never ship it.** Both copies use the same Steam account, so it replaces the host's check of who is joining. It also blocks achievements and cloud saves, so that nothing reaches the real profile.

It runs on Linux with KDE, Proton 11.0 and systemd. The folder `~/ror2-test` needs:

| Path | Contents |
| --- | --- |
| `host/game`, `client/game` | Copies of the game folder, each with a `steam_appid.txt` that says `632360` |
| `host/compat`, `client/compat` | Copies of `steamapps/compatdata/632360` |
| `pack-source` | A copy of a mod manager profile, which at least has the mod's dependencies |
| `dll` | `PersonalLoot.dll` and `PersonalLootLab.dll` |
| `play.sh`, `queue.sh`, `lag.py` | The ones in `tests/ingame/` |

On btrfs, `cp --reflink=always` makes those copies take almost no space.

```bash
dotnet build PersonalLoot.csproj -c Release && dotnet build tests/ingame/Lab.csproj -c Release
# copy both DLLs to ~/ror2-test/dll, and then, in ~/ror2-test, with Steam open:
bash play.sh mini chest,shop,magnet     # only the dependencies
bash play.sh full sacrifice,boss        # the whole profile
```

- The names of the tests are in `RunAll`, in [Tests.cs](../tests/ingame/Tests.cs). The variables that change a run (players, lag, settings) are at the top of [play.sh](../tests/ingame/play.sh).
- `queue.sh` plays a list of runs and keeps the results of each one. `install.py` makes a profile from Thunderstore zips, to test exactly what the mod asks for.
- Don't skip the splash screen (`splash_skip 1`): Quality is left without its resources and its chests drop nothing, with or without this mod.
- `deaditems` and `slopes` change the stage. `starstorm` needs Starstorm 2 in the profile.
- A new equipment keeps the cooldown of the previous one: the tests wait for it with `Charged`.

### Results of 0.1.1

Only the magnet changed, so only what touches it was played again.

| Run | Pass / fail |
| --- | --- |
| Magnet, rules and chests, with Starstorm 2 0.6.51 | 30 / 0 |
| Magnet and rules on another stage, with Starstorm 2 | 21 / 0 |
| Magnet, rules, ledges and equipment drones, without other mods | 22 / 0 |
| Magnet, rules, chests and shops, with a large mod pack | 30 / 0 |

The Simple Magnet of Starstorm 2, used by the host with replacing turned off, pulled the items of the guest too. The guest saw them up to 13.7 m away from where they really were.

### Results of 0.1.0

| Run | Pass / fail |
| --- | --- |
| Only what the zip asks for, installed from scratch | 59 / 0 |
| Every situation, without other mods | 176 / 0 |
| Every situation, with a large mod pack | 218 / 0 |
| 45 minutes without restarting, with the pack | 280 / 3 |
| Three players | 9 / 0 |
| The 52 stages, with the pack (\*) | 265 / 2 |
| Every chest and shop in every mode, with the pack (\*) | 111 / 1 |
| Four players (\*) | 18 / 0 |
| Save and continue, with ProperSave (\*) | 20 / 0 |
| Joining halfway through a stage, with DropInMultiplayer (\*) | 33 / 0 |
| 100 ms of lag each way and 3 % of packets lost (\*) | 17 / 0 |
| Eclipse (\*\*) | 31 / 0 |

(\*) With the previous build, which only differs in the Artifact of Delusion with shared chests. (\*\*) With an earlier build.

The failures:

- **Stages (2) and long run (2 of 3):** two bosses of the game throw an exception when the test kills them at once. It also happens without the mod.
- **Long run (1 of 3):** an error of the test itself. The guest most likely died right after coming back to the run.
- **Chests (1):** a coin from the previous chest that landed late.

Other findings:

- After 45 minutes, nothing that the mod had added on earlier stages was still in memory.
- If somebody lacks the mod, the game doesn't let them in and says which one is missing.
- Given to a dead player: 208 items of the game, and 776 with the pack.
- Magnet on 48 spots of three maps: 1 of 384 items ended up more than 15 m away.

Not tested: two computers over the internet, and more than four players. The four players were two in split screen on each copy.

Seen during the tests and not caused by this mod: sometimes a player doesn't respawn until the next stage (1 in 24 stages), and LunarCoinShareOnPickup logs an exception for each coin. Drifter's projectile also logs one on the other machines, judging by the game's code.

## Publish a version

1. Change the version in `manifest.json`, `src/Plugin.cs` and `PersonalLoot.csproj`, and write it in `CHANGELOG.md`.
2. Commit, push and run `bash tools/pack.sh`.
3. Create the release: `gh release create v<version> dist/PersonalLoot-<version>.zip`. The page on Thunderstore takes its pictures from that tag.
4. [Upload](https://thunderstore.io/c/riskofrain2/create/) the same zip to Thunderstore, as the team `bbauti`. The category **AI Generated** is mandatory. Its page only changes with a new version: later edits of the README are not shown there.
