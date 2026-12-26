# Project C-75 Mothership

**C-75 Mercator overhaul adding the ability to retrieve launched Hammerheads and re-arm multiple times without ever returning to base, allowing an already capable aircraft to control swathes of enemy territory with ease.**

A free, unofficial mod for [Nuclear Option](https://store.steampowered.com/app/2168680/Nuclear_Option/). You need your own copy of the game. See the [notice](#notice) below.

[![Watch the trailer on YouTube](docs/images/trailer.jpg)](https://youtu.be/KKpe-YxM384)

The stock C-75 carries Q-4D Hammerhead drones, drops them, and never sees them again. With this mod it is a carrier. Six Hammerheads go out, fight, and come home to a moving aircraft. An arrestor arm reaches down, clamps on, and draws them in. A minute later they are refuelled, rearmed, and ready to go again.

![Hammerheads coming home to the mothership at sunset: the pods are open and the arms are down](docs/images/mothership.jpg)

## Install

**New to mods?** This download has everything in it, the mod loader too:

1. Download **[C-75-Mothership.zip](https://github.com/0reo1/Project-C-75-Mothership/releases/latest/download/C-75-Mothership.zip)**.
2. In Steam, right-click Nuclear Option, then **Manage**, then **Browse local files**. The game's folder opens.
3. Open the zip and drag everything in it into that folder, right next to `NuclearOption.exe`. If Windows asks for permission, allow it.
4. Start the game.

The first time, the game may show a notice called *Engine and Systems Update - Impact on Modding*, with some files marked in red. Close it, and **don't delete those files**: they are what loads the mod.

**Using the [NOMM](https://github.com/Combat787/NOMM/releases/latest) mod manager?** Find **C-75 Mothership** in its list of mods and install it there. By hand it works too: download **[MercatorStealthPods.dll](https://github.com/0reo1/Project-C-75-Mothership/releases/latest/download/MercatorStealthPods.dll)** and add it with **Add From Files**. Take the DLL, not the zip: NOMM doesn't unpack zips.

**Updating from an older version?** The same steps, over the old files. Your settings stay. In multiplayer, everyone in the game needs the same version.

**Did it work?** The main menu says so, right under the game's version:

![The main menu with the line C-75 Mothership 1.2.0 under the game's version](docs/images/main_menu.jpg)

Now choose the **C-75 Mercator**. In its loadout screen, pick drones under **Wingtip Stealth Pods** and **Inner Wing Stealth Pods**.

**The quickest way to try it:** in the game's single-player missions, choose **C-75 Mothership**. It comes with the mod: you start in the air with a full Mercator, and there is something to do for every drone aboard.

Elsewhere only a few airbases have the C-75. In *Free Flight - Heartland* it is at **North Boscali Airbase** (Boscali) and **Agrapol Airbase** (Primeva).

**No such line on the main menu?** Then the mod isn't loaded:

- `winhttp.dll` and the `BepInEx` folder have to be in the same folder as `NuclearOption.exe`, not in a folder of their own inside it. If you deleted them because of the game's notice, put them back.
- If you added it to NOMM by hand, its name there has to end in `.dll`. If it ends in `.zip`, remove it and add the DLL.
- On Linux and the Steam Deck, set this in the game's launch options in Steam: `WINEDLLOVERRIDES="winhttp=n,b" %command%`
- Still nothing? [Open an issue](https://github.com/0reo1/Project-C-75-Mothership/issues) and attach the file `BepInEx/LogOutput.log` from the game's folder. If there is no such file, say that.

Made for game version 0.35. It needs no other mods, not even Blueprinter, and works alongside them. To remove it, delete `MercatorStealthPods` (the folder, or the DLL if you put it there yourself) from `BepInEx/plugins`.

**What's new?** Every addition, change and fix, version by version, is in the [changelog](CHANGELOG.md).

## What it does

### Four stealth pods

![Pods under the wing](docs/images/pods.jpg)

Two pods under each wing, each hiding a whole Hammerhead with its wings folded. With the radar and the nose laser fitted, the Mercator carries **six drones instead of two**. The pods open, drop the drone clear, and close again. A pod that has used its supplies breaks away and falls apart, and takes its weight and drag with it.

| | |
|---|---|
| ![A Hammerhead has dropped out of its pod](docs/images/drop.jpg) | ![An empty pod breaks away](docs/images/break_away.jpg) |

### Mid-air recovery

![The clamp comes down and shuts on the drone's mast; it folds its wings and is hoisted into the pod](docs/images/recovery.webp)

When a Hammerhead is out of weapons, low on fuel or out of targets, it flies back to its mothership by itself:

1. It joins up behind the Mercator and slides in under its own pod or bay.
2. The arm comes down. Two doors open on the drone's back and a mast swings up.
3. The clamp shuts on the mast. The drone swings on the arm, folds its wings, and is hoisted in.
4. Sixty seconds later it is back in your weapon list with full tanks and full magazines.

**Up to five can come in at once**: one into each of the four pods, and one into the drop bays.

| | |
|---|---|
| ![Hammerheads come in below the open pods](docs/images/approach.jpg) | ![The clamp is about to close on the mast](docs/images/clamp.jpg) |
| ![Two caught at once, hanging on their arms](docs/images/caught.jpg) | ![Folding their wings on the way in](docs/images/folding.jpg) |

![Hammerheads coming home, several at a time](docs/images/all_at_once.jpg)

It works in level flight, slow, fast, low over the ground and in a steady turn. In testing, all six drones were back aboard about two minutes after the first one turned for home.

### Supplies are limited

| | Rearms aboard |
|---|---|
| Each drop bay | 2 |
| Each wing pod | 1, then it breaks away with the next launch |

With six Hammerheads that is **eight rearms and fourteen sorties** before the Mercator has to land and restock.

### Send them out again as something else

| | |
|---|---|
| ![The wheel with the classes](docs/images/classes.jpg) | ![The list with drones being rearmed as something else](docs/images/rearming.jpg) |

The fight has changed? Tell a drone what to be next time while it comes home, or while it is being rearmed: it leaves as a Gunfighter, and a minute after it is back it goes out again as a Ship Killer. That uses up one rearm like any other, and costs or gives back the difference in price.

### Tell them what to do

| | |
|---|---|
| ![The orders wheel](docs/images/orders.jpg) | ![The list of your drones on the screen](docs/images/list.jpg) |

Open the orders wheel and pick one:

| | Order | What they do |
|---|---|---|
| 1 | **Attack my target** | Go for the targets you have selected, and nothing else, then come back to you or to what you told them before |
| 2 | **Escort me** | Fly beside you, and take on only what comes close (Interceptors: aircraft up to 45 km away) |
| 3 | **Hold here** | Circle where you are now, and guard that place |
| 4 | **Come home** | Break off and come back aboard; if you can't take them yet, they wait beside you. **Stay on it for a second to choose their next class** |
| 5 | **Hunt freely** | Find their own targets, up to 40 km from you |
| 6 | **Choose drones** | Who the next order is for: all of them, one class, or a single drone |
| 7 | **Launch all** | Every drone that stands ready goes, one every three seconds: at the targets you have selected, if there are any |

An order counts, whatever they are doing. A drone that can't follow one says so at once, and why. Drones told to escort you or to hold stay there until you call them, also without weapons; only with the last of their fuel do they come home by themselves. Told to all of them, *Attack my target* leaves Guardians and Decoys where they are: choose them first if you want to send them, too.

**Non-stop:** rest on an order for a moment longer, and it doesn't end when they are out of weapons. They come home, are rearmed, and go out again with the same order, wave after wave, until you say otherwise. A drone that has nothing left when you tell it is rearmed first, and goes then.

**On the map:** your drones are on it with number and class. Click one, or several, and the next order is for those. With the wheel open over the map, *Hold here* and *Hunt freely* are for the place under the cursor: send them there without flying there yourself.

![The orders wheel over the open map says Hunt there; a circle shows where](docs/images/map.jpg)

A list on the screen shows what each drone is doing, its ammunition, fuel and distance, and how many reloads you have left. Launch a drone with a target selected and it goes for that target first. What your drones destroy counts for you: points, money and rank.

![Hammerheads in formation beside the mothership](docs/images/escort.jpg)

### Guardians

| | |
|---|---|
| ![A Guardian with its laser turrets out](docs/images/guardian.jpg) | ![A Guardian burns an incoming missile](docs/images/laser.jpg) |

Guardians stay beside you and shoot down missiles coming for you or your other drones. Each has two small laser turrets, copies of the Mercator's own nose laser, that fold out in the air. In testing, two Guardians stopped twelve missiles out of twelve, four of them at the same time. The lasers run on a battery: about four missiles in a row, then it has to charge.

Guardians that stand ready aboard launch by themselves when a missile comes for you, until two are out.

### Thirteen kinds of Hammerhead

![The open bays of all thirteen classes, with what each carries](docs/images/loadouts.jpg)

| Class | Carries | Good for |
|---|---|---|
| A2A *(stock)* | 2 AAM-29, 2 IRM-S2 | Air superiority |
| A2G *(stock)* | 6 AGM-48 | Vehicles |
| **Gunfighter** | 2 self-aiming 25 mm cannon, 2 IRM-S2 | Dogfights |
| **Strike** | 2 PAB-250LR glide bombs, 2 AGM-48 | Ground strikes, armour, buildings |
| **Jammer** | 2 radar jammers, 2 AGM-48 | Blinding air defences, then hitting them |
| **Guardian** | 2 laser turrets, 2 IRM-S2 | Protecting you from missiles and fighters |
| **Radar Hunter** | 2 ARAD-58, 2 AGM-48 | Radars and SAM sites |
| **Ship Killer** | 4 AGM-59 | Ships up to corvettes, from up to 40 km |
| **Swarm** | 12 GS25 submunitions | Columns and camps: one for each vehicle |
| **Hive** | 12 Wasps, small jet drones: 6 armour-piercing, 6 explosive | Vehicles, guns and air defences. They find their own targets |
| **Scout** | 4 Eyeball scout missiles, 2 IRM-S2 | Finding targets for all the others |
| **Interceptor** | 4 AAM-32 | Aircraft, from up to 55 km |
| **Decoy** | Radar reflectors, 2 IRM-S2 | Taking the first shots for you |

**Hives** carry twelve **Wasps** folded up in the bay: little Hammerheads, a good metre long, for one flight each. You don't have to select anything. A Hive lets them go from up to 17 km, they share out what is there among themselves, and each goes for what its tip is good for: tanks or trucks. If a target is gone before a Wasp gets there, it takes the next one. Send a Hive somewhere with *Hunt there*, and its Wasps circle over the place and look for themselves, also where nobody has seen anything yet. Only with *Attack my target*, or if you launched the Hive with a target selected, do they go for what you selected, and nothing else. In testing, six Hives destroyed 30 of 30 vehicles, ten of them main battle tanks. From an armoured column that shot back, 34 vehicles with 12 of them air defence, they took 13 to 25 in a single attack.

| | |
|---|---|
| ![A Hive lets its Wasps go, one after the other](docs/images/hive_release.jpg) | ![A Hive and its twelve Wasps, all in the same livery](docs/images/hive_family.jpg) |
| ![A Wasp low over the hills on its way to a target](docs/images/wasp.jpg) | ![A Wasp hits a tank](docs/images/wasps_hit.jpg) |
| ![Hives and their Wasps in formation under the mothership](docs/images/hive_parade.jpg) | ![Six Hives' Wasps arrive at an armoured column in the mission Cold Front](docs/images/hive_attack.jpg) |

*Tip:* a Hive that has let all its Wasps go turns back by itself. If it still has some aboard, it flies on towards your target. It doesn't need to go any closer, so call it back with *Come home*.

The ARAD-58, the AGM-59 and the AAM-32 are new: a shorter ARAD-116, a slimmer AGM-99 and a slimmer AAM-36 that fit into the drone's bays.

**Scouts** fly far ahead of you and see further than the other drones. Where nobody is known yet they send an Eyeball on in front. Whatever they find shows up on the map for your whole side. Told to attack a target, a Scout sends one Eyeball there to look around, and goes on scouting.

**Ship Killers** fire together, all their missiles within a few seconds, so that a ship can't pick them off one by one. Four of them sink a corvette. Leave destroyers to somebody bigger. **Radar Hunters** do the same against SAM sites, and go close before they fire, so send two or more of them.

**Decoys** fly ahead of you, and from 4 km away from you on they look like a C-75 to every radar. Near you they are ordinary Hammerheads. Whoever is waiting for you sees them first and shoots at them first. You learn where the danger is, and the first missiles are gone. A Decoy seldom comes back from that. To players on the other side they even have your aircraft's name on the map.

| | |
|---|---|
| ![A Ship Killer drops its four AGM-59](docs/images/ship_killer.jpg) | ![An Interceptor fires its AAM-32](docs/images/interceptor.jpg) |
| ![An AGM-59 low over the water, the corvette fires back](docs/images/ship_run.jpg) | ![Several arrive at the same moment](docs/images/ship_hit.jpg) |
| ![A Swarm lets its submunitions go, one for each vehicle](docs/images/swarm.jpg) | ![A Scout sends an Eyeball on ahead](docs/images/scout.jpg) |
| ![A Radar Hunter launches an ARAD-58](docs/images/radar_hunter.jpg) | ![A strike lands](docs/images/strike.jpg) |

### Your livery, and a sign for every class

![A Hammerhead beside its Mercator, both in the same desert camouflage, with its number and the sign of the Hive on it](docs/images/drone_livery.jpg)

The Hammerheads, the pods and the pylons take on whatever livery the Mercator wears: stock, Steam Workshop, or one that hasn't been painted yet. Livery authors don't have to do anything.

| | |
|---|---|
| ![An Interceptor and its Mercator in matt grey](docs/images/drone_livery_grey.jpg) | ![A Ship Killer and its Mercator in a white livery from the Steam Workshop](docs/images/drone_livery_white.jpg) |
| ![The pods in desert camouflage](docs/images/livery.jpg) | ![Just out of its pod: the sign of the Interceptor on its folded wing](docs/images/launch.jpg) |

Each Hammerhead has its number from your list on its fins and wings, and the sign of its class on its wings and nose: the same sign as on the orders wheel. So you see who is coming home, and what it carries. When it is rearmed as another class, it gets the other sign. Dark on light paint, light on dark.

![The thirteen classes with their signs](docs/images/signs.jpg)

Both can be switched off in the settings (`DronesWearLivery`, `DroneMarkings`).

### You are not the only one

| | |
|---|---|
| ![Two motherships side by side, both dropping their Hammerheads; the computer flies the one on the right](docs/images/two_motherships.jpg) | ![An enemy C-75 lets a Hammerhead go](docs/images/enemy_mothership.jpg) |
| ![An Interceptor's missile on its way to an enemy mothership](docs/images/enemy_chased.jpg) | ![It hits](docs/images/enemy_hit.jpg) |

The computer flies its C-75s as motherships too, on your side and on the other. They turn up by themselves in the game's own missions, wherever a side has C-75s to send, *Cold Front* for one. They stay well behind the front, send their Hammerheads out, take them back, rearm them and send them again. Fly at one, and it turns away and sends its fighters after you. Find one, and you know where the drones come from. (Switch it off with `ComputerCarriers` if you prefer the game's own way.)

![The mothership with one of each of the thirteen classes](docs/images/formation.jpg)

## Use it

- Launch as from the drop bays: choose the drone in the weapon list and fire. The pods go first. Or launch all of them at once with *Launch all* on the orders wheel.
- **Orders, gamepad:** hold D-Pad Left for the game's radial menu and rest on **Hammerheads** for a moment: the orders wheel opens. Push the stick to an order and let go of the D-Pad.
- **Orders, keyboard:** hold **C**, point with the mouse or press 1 to 7, and let go.
- **Another class:** stay on *Come home* for about a second, and the wheel shows the classes. Choose one the same way. If you let go without choosing, it is just *Come home*. *Choose drones* works here too, also for drones that are being rearmed.
- **Non-stop:** stay on *Attack my target*, *Escort me*, *Hold here* or *Hunt freely* until the wheel says *non-stop*, then let go. A star in the list marks those drones.
- **On the map:** open it, click the drones you mean (on a gamepad, the button that selects targets), then open the wheel with the cursor on the place. On a gamepad the cursor stays in the middle: move the map until the drone or the place is under it.
- You can also tap: then the wheel stays open. Tap again to give the order, or push the stick to it and let go.
- The wheel works in every view, also over the map. In the outside views D-Pad Left opens it directly.
- To get drones back, fly fairly straight: under 30° of bank, above 100 m, faster than 85 m/s (about 310 km/h). If you turn hard they back off and wait, and you are told what is wrong, and by how much.
- Messages on screen tell you who is coming in, how many rearms are left, and when a drone is lost.
- Landing at a base brings everything back: all the drones, the rearms and new pods. You pay only for drones that are gone.
- Settings are in `BepInEx/config/c75.mothership.cfg`: recovery on or off, how many seconds a rearm takes, the key for the wheel, how far drones hunt, the list on the screen, Guardians that launch by themselves, the computer's motherships, the drones' livery and markings, and cinematic graphics for your own pictures.

## Good to know

- **Multiplayer:** everyone in the game needs the mod, in the same version. With it on, the game only lists and joins games that have it too, so turn it off for normal servers. Tested with two players on one PC: a guest who flies the Mercator can launch, give orders, is protected by Guardians and gets the drones back. Not yet tested over the internet or on a full server.
- **Dedicated servers** can run it: BepInEx 5 and the DLL, as above.
- A computer-flown C-75 with the dorsal radar can lose its nose when it is far from the camera. That is a bug in the game itself and happens without this mod too.

## For the curious

[How it all works, and how to build it](docs/DETAILS.md). All pictures were taken in the game, those from outside with the cinematic graphics that come with the mod. Some are posed: the trailer's picture at the top, the open bays, the classes with their signs, the Hammerheads beside their Mercator in three liveries, the Hive with its Wasps, the Hives in formation, the mothership with all thirteen classes, and the enemy mothership that is hit. The white livery with the black stripe on the tail is [BDF MAC Two-Tone](https://steamcommunity.com/sharedfiles/filedetails/?id=3857932351) from the Steam Workshop.

## Notice

> This project is an unofficial community modification and is not affiliated with, sponsored by, or endorsed by Shockfront Studios Pty Ltd. Original Nuclear Option assets, vehicle designs, audio, and code are Copyright Shockfront Studios Pty Ltd 2026. All rights reserved. Nuclear Option, the Nuclear Option logo, Shockfront Studios, the Shockfront Studios logo, and all associated logos, illustrations, images, names, vehicles, aircraft, locations, weapons, characters, and the distinctive likeness thereof, are either ® or ™, and/or © Shockfront Studios Pty Ltd, variably registered around the world. Developed and published by Shockfront Studios Pty Ltd. All other trademarks, logos, and copyrights are property of their respective owners.

## Licence

The original work in this repository is under the [MIT licence](LICENSE). That does not cover anything that belongs to Shockfront Studios: the game, its code and assets, or parts of this mod derived from them. Those stay under the [game's EULA](https://store.steampowered.com/eula/2168680_eula_0), which among other things does not allow mods to be sold or put behind a paywall.
