# PersonalLoot

A mod for Risk of Rain 2, available on [Thunderstore](https://thunderstore.io/c/riskofrain2/p/bbauti/PersonalLoot/). [Léelo en español](README.es.md).

Every time an item drops in multiplayer, **each player gets their own, different one**. You only see and pick up yours. Playing solo changes nothing.

![The same five drops on two screens, with different items on each](docs/images/drops.jpg)

> **AI disclosure:** the vast majority of this mod, including its code and this page, was made using AI. The pictures are real screenshots of the game.

Everyone in the lobby needs the mod, in the same version. The host's settings apply to all.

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

With Starstorm 2 installed, it takes the place of its Simple Magnet.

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
| Magnet | On | Radius, cooldown, speed, stop distance, what it pulls and whether it replaces the one from Starstorm 2. |

**Personal by default:** small (also when they turn out to be a mimic), large, cloaked, legendary, category and adaptive chests, Shrines of Chance, multishops, lunar pods, void cradles and potentials, scavenger bags, Sacrifice and bosses.

**Off by default:** equipment barrels and multishops, lockboxes, shipping request deliveries, Concept Reliquaries, chests from other mods, and the wave rewards of Void Fields and the Simulacrum.

**Always as in the base game:** 3D printers, cauldrons, scrappers, temporary item distributors, the bazaar, items dropped by players and rewards from special DLC events.

## Compatibility

- **Quality:** its chests count as the normal ones, and everybody gets the same quality tier.
- **Chests from other mods:** add their name to `Extra chests`. With `Debug log` on, the log shows the name of every chest that is opened.
- **ShareSuite:** turn off its item sharing, `OverridePlayerScaling` and `SacrificeFixEnabled`: the last two also reduce the loot. With its shared money, every `EachPays` purchase comes out of the common fund.
- **Starstorm 2:** its Simple Magnet doesn't drop while ours can, because it also pulls the items of the other players. To have both, turn off `Replace Starstorm 2 magnet`. Nothing else in Starstorm 2 changes.
- **Other instanced or shared loot mods:** use only one.
- **Also tested with:** ProperSave, DropInMultiplayer, TooManyFriends, BiggerBazaar, Sacrifice Tweaks, MoreSacrificeInteractables, QoLChests and LookingGlass.

## Known limits

- On adaptive chests, Shrines of Chance and scavenger bags, `EachPays` works like `OnePays`.
- It was tested on one PC with two to four players, on every stage, in Eclipse and the Simulacrum, with simulated lag, leaving and coming back. It has not been tested over the internet or with more than four players. If something breaks, please [open an issue](https://github.com/bbauti/PersonalLoot/issues) with your `LogOutput.log`.

## For developers

[How it works](docs/DESIGN.md) explains how items are split, sent only to their owner and kept fast. [Development](docs/DEVELOPMENT.md) covers building, testing and publishing.

## Credits

The magnet is inspired by the one in Starstorm 2, and sending items only to their owner by ArtifactOfParallel. InstancedLoot showed which sources to cover. [How it works](docs/DESIGN.md) lists every mod that was studied.

## License

[MIT](LICENSE). It covers this mod, not the game's own art that appears in the pictures.
