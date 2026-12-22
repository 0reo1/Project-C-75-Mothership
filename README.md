# Project C-75 Mothership

**C-75 Mercator overhaul adding the ability to retrieve launched Hammerheads and re-arm multiple times without ever returning to base, allowing an already capable aircraft to control swathes of enemy territory with ease.**

A free, unofficial mod for [Nuclear Option](https://store.steampowered.com/app/2168680/Nuclear_Option/). You need your own copy of the game. See the [notice](#notice) below.

![Hammerheads coming home to the mothership at dusk: one on the arm with its wings folding, one under the clamp, more behind](docs/images/mothership.jpg)

The stock C-75 carries Q-4D Hammerhead drones, drops them, and never sees them again. With this mod it is a carrier. Six Hammerheads go out, fight, and come home to a moving aircraft. An arrestor arm reaches down, clamps on, and draws them in. A minute later they are refuelled, rearmed, and ready to go again.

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

### Five kinds of Hammerhead

![A strike lands](docs/images/strike.jpg)

| Class | Carries | Good for |
|---|---|---|
| A2A *(stock)* | 2 AAM-29, 2 IRM-S2 | Air superiority |
| A2G *(stock)* | 6 AGM-48 | Vehicles |
| **Gunfighter** | 2 self-aiming 25 mm cannon, 2 IRM-S2 | Dogfights |
| **Strike** | 2 PAB-250LR glide bombs, 2 AGM-48 | Ground strikes, armour, buildings |
| **Jammer** | 2 radar jammers, 2 AGM-48 | Blinding air defences, then hitting them |

### It wears your livery

![The same pods in desert camouflage](docs/images/livery.jpg)

The pods and pylons take on whatever livery the Mercator wears: stock, Steam Workshop, or one that hasn't been painted yet. Livery authors don't have to do anything.

![The mothership with six Hammerheads](docs/images/formation.jpg)

## Install

1. Install [BepInEx 5](https://github.com/BepInEx/BepInEx/releases) and Blueprinter (both are in the NOMM mod manager).
2. Download the zip from the [latest release](https://github.com/0reo1/Project-C-75-Mothership/releases/latest) and extract it into your `Nuclear Option` folder.
3. Start the game. In the C-75's loadout screen, pick drones under **Wingtip Stealth Pods** and **Inner Wing Stealth Pods**.

Made for game version 0.35. No other mods are needed. Delete the folder to remove it.

## Use it

- Launch as from the drop bays: choose the drone in the weapon list and fire. The pods go first.
- To get drones back, fly fairly straight: under 30° of bank, above 100 m, faster than 85 m/s (about 300 km/h). If you turn hard they back off and wait.
- Messages on screen tell you who is coming in and how many rearms are left.
- Settings are in `BepInEx/config/c75.mothership.cfg`: recovery on or off, and how many seconds a rearm takes.

## Good to know

- **Multiplayer:** everyone in the game needs the mod. It has been tested in single player only so far.
- A computer-flown C-75 with the dorsal radar can lose its nose when it is far from the camera. That is a bug in the game itself and happens without this mod too.

## For the curious

[How it all works, and how to build it](docs/DETAILS.md). Pictures were taken in the game; the formation was posed. The two-tone livery in them is [BDF MAC Two-Tone](https://steamcommunity.com/sharedfiles/filedetails/?id=3857932351) from the Steam Workshop.

## Notice

> This project is an unofficial community modification and is not affiliated with, sponsored by, or endorsed by Shockfront Studios Pty Ltd. Original Nuclear Option assets, vehicle designs, audio, and code are Copyright Shockfront Studios Pty Ltd 2026. All rights reserved. Nuclear Option, the Nuclear Option logo, Shockfront Studios, the Shockfront Studios logo, and all associated logos, illustrations, images, names, vehicles, aircraft, locations, weapons, characters, and the distinctive likeness thereof, are either ® or ™, and/or © Shockfront Studios Pty Ltd, variably registered around the world. Developed and published by Shockfront Studios Pty Ltd. All other trademarks, logos, and copyrights are property of their respective owners.

## Licence

The original work in this repository is under the [MIT licence](LICENSE). That does not cover anything that belongs to Shockfront Studios: the game, its code and assets, or parts of this mod derived from them. Those stay under the [game's EULA](https://store.steampowered.com/eula/2168680_eula_0), which among other things does not allow mods to be sold or put behind a paywall.
