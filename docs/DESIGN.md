# How it works

## The rules

Each of these is the default of a setting.

1. One player opens and pays, and an item comes out for each player.
2. Same rarity, different items.
3. Each player gets about as much as playing solo.
4. A dead player gets nothing, as in a normal multiplayer run.
5. Each player buys once from a multishop, with their own money. A purchase doesn't close it for the others.

A source of loot is opened, or dies, only once. Instead of one item there is one per player, rolled separately. Each player sees and can pick up only their own.

## The path of an item

1. **Mark the source.** When an enabled chest opens, an enemy dies with Sacrifice and so on, the source is stored in the droplet (`PickupDropletController`). Anything without a mark stays as in the base game. See [Sources.cs](../src/Sources.cs) and [DropContext.cs](../src/DropContext.cs).
2. **Split on landing.** One droplet flies for everybody. `CreatePickup` and `CreateCommandCube`, which create the item when it lands, run once per player, each time with their own result and owner. See [Drops.cs](../src/Drops.cs).
3. **Roll on the host.** A separate `Xoroshiro128Plus`, seeded with the run's seed and the stage, so the game's own rolls don't change and clients don't need to know the seed. It uses the table of the source itself: damage chests still give damage items, and mods that change the tables are respected. The other fields of `UniquePickup` (temporary, rented, upgrade) are kept. See [LootRoll.cs](../src/LootRoll.cs).
4. **Send it only to its owner.** A `NetworkBehaviour` on the item prefabs implements `OnCheckObserver` and `OnRebuildObservers`, so the other clients never receive the item. It is added to the prefabs on every machine, to keep the same network layout, and reads the owner before `NetworkServer.Spawn`. See [LootOwner.cs](../src/LootOwner.cs).
5. **Hide it on the host.** The host has everybody's items. It switches off the renderers, lights and highlight of those of others once, when their model is created.
6. **Check on the host.** `OnTriggerStay` and `GetInteractability` compare the stored owner.

With `EachPays`, and always in multishops, each purchase closes the object only for the buyer. See [EachPays.cs](../src/EachPays.cs) and [PersonalUse.cs](../src/PersonalUse.cs).

## Cases worth knowing

- **Command cubes and void potentials:** one per player. The chosen item keeps the owner and isn't split again.
- **Printers, cauldrons, scrappers, items dropped by players, artifact keys:** always as in the base game.
- **The Recycler and other abilities that aim at items:** on the host they ignore the items of others. Pings too.
- **Equipment swap:** the old one stays in the same object, which keeps its owner.
- **Disconnecting:** what the player left becomes everybody's. If they come back, they see it again.
- **Dead players with their items sent to the inventory:** Longstanding Solitude, extra lives and equipment wait on the ground. Without a body, the first one breaks the game on every later stage. With an extra life, the game stops treating the player as dead.
- **Artifact of Delusion:** each player is asked about the item they picked up. Those who took none can't answer.
- **What Drifter or the Cursed Book make out of a personal item** belongs to the same player.
- **Joining halfway through a stage:** the player takes part from the next drop.
- **Magnet next to a cliff or on a slope:** the item goes all the way to the player instead of staying in the circle.
- **Several items in the same place** don't push each other.
- **Quality:** its chests count as the normal ones and keep the quality tier.

## The magnet

The behaviour of reference is that of Starstorm 2 0.6.51: 20 s of cooldown, and a 3 s pull at 75 m/s that leaves the items in a circle of 8 m, from the whole map and without command cubes.

Starstorm 2 is GPLv3. This magnet was written from the behaviour, without copying code, model, icon or sound. It differs in that:

- the radius is real and can be configured;
- it only pulls the items of its user and those without an owner;
- it includes command cubes and void potentials;
- it searches once, when activated, and only moves items while it pulls.

With Starstorm 2 installed, its magnet stops dropping while this one can. It pulls every item that each machine has, in a circle divided by how many there are: the host has everybody's and the clients only their own, so the same item would end up in different places. It is taken out of the run on the host, and the lobby's list of rules, which has to be the same on every machine, doesn't change.

## Performance

- **Clients** have as many items as in the base game. No `Update` and no periodic messages.
- **The host** has one item per player for each drop. Nothing runs every frame, and the frequent hooks use no `GetComponent`, LINQ or new memory.

Median frame time of the host with a large mod pack, both copies of the game on one PC and the items piled up within 12 m:

| On the ground | Time |
| --- | --- |
| Nothing | 5.6 ms |
| 200 for each player (400 in total) | 13.6 ms |
| 200 shared, with the mod | 18.3 ms |
| 200 shared, without the mod's hooks | 17.6 ms |

## Learned about the game

- Items on the ground don't synchronise their position: every machine simulates its own. That is why the magnet repeats the trip on all of them.
- Items in the same place push each other. Personal ones are on the Debris layer, which doesn't collide with itself.
- `OnTriggerStay` between neighbouring items was the most expensive part: some 14,000 calls per physics step with 200 items together.
- The position of a character is decided by the machine of its player, not by the host.

## Mods studied

| Mod | How it works | What it was useful for |
| --- | --- | --- |
| InstancedLoot (KubeRoot, MIT) | A shared item with a list of players | Which sources exist and how to scale the amount |
| InstancedLoot_continuation 2.0 | One chest per player | An alternative to splitting the items |
| Equilibrium 2.1.2 | Copies the chest for each player and hides it per camera | Another way to hide things on the host |
| ArtifactOfParallel 1.0.1 (MIT) | Network observers: the items of others are never sent | The network technique |
| ShareItemsWithMoreFun 0.2.3 | A chest that each player opens, with three choices | Corner cases: drones, Captain, missions |
| ItemShare 1.7.1 | The same item for everybody | What to do with dead players |
| InstanceBasedLoot, CatchupLoot (MIT) | Local command cubes on each client | Only works with Command |
| PerClientSync 1.0.0 | Different values for each client | Another way for shops to look different to each player |
