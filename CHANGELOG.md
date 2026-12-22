# Changelog

Everything added, changed or fixed in C-75 Mothership, newest first. What is under *Unreleased* is finished, but not in a download yet.

The middle number of a version goes up when something new comes in, the last one when an update only fixes things. In multiplayer everyone needs the same version.

## [Unreleased]

## [1.1.1] - 2026-12-22

**Orders that are followed.** Hammerheads now do what you tell them, every time, and the orders wheel answers however you play.

### Changed

- An order counts until you give the next one, over everything else: what a drone was doing, threats on its way, being out of missiles or low on fuel. Only with its last 6 % of fuel does it come home by itself. You are told when one runs out of weapons.
- **Come home:** if you fly too low, too slow or too steeply to take drones aboard, they wait beside you, and the list on the screen says what is missing. They no longer divert to an air base.
- **Escort me** and **Hold here:** they come to their place first, and leave it only for enemies that come close. Before, they flew off after anything within 20 km.
- **Hunt freely:** when there is nothing to hunt they stay out and fly ahead of you, instead of coming home. Out of weapons, they come home to be rearmed.
- **Attack my target:** they go straight for what you selected, and for nothing else. When it is gone they go back to what you had told them before; without an earlier order they come back beside you and hold their fire until the next one. A drone that can't do anything to the target says so at once, and why.
- The wheel works in every view, also from outside and over the map. There a gamepad's D-Pad Left opens it directly.
- Tap instead of hold: tapped, the wheel stays open. Tap again to give the order, or push the stick there and let go.
- After choosing who an order is for, the wheel stays open for the order itself.

### Fixed

- Drones told to attack your target also fired at whatever else stood within a kilometre of it.
- Drones told to attack a flying aircraft with weapons made for ground targets said yes, and then did nothing.
- Drones called home while you flew below 60 m or slowly went to an air base and never came back.
- Drones out of weapons ignored *Escort me* and *Hold here*.
- The wheel gave no order when the stick was let go before the button, or was not brought back to the middle first.
- With the game's radial menu set to buttons or a hat, the orders wheel started at the wrong place.
- Choosing a drone could reach another one if a drone was launched or came home in between.
- The word *Hammerheads* was broken in two in the middle of the game's radial menu.

## [1.1.0] - 2026-12-22

**The Command & Control update.** Your Hammerheads take orders, two new classes join them, and the mod installs without any other mod.

### Added

- **Orders wheel:** attack my target, escort me, hold here, come home, hunt freely. For all drones, one class or a single one. On a gamepad hold D-Pad Left and rest on *Hammerheads*; on the keyboard hold C.
- **A list on the screen:** what each drone is doing, its ammunition, fuel and distance, and the reloads left aboard.
- **Guardian,** a new class: flies beside you and shoots down incoming missiles with two laser turrets. Also carries two IRM-S2.
- **Radar Hunter,** a new class: two ARAD-58 for radars and SAM sites, two AGM-48.
- **ARAD-58,** a new weapon: a shorter ARAD-116 that fits into the drone's bay.
- Launch a drone with a target selected and it goes for that target first.
- Drones pull up before they fly into the ground.
- The main menu shows the mod's version under the game's. If the mod can't work with your version of the game, a message says so.
- It runs on dedicated servers.
- A download with everything in it, the mod loader BepInEx too.
- Settings: `WheelKey`, `HuntRadius`, `ShowStatus`, `GroundGuard`.

### Changed

- Blueprinter is no longer needed. If you have it for other mods, keep it: they work together.
- Drones that hunt freely stay within 40 km of you. `HuntRadius` changes that; 0 is as before.
- With the mod on, the game only lists and joins games that have the same version of it.

### Fixed

- Mid-air recovery works for players who join a game, not only for the host. Their drones used to hang under the arm and were never caught.
- Without Blueprinter the mod didn't start, and never said why.
- It never loaded on a dedicated server.

## [1.0.0] - 2026-12-22

**First public release (beta).** The C-75 Mercator becomes a drone carrier.

### Added

- **Four stealth pods** under the outer wings, two on each side, each hiding a Hammerhead with its wings folded. With the radar and the nose laser fitted, the Mercator carries six drones instead of two.
- **Mid-air recovery:** drones that are out of weapons, fuel or targets fly back by themselves. An arrestor arm clamps on, their wings fold, and they are hoisted in. Up to five at once.
- **Rearming aboard:** sixty seconds later a drone is ready again. Each drop bay has supplies for two rearms, each pod for one; a base restocks them.
- A pod that has used its supplies breaks away with its next launch, and takes its weight and drag with it.
- **Gunfighter,** a new class: two self-aiming 25 mm cannon, two IRM-S2.
- **Strike,** a new class: two PAB-250LR glide bombs, two AGM-48.
- **Jammer,** a new class: two radar jammers, two AGM-48.
- Pods and pylons wear the Mercator's livery: stock, Steam Workshop, any.
- Drones steer clear of the Mercator after launch.
- Settings: `Enabled` (recovery), `ReloadSeconds`.

[Unreleased]: https://github.com/0reo1/Project-C-75-Mothership/compare/v1.1.1...main
[1.1.1]: https://github.com/0reo1/Project-C-75-Mothership/compare/v1.1.0...v1.1.1
[1.1.0]: https://github.com/0reo1/Project-C-75-Mothership/compare/v1.0.0...v1.1.0
[1.0.0]: https://github.com/0reo1/Project-C-75-Mothership/releases/tag/v1.0.0
