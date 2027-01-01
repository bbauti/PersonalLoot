# PersonalLoot

A mod for Risk of Rain 2. [Léelo en español](README.es.md).

Every time an item drops in multiplayer, **each player gets their own, different one**. You only see and pick up yours. Playing solo changes nothing.

![The same five drops on two screens, with different items on each](docs/images/drops.jpg)

> **AI disclosure:** the vast majority of this mod, including its code and this page, was made using AI. The pictures are real screenshots of the game.

## Install

Use a mod manager, such as Gale or r2modman. To install a zip from [Releases](https://github.com/bbauti/PersonalLoot/releases), choose **Import → ...local mod** in Gale, or **Settings → Import local mod** in r2modman. Everyone in the lobby needs the mod, in the same version. The host's settings apply to all.

It needs BepInExPack, HookGenPatcher, R2API_Items and R2API_Language. Risk_Of_Options adds the menu inside the game: without it, the mod works the same and is configured with its file.

## What it does

- **One player opens, everybody gets an item.** Same rarity, different items whenever possible.
- **Works with the Artifact of Sacrifice**, Command, bosses, Shrines of Chance, multishops, lunar pods, void cradles and potentials.
- **About as much loot as playing solo.** The chests and Sacrifice drops that the game adds for extra players are removed. Turn them back on with a slider.
- **Fair to everybody.** Dead players get nothing, as in the base game. If someone disconnects, the items they left are up for grabs.

![The same chest on two screens, with a different item on each](docs/images/chest.jpg)

### Multishops stay open for the others

Each player buys once, with their own money. It closes only for the one who bought.

![A multishop closed for the player who bought and open for the other one](docs/images/shop.jpg)

### Personal Magnet

A new equipment that pulls your items from up to 150 m away, along with command cubes and potentials. It never touches the items of other players.

![Items flying towards the player](docs/images/magnet.gif)

![The magnet as equipment, while playing](docs/images/magnet-hud.jpg)

## Settings

Everything can be changed in game, under **Settings → Mod Options → PersonalLoot**, or in `BepInEx/config/bbauti.PersonalLoot.cfg`.

![The settings of each kind of chest](docs/images/settings.png)

| Setting | Default | What it does |
| --- | --- | --- |
| Opening | OnePays | `OnePays`: one opens, everybody gets an item. `EachPays`: each player opens and pays for their own. |
| Rarity | Same | `Same`, `Independent` (each player rolls their own) or `SameItem`. |
| Dead players | GetNothing | They can also get their items straight to their inventory, or have them wait on the ground in case they are revived. |
| Multiplayer chests | 0 % | How many of the chests added for extra players to keep. 100 % is the base game. |
| Multiplayer Sacrifice drops | 0 % | The same, for Sacrifice. |
| One boss reward each | On | Off: every boss drop gives an item to each player. |
| Sources | See below | `Default`, `Vanilla`, `OnePays` or `EachPays` for each kind of chest. |
| Magnet | On | Radius, cooldown, speed, stop distance and what it pulls. |

**Personal by default:** small (also when they turn out to be a mimic), large, cloaked, legendary, category and adaptive chests, Shrines of Chance, multishops, lunar pods, void cradles and potentials, scavenger bags, Sacrifice and bosses.

**Off by default:** equipment barrels and multishops, lockboxes, shipping request deliveries, Concept Reliquaries, chests from other mods, and the wave rewards of Void Fields and the Simulacrum.

**Always as in the base game:** 3D printers, cauldrons, scrappers, temporary item distributors, the bazaar, items dropped by players and rewards from special DLC events.

## Compatibility

- **Quality:** its chests count as the normal ones, and everybody gets the same quality tier.
- **Chests from other mods:** add their name to `Extra chests`. With `Debug log` on, the log shows the name of every chest that is opened.
- **ShareSuite:** turn off its item sharing, `OverridePlayerScaling` and `SacrificeFixEnabled`: the last two also reduce the loot. With its shared money, every `EachPays` purchase comes out of the common fund.
- **Other instanced or shared loot mods:** use only one.
- **Also tested with:** ProperSave, DropInMultiplayer, TooManyFriends, BiggerBazaar, Sacrifice Tweaks, MoreSacrificeInteractables, QoLChests and LookingGlass.

## Known limits

- On adaptive chests, Shrines of Chance and scavenger bags, `EachPays` works like `OnePays`.
- This is the first version. It was tested on one PC with two to four players, on every stage, in Eclipse and the Simulacrum, with simulated lag, leaving and coming back. It has not been tested over the internet or with more than four players. If something breaks, please [open an issue](https://github.com/bbauti/PersonalLoot/issues) with your `LogOutput.log`.

## For developers

[How it works](docs/DESIGN.md) explains how items are split, sent only to their owner and kept fast. [Development](docs/DEVELOPMENT.md) covers building, testing and publishing.

## Credits

The magnet is inspired by the one in Starstorm 2, and sending items only to their owner by ArtifactOfParallel. InstancedLoot showed which sources to cover. [How it works](docs/DESIGN.md) lists every mod that was studied.

## License

[MIT](LICENSE). It covers this mod, not the game's own art that appears in the pictures.
