# How it works, in detail

The front page is [README.md](../README.md).

Adds two stealth pods under each outer wing of the C-75 Mercator, each one hiding a Q-4D Hammerhead. With the radar, the nose
laser and its capacitor fitted, the Mercator carries six Hammerheads instead of two. When they are done they come back
to the Mercator, each into the bay or pod it came from, and are rearmed aboard.

For the Steam copy of Nuclear Option, version 0.35. Needs the mod loader BepInEx 5 and no other mod.

## Using it

In the loadout screen the Mercator has two new entries, **Wingtip Stealth Pods** and **Inner Wing Stealth Pods**. Pick a
Hammerhead and one goes under each wing. The small button above an entry splits it, so the left and right pods can carry
different ones. The inner pods hang 3 m clear of the outer engines and 3 m from the outer pods.

Seven classes of Hammerhead are offered, in the pods and in the drop bays alike:

| Class | In its inner bays | In its outer bays |
|---|---|---|
| A2A (the game's) | 2 AAM-29 Scythe | 2 IRM-S2 |
| A2G (the game's) | 4 AGM-48 | 2 AGM-48 |
| Gunfighter | 2 cannon, 25 mm, 250 rounds each, that aim themselves some degrees to every side | 2 IRM-S2 |
| Strike | 2 PAB-250LR glide bombs | 2 AGM-48 |
| Jammer | 2 radar jammers, 80 km | 2 AGM-48 |
| Guardian | 2 laser turrets | 2 IRM-S2 |
| Radar Hunter | 2 ARAD-58 | 2 AGM-48 |

The game's AI flies the drones and picks their targets by what they carry. The weapons are the game's own, but for two: the
ARAD-58 is its ARAD-116 made smaller (140 kg, 32 km), because that is half a metre too long for the bay; the Guardian's
turrets are the Mercator's nose laser at a fifth of its size, with a far weaker beam.

They launch like the ones in the bays: choose the drone in the weapon list and fire. A drone of the same kind in the bays
shares the same entry; the wing pods go first, the outer ones before the inner. The pod's doors open, the drone falls clear, and the pod shuts again: it has
supplies aboard for one more flight and waits for its drone to come back.

When the drone has been rearmed there and is launched again, the pod is empty. A second and a half later the pylon lets it
go: it drops, splits along its centre line and tumbles away. The slim pylon stays, and the Mercator loses the pod's weight,
drag and radar signature.

Drones launched from the pods and from the bays are steered out to the side until they are well clear. Left to itself the
game's drone climbs straight back up into the wing it dropped from.

## Orders

The wheel has six entries: attack my target, escort me, hold here, come home, hunt freely, choose drones. It opens with a key
of its own (`WheelKey`, C) or out of the game's radial menu, by resting on *Hammerheads* for 0.3 s. Where the game shows no HUD,
outside and behind the map, the button of the radial menu opens it directly. It takes a stick, a mouse, a hat or buttons, as set
for the game's menu. Tapped, it stays open for 5 seconds. *Choose drones* goes on through all of them, each class, and each drone
while you rest on it; the next order within 30 seconds is for those, then it is all of them again.

- **Attack my target**: the targets you have selected, up to twelve, and no others. They go straight for them. Drones that carry
  nothing that can hurt them don't go, and say why; Guardians stay unless you choose them. A target that isn't where it was last
  seen they look for for 45 seconds. Not a shot goes to anything else, however near it stands. Afterwards they go back to what they
  were told before. Those that had no order fly beside the Mercator (*ready for orders*) and shoot at nobody until they get one.
- **Escort me**: 180 m or more to the side of the Mercator. Once there, they leave their place for aircraft within 15 km and air
  defences within 8 km of it, and go no further than 11 km. If the Mercator lands or flies slower than 95 m/s, they circle over it.
- **Hold here**: a circle of 2.5 km round where the Mercator was, against what comes within 10 km of it.
- **Come home**: back aboard, whatever they were doing. While the Mercator can't take them (below 60 m, slower than 70 m/s) they
  wait beside it.
- **Hunt freely**: the game's own way, but no further than `HuntRadius` (40 km) from the Mercator. With nothing to hunt they fly
  some 3 km ahead of it. All start with this, the Guardians with *escort me*.

An order counts over the drone's own ideas, until the next one. It doesn't shy away from air defences on its way, and it obeys also
without weapons or low on fuel. Two things come before an order: dodging a missile, and coming home with the last 6 % of fuel.

If their Mercator is lost, escorts and those that hold go back to the game's own AI one after the other, five seconds apart: all at
once they would turn for the same base and could run into each other.

Drones you haven't told anything come home when they are out of weapons, low on fuel, or have had nothing to do for 15 seconds.
Those told to escort or to hold stay until you call them; those told to hunt come home when they are out of weapons. One launched with a target selected goes for that first. The list on the screen (`ShowStatus`) shows ammunition as "2+2", inner bays first; "L85" is a Guardian's laser with
85 % charge.

## Guardians

A Guardian watches for missiles on their way to its Mercator or to any of that Mercator's drones. Its two turrets, one under
the nose and one on the back, each take the missile that would arrive first, from 7.5 km on, and burn it for about a second. The beam
never fires with something friendly in its way. A full battery is enough for about four missiles; an empty one takes about half a
minute to fill. The turrets fold in with the wheels down and before the clamp takes the drone. A Guardian goes home when it
is low on fuel, or when told to.

## Not into the ground

Ten times a second a drone checks whether pulling up now would still clear the ground ahead, and if it is close, it does
(`GroundGuard`).

## Liveries

The pods wear whatever livery the Mercator wears: the game's own, any from the workshop, and any made later. Nobody has to
paint pods for it. The mod unwraps the paint of the Mercator's engine nacelles, takes off what belongs to the engines (soot,
stencils, vents), and lays it round the pods, camouflage at the same scale and a plain belly where the nacelles have one. Each
of the four pods gets a different piece. A pod that breaks away keeps its paint.

## Recovery

A Hammerhead is done when it is out of weapons, low on fuel, or has had no target for 15 seconds. The game would then
send it to an air base; now it goes back to the Mercator that launched it (or the nearest friendly one with room):

1. It joins up behind and below, and matches speed.
2. The bay or pod it was launched from opens, and the arrestor arm comes down with its clamp open. On the drone's back two
   doors open in a low fairing, and a slim mast swings up with a short bar on top.
3. The drone flies to its place right under the clamp and holds still there. The clamp comes down the last 60 cm and its two
   jaws shut on the bar. Then the arm takes the weight. The drone rocks back and forth in the clamp, its wings fold, it is
   drawn in, and the doors shut.
4. It is refuelled and rearmed in 60 seconds, then it is back in the weapon list, ready to launch: full magazines, all its
   missiles, full tanks.

Five can be taken at the same time: one into each pod and one into the drop bays, which are nearer to each other than a drone
is wide. The others wait behind. While one is coming into a pod, nothing is dropped from the pod beside it.

### Supplies

| | Reloads |
|---|---|
| Each drop bay | 2 |
| Each wing pod | 1, then the pod breaks away with the next launch |

That is eight for a Mercator with six Hammerheads. How many are left is shown each time one is used.

Once the pods are gone their drones go to the bays. The Mercator has room for four more behind the bays: a drone is moved
inside to make room, and an empty bay is filled again from there. A drone is rearmed with the weapons of the bay or pod it
is in.

With nothing left, drones are still taken aboard, but they stay there. Land at a base and rearm: that brings back all
drones, all reloads and new pods.

Fly reasonably straight while one is on its way in: less than about 30 degrees of bank, above 100 m, faster than 85 m/s.
In a hard turn it backs off and waits. A steady turn is fine. No bay launches while a bay's
arm is out; the pods still do.

A drone lands at an air base as before if there is no room, its Mercator is lost, or a part of it has been shot off. If the
Mercator is only too low, too slow or on the ground, it waits for it.

Settings, in `BepInEx\config\c75.mothership.cfg`: `Enabled` and `ReloadSeconds` under `[Recovery]`; `WheelKey`, `HuntRadius`,
`ShowStatus` and `GroundGuard` under `[Orders]`. In multiplayer the host's count, but for the key and the list. With recovery
off, a pod breaks away with its first launch.

## What each pod costs

| | |
|---|---|
| Weight | 820 kg, plus the drone (2.5 t) |
| Drag | 0.45 m² |
| Radar signature | 0.005 (the Mercator's own is 20) |
| Price | 0.5 on top of the drone |

Old Mercator loadouts (missions, the last one flown) keep their weapons; the new wing stations start empty.

## Known in the game itself

A computer-flown Mercator with the dorsal radar loses its nose when it gets more than 22 km from the camera and the game
switches it to simpler physics. This happens without this mod too, and never to the Mercator you fly yourself.

## Multiplayer

It adds weapons to the game's list, so everyone in the game needs it, in the same version. Tested with a host and one guest, two
copies of the game on one PC (`src/SelfTestTwo.cs`), and with a server without a screen; not over the internet.

The host flies all the drones, and carries out every player's orders. Two machines see each other's aircraft about a tenth of a
second apart, twenty metres at a Mercator's speed. So for a guest's Mercator the host smooths its way, flies the drone under that,
and tells everybody ten times a second where the drone is, seen from its arm. There it is drawn: on its way in, and in the first
seconds after a launch.

## Install and remove

Two downloads, the same mod: `C-75-Mothership.zip` has BepInEx in it, for a game without mods; `MercatorStealthPods.dll` is for a
game that has BepInEx already, with or without NOMM. It works anywhere under `BepInEx\plugins`. NOMM's *Add From Files* takes the
DLL, not the zip. Delete it to remove the mod.

It goes in as the last step of the game's loading screen (`src/Loaded.cs`), after Blueprinter's mods if there are any. Then

- the main menu has a line with its name and version, under the game's. If it couldn't be added, because an update of the game
  has moved something, there is a message instead (`src/Missing.cs`);
- the version the game goes by has `_c75.mothership-v` and the mod's version added. The game lists and joins only games of its own
  version, so players with and without the mod, or with different versions of it, don't end up in one game, where they
  couldn't understand each other. Blueprinter does the same for its mods;
- games hosted with it are marked as modded in the game's list.

On a dedicated server, without a screen, the models have no paint. Everything else is the same.

## Build

`dotnet build -c Release` in this folder. Paths to the game are in the project file.

- `src/StealthPods.cs`, `src/PodModel.cs`: the pods, the new stations, the doors
- `src/Hammerheads.cs`: the classes; `src/Missiles.cs`: the ARAD-58
- `src/Flight.cs`: the drones a Mercator has out, their orders, and which targets they may have; `src/EscortPilot.cs`: flying beside
  it or in a circle
- `src/Wheel.cs`, `src/StatusPanel.cs`: the wheel (icons: `tools/wheel_icons.py`) and the list
- `src/GuardLaser.cs`, `src/Shield.cs`: the Guardian's turrets, and the missiles they are for
- `src/GroundGuard.cs`: not into the ground
- `src/SelfTestTwo.cs`: the check with two players, two copies of the game on one machine
- `src/Loaded.cs`, `src/Missing.cs`: when it goes in, and what the main menu says
- `src/Pylon.cs`: the pylon and its paint
- `src/PodPaint.cs`, `src/Paintwork.cs`: the pods' own skin, and the livery on it (`Paintwork.cs` uses nothing of Unity, so it can be
  tried outside the game)
- `tools/pod_model.py`: builds the pod, `src/pod.bin`, round the folded drone; run `tools/pod_skin.py` after it
- `tools/pod_skin.py`: draws that skin's seams, hatches and wear: `src/pod_normal.png`, `src/pod_surface.jpg`
- `src/PodRelease.cs`: the drone's fall, the pod breaking away
- `src/Handover.cs`: no jump to be seen when the flying drone takes the place of the one in the mount
- `src/Departure.cs`: launched drones kept clear of the Mercator
- `src/Recovery.cs`, `src/RecoveryPilot.cs`: coming home, the supplies
- `src/RecoveryArm.cs`, `src/Swing.cs`, `src/GrabPoint.cs`, `src/Model.cs`: the arrestor arm and its clamp, how a drone
  rocks in it, the grab point on the drones, their model
- `tools/arm_model.py`: builds that model, `src/arm.bin`, and with `tools/arm_skin.py` its texture, `src/arm_*.jpg` (Python with
  numpy and Pillow; a minute; run it again after changing it). `python tools/arm_preview.py arm.png` draws both.
  It also needs `tools/drone_back.npz`, the shape and paint layout of the drone's back, for the fairing. That comes from the
  game's own model, so it isn't in this repository: take it from your own copy of the game (`p`: triangles x 3 x 3, metres;
  `uv`: triangles x 3 x 2). Only needed to change the model; the plugin builds without it.
- `tools/clearance.py`: how near a rocking drone comes to the doors and walls, from what the self-test wrote down
- `src/SelfTest.cs`, `src/SelfTestOrders.cs`, `src/TestPilot.cs`: the in-game check. Set `SelfTest = true` under `[Developer]` in
  `BepInEx\config\c75.mothership.cfg`, then start the game: it opens a mission by itself.
  Results and pictures go to `BepInEx\MercatorStealthPods-selftest`.

`python tools/pack.py` makes the zip for players, with BepInEx as its authors publish it. The release workflow runs the same.

### Changes and releases

Whatever changes for players goes under *Unreleased* in [CHANGELOG.md](../CHANGELOG.md) together with the change itself. A push that
changes the mod and not the changelog gets a red mark on GitHub (`tools/changelog.py check`).

To publish: raise the version in `src/Plugin.cs` and `MercatorStealthPods.csproj`, run `python tools/changelog.py release 1.2.0`, copy
the build to `dist/`, commit, and push the tag `v1.2.0`. The workflow compares all of these, makes the release's text from the
changelog, and publishes nothing if they don't fit.

## Models

The pod (`tools/pod_model.py` writes `src/pod.bin`), the arrestor arm, its clamp and the grab point are this mod's own models, and so are
the arm's texture and the pods' seams and hatches. What they are painted and lined with comes from the installed game when it
starts: the Mercator's skin and its bays' lining, the pylon of the Alkyon AB-4 bomber, the bay doors and their sounds, the
Mercator's laser turret, the ARAD-116.
