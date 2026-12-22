# Project C-75 Mothership

**C-75 Mercator overhaul adding the ability to retrieve launched Hammerheads and re-arm multiple times without ever returning to base, allowing an already capable aircraft to control swathes of enemy territory with ease.**

A free, unofficial mod for [Nuclear Option](https://store.steampowered.com/app/2168680/Nuclear_Option/). You need your own copy of the game. See the [notice](#notice) below.

![Hammerheads coming home to the mothership at dusk: one on the arm with its wings folding, one under the clamp, more behind](docs/images/mothership.jpg)

The stock C-75 carries Q-4D Hammerhead drones, drops them, and never sees them again. With this mod it is a carrier. Six Hammerheads go out, fight, and come home to a moving aircraft. An arrestor arm reaches down, clamps on, and draws them in. A minute later they are refuelled, rearmed, and ready to go again.

## Install

**New to mods?** This download has everything in it, the mod loader too:

1. Download **[C-75-Mothership.zip](https://github.com/0reo1/Project-C-75-Mothership/releases/latest/download/C-75-Mothership.zip)**.
2. In Steam, right-click Nuclear Option, then **Manage**, then **Browse local files**. The game's folder opens.
3. Open the zip and drag everything in it into that folder, right next to `NuclearOption.exe`. If Windows asks for permission, allow it.
4. Start the game.

The first time, the game may show a notice called *Engine and Systems Update - Impact on Modding*, with some files marked in red. Close it, and **don't delete those files**: they are what loads the mod.

**Using the [NOMM](https://github.com/Combat787/NOMM/releases/latest) mod manager?** Download **[MercatorStealthPods.dll](https://github.com/0reo1/Project-C-75-Mothership/releases/latest/download/MercatorStealthPods.dll)** and add it with **Add From Files**. Take the DLL, not the zip: NOMM doesn't unpack zips.

**Did it work?** The main menu says so, right under the game's version:

![The main menu with the line C-75 Mothership 1.1.0 under the game's version](docs/images/main_menu.jpg)

Now choose the **C-75 Mercator**. In its loadout screen, pick drones under **Wingtip Stealth Pods** and **Inner Wing Stealth Pods**.

Only a few airbases have the C-75. A quick way to try it is the single-player mission *Free Flight - Heartland*: there it is at **North Boscali Airbase** (Boscali) and **Agrapol Airbase** (Primeva).

**No such line on the main menu?** Then the mod isn't loaded:

- `winhttp.dll` and the `BepInEx` folder have to be in the same folder as `NuclearOption.exe`, not in a folder of their own inside it. If you deleted them because of the game's notice, put them back.
- In NOMM's list its name has to end in `.dll`. If it ends in `.zip`, remove it and add the DLL.
- On Linux and the Steam Deck, set this in the game's launch options in Steam: `WINEDLLOVERRIDES="winhttp=n,b" %command%`
- Still nothing? [Open an issue](https://github.com/0reo1/Project-C-75-Mothership/issues) and attach the file `BepInEx/LogOutput.log` from the game's folder. If there is no such file, say that.

Made for game version 0.35. It needs no other mods, not even Blueprinter, and works alongside them. To remove it, delete it from `BepInEx/plugins`.

**What's new?** Every addition, change and fix, version by version, is in the [changelog](CHANGELOG.md).

## What it does

### Four stealth pods

![Pods under the wing](docs/images/pods.jpg)

Two pods under each wing, each hiding a whole Hammerhead with its wings folded. With the radar and the nose laser fitted, the Mercator carries **six drones instead of two**. The pods open, drop the drone clear, and close again. A pod that has used its supplies breaks away and falls apart, and takes its weight and drag with it.

| | |
|---|---|
| ![A Hammerhead drops out of its pod](docs/images/launch.jpg) | ![An empty pod breaks away](docs/images/break_away.jpg) |

### Mid-air recovery

| | |
|---|---|
| ![A Hammerhead comes in below the open pod](docs/images/approach.jpg) | ![The clamp closes](docs/images/clamp.jpg) |
| ![Caught, swinging on the arm](docs/images/caught.jpg) | ![Folding its wings on the way in](docs/images/folding.jpg) |

When a Hammerhead is out of weapons, low on fuel or out of targets, it flies back to its mothership by itself:

1. It joins up behind the Mercator and slides in under its own pod or bay.
2. The arm comes down. Two doors open on the drone's back and a mast swings up.
3. The clamp shuts on the mast. The drone swings on the arm, folds its wings, and is hoisted in.
4. Sixty seconds later it is back in your weapon list with full tanks and full magazines.

**Up to five can come in at once**: one into each of the four pods, and one into the drop bays.

![Hammerheads coming home, several at a time](docs/images/all_at_once.jpg)

It works in level flight, slow, fast, low over the ground and in a steady turn. In testing, all six drones were back aboard about two minutes after the first one turned for home.

### Supplies are limited

| | Rearms aboard |
|---|---|
| Each drop bay | 2 |
| Each wing pod | 1, then it breaks away with the next launch |

That is up to **eight rearms and fourteen sorties** before the Mercator has to land and restock.

### Tell them what to do

| | |
|---|---|
| ![The orders wheel](docs/images/orders.jpg) | ![The list of your drones on the screen](docs/images/list.jpg) |

Open the orders wheel and pick one:

| | Order | What they do |
|---|---|---|
| 1 | **Attack my target** | Go for the targets you have selected, and nothing else, then come back to you or to what you told them before |
| 2 | **Escort me** | Fly beside you, and take on only what comes close |
| 3 | **Hold here** | Circle where you are now, and guard that place |
| 4 | **Come home** | Break off and come back aboard; if you can't take them yet, they wait beside you |
| 5 | **Hunt freely** | Find their own targets, up to 40 km from you |
| 6 | **Choose drones** | Who the next order is for: all of them, one class, or a single drone |

An order counts, whatever they are doing. A drone that can't follow one says so at once, and why.

A list on the screen shows what each drone is doing, its ammunition, fuel and distance, and how many reloads you have left. Launch a drone with a target selected and it goes for that target first.

![Hammerheads in formation beside the mothership](docs/images/escort.jpg)

### Guardians

| | |
|---|---|
| ![A Guardian with its laser turrets out](docs/images/guardian.jpg) | ![A Guardian burns an incoming missile](docs/images/laser.jpg) |

Guardians stay beside you and shoot down missiles coming for you or your other drones. Each has two small laser turrets, copies of the Mercator's own nose laser, that fold out in the air. In testing, two Guardians stopped twelve missiles out of twelve, four of them at the same time. The lasers run on a battery: about four missiles in a row, then it has to charge.

### Seven kinds of Hammerhead

![A strike lands](docs/images/strike.jpg)

| Class | Carries | Good for |
|---|---|---|
| A2A *(stock)* | 2 AAM-29, 2 IRM-S2 | Air superiority |
| A2G *(stock)* | 6 AGM-48 | Vehicles |
| **Gunfighter** | 2 self-aiming 25 mm cannon, 2 IRM-S2 | Dogfights |
| **Strike** | 2 PAB-250LR glide bombs, 2 AGM-48 | Ground strikes, armour, buildings |
| **Jammer** | 2 radar jammers, 2 AGM-48 | Blinding air defences, then hitting them |
| **Guardian** | 2 laser turrets, 2 IRM-S2 | Protecting you from missiles and fighters |
| **Radar Hunter** | 2 ARAD-58, 2 AGM-48 | Radars and SAM sites |

The ARAD-58 is new: a shorter ARAD-116 that fits into the drone's bay.

![A Radar Hunter launches an ARAD-58](docs/images/radar_hunter.jpg)

### It wears your livery

![The same pods in desert camouflage](docs/images/livery.jpg)

The pods and pylons take on whatever livery the Mercator wears: stock, Steam Workshop, or one that hasn't been painted yet. Livery authors don't have to do anything.

![The mothership with six Hammerheads](docs/images/formation.jpg)

## Use it

- Launch as from the drop bays: choose the drone in the weapon list and fire. The pods go first.
- **Orders, gamepad:** hold D-Pad Left for the game's radial menu and rest on **Hammerheads** for a moment: the orders wheel opens. Push the stick to an order and let go of the D-Pad.
- **Orders, keyboard:** hold **C**, point with the mouse or press 1 to 6, and let go.
- You can also tap: then the wheel stays open. Tap again to give the order, or push the stick to it and let go.
- The wheel works in every view, also over the map. In the outside views D-Pad Left opens it directly.
- To get drones back, fly fairly straight: under 30° of bank, above 100 m, faster than 85 m/s (about 300 km/h). If you turn hard they back off and wait.
- Messages on screen tell you who is coming in and how many rearms are left.
- Settings are in `BepInEx/config/c75.mothership.cfg`: recovery on or off, how many seconds a rearm takes, the key for the wheel, how far drones hunt, the list on the screen.

## Good to know

- **Multiplayer:** everyone in the game needs the mod, in the same version. With it on, the game only lists and joins games that have it too, so turn it off for normal servers. Tested with two players on one PC: a guest who flies the Mercator can launch, give orders, is protected by Guardians and gets the drones back. Not yet tested over the internet or on a full server.
- **Dedicated servers** can run it: BepInEx 5 and the DLL, as above.
- A computer-flown C-75 with the dorsal radar can lose its nose when it is far from the camera. That is a bug in the game itself and happens without this mod too.

## For the curious

[How it all works, and how to build it](docs/DETAILS.md). Pictures were taken in the game; the one of all six close around the Mercator was posed. The two-tone livery in them is [BDF MAC Two-Tone](https://steamcommunity.com/sharedfiles/filedetails/?id=3857932351) from the Steam Workshop.

## Notice

> This project is an unofficial community modification and is not affiliated with, sponsored by, or endorsed by Shockfront Studios Pty Ltd. Original Nuclear Option assets, vehicle designs, audio, and code are Copyright Shockfront Studios Pty Ltd 2026. All rights reserved. Nuclear Option, the Nuclear Option logo, Shockfront Studios, the Shockfront Studios logo, and all associated logos, illustrations, images, names, vehicles, aircraft, locations, weapons, characters, and the distinctive likeness thereof, are either ® or ™, and/or © Shockfront Studios Pty Ltd, variably registered around the world. Developed and published by Shockfront Studios Pty Ltd. All other trademarks, logos, and copyrights are property of their respective owners.

## Licence

The original work in this repository is under the [MIT licence](LICENSE). That does not cover anything that belongs to Shockfront Studios: the game, its code and assets, or parts of this mod derived from them. Those stay under the [game's EULA](https://store.steampowered.com/eula/2168680_eula_0), which among other things does not allow mods to be sold or put behind a paywall.
