**The Command & Control update.** Your Hammerheads take orders, two new classes join them, and the mod now installs without any other mod.

## Which file do I need?

- **New to mods:** `C-75-Mothership.zip`. It has everything in it. Drag all of it into the game's folder, next to `NuclearOption.exe`.
- **Using NOMM, or BepInEx 5 is already there:** `MercatorStealthPods.dll`. In NOMM, add it with *Add From Files*. By hand, put it into `BepInEx/plugins`.

The first time, the game may show a notice about mods with some files marked in red. Close it and don't delete those files: they load the mod.

The main menu then says **C-75 Mothership 1.1.0**, right under the game's version. If it doesn't, the mod isn't loaded: see [Install](https://github.com/0reo1/Project-C-75-Mothership#install). "Source code" below is not the mod.

## What's new

- **Orders:** attack my target, escort me, hold here, come home, hunt freely. For all drones, one class or a single one. On a gamepad hold D-Pad Left and rest on *Hammerheads*; on the keyboard hold **C**.
- **A list on the screen:** what each drone is doing, its ammunition, fuel and distance, and your reloads.
- **Guardian:** flies beside you and burns incoming missiles with two laser turrets. Also carries two IRM-S2 for fighters.
- **Radar Hunter:** two new ARAD-58 anti-radiation missiles for radars and SAM sites, and two AGM-48.
- Launch a drone with a target selected and it goes for that target first.
- Drones pull up before they fly into the ground.
- Drones that hunt freely stay within 40 km of you. You can change that in the settings.

## It loads now

Version 1.0.0 didn't start without the mod Blueprinter, and never said why.

- **Blueprinter is no longer needed.** If you have it for other mods, keep it: they work together.
- The zip brings the mod loader BepInEx along, so it is the only download you need.
- The main menu shows that the mod is there. If it can't work with your version of the game, a message says so.
- It also loads on dedicated servers. 1.0.0 never did.

## Multiplayer

- Mid-air recovery now works for players who join a game, not only for the host. In 1.0.0 their drones hung under the arm and were never caught.
- Everyone in the game needs the mod, in the same version. With it on, the game only lists and joins games that have it too, so turn it off for normal servers.
- Tested with a host or a dedicated server and one guest, all on the same PC. Not yet over the internet.

Updating from 1.0.0: the same steps, over the old files. Made for game version 0.35.

An unofficial community mod, not affiliated with or endorsed by Shockfront Studios. Full notice in the [README](https://github.com/0reo1/Project-C-75-Mothership#notice). The zip contains [BepInEx 5.4.23.6](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6), unchanged; its licences are in `BepInEx/LICENSES.txt`.
