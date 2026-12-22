# How it works, in detail

The front page is [README.md](../README.md).

Adds two stealth pods under each outer wing of the C-75 Mercator, each one hiding a Q-4D Hammerhead. With the radar, the nose
laser and its capacitor fitted, the Mercator carries six Hammerheads instead of two. When they are done they come back
to the Mercator, each into the bay or pod it came from, and are rearmed aboard.

For the Steam copy of Nuclear Option, version 0.35. Needs Blueprinter; no other mod.

## Using it

In the loadout screen the Mercator has two new entries, **Wingtip Stealth Pods** and **Inner Wing Stealth Pods**. Pick a
Hammerhead and one goes under each wing. The small button above an entry splits it, so the left and right pods can carry
different ones. The inner pods hang 3 m clear of the outer engines and 3 m from the outer pods.

Five classes of Hammerhead are offered, in the pods and in the drop bays alike:

| Class | In its inner bays | In its outer bays |
|---|---|---|
| A2A (the game's) | 2 AAM-29 Scythe | 2 IRM-S2 |
| A2G (the game's) | 4 AGM-48 | 2 AGM-48 |
| Gunfighter | 2 cannon, 25 mm, 250 rounds each, that aim themselves some degrees to every side | 2 IRM-S2 |
| Strike | 2 PAB-250LR glide bombs | 2 AGM-48 |
| Jammer | 2 radar jammers, 80 km | 2 AGM-48 |

All weapons are the game's own. The game's AI flies the drones and picks their targets by what they carry.

They launch like the ones in the bays: choose the drone in the weapon list and fire. A drone of the same kind in the bays
shares the same entry; the wing pods go first, the outer ones before the inner. The pod's doors open, the drone falls clear, and the pod shuts again: it has
supplies aboard for one more flight and waits for its drone to come back.

When the drone has been rearmed there and is launched again, the pod is empty. A second and a half later the pylon lets it
go: it drops, splits along its centre line and tumbles away. The slim pylon stays, and the Mercator loses the pod's weight,
drag and radar signature.

Drones launched from the pods and from the bays are steered out to the side until they are well clear. Left to itself the
game's drone climbs straight back up into the wing it dropped from.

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

A drone lands at an air base as before if there is no room, its Mercator is lost or on the ground, or a part of it has been
shot off.

Settings, in `BepInEx\config\c75.mothership.cfg`: `Enabled` and `ReloadSeconds` under `[Recovery]`. In
multiplayer the host's count. With recovery off, a pod breaks away with its first launch.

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

It adds weapons to the game's list, so everyone in the game needs it.

## Install and remove

`BepInEx\plugins\MercatorStealthPods\MercatorStealthPods.dll`. It isn't in NOMM's list; delete the folder to remove it.

## Build

`dotnet build -c Release` in this folder. Paths to the game are in the project file.

- `src/StealthPods.cs`, `src/PodModel.cs`: the pods, the new stations, the doors
- `src/Hammerheads.cs`: the classes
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
- `src/SelfTest.cs`, `src/TestPilot.cs`: the in-game check. Set `SelfTest = true` under `[Developer]` in
  `BepInEx\config\c75.mothership.cfg`, then start the game: it opens a mission by itself.
  Results and pictures go to `BepInEx\MercatorStealthPods-selftest`.

## Models

The pod (`tools/pod_model.py` writes `src/pod.bin`), the arrestor arm, its clamp and the grab point are this mod's own models, and so are
the arm's texture and the pods' seams and hatches. What they are painted and lined with comes from the installed game when it
starts: the Mercator's skin and its bays' lining, the pylon of the Alkyon AB-4 bomber, the bay doors and their sounds.
