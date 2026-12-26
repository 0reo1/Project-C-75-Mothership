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

Thirteen classes of Hammerhead are offered, in the pods and in the drop bays alike:

| Class | In its inner bays | In its outer bays |
|---|---|---|
| A2A (the game's) | 2 AAM-29 Scythe | 2 IRM-S2 |
| A2G (the game's) | 4 AGM-48 | 2 AGM-48 |
| Gunfighter | 2 cannon, 25 mm, 250 rounds each, that aim themselves some degrees to every side | 2 IRM-S2 |
| Strike | 2 PAB-250LR glide bombs | 2 AGM-48 |
| Jammer | 2 radar jammers, 80 km | 2 AGM-48 |
| Guardian | 2 laser turrets | 2 IRM-S2 |
| Radar Hunter | 2 ARAD-58 | 2 AGM-48 |
| Ship Killer | 2 AGM-59 | 2 AGM-59 |
| Swarm | 6 GS25 | 6 GS25 |
| Hive | 6 Wasp-P | 6 Wasp-E |
| Scout | 4 Eyeball Mk.II | 2 IRM-S2 |
| Interceptor | 2 AAM-32 | 2 AAM-32 |
| Decoy | radar reflectors | 2 IRM-S2 |

The game's AI flies the drones and picks their targets by what they carry. The weapons are the game's own, but for the Wasps and four others: the
ARAD-58 is its ARAD-116 made smaller (140 kg, 32 km), because that is half a metre too long for the bay; the AGM-59 is its AGM-99
made slimmer (171 kg, 40 km, a warhead of less than half); the AAM-32 its AAM-36 (90 kg, 55 km); the Guardian's turrets are the Mercator's nose laser at a fifth of its
size, with a far weaker beam. The GS25 is what the game's GBM-500LR lets go over a target; here the drone does that itself, one for each
vehicle within a kilometre of the first. It has no wings to glide far with, so the drone waits until it is near enough, by how high and how
fast it is (`Missiles.NotYetPatch`): 7 km away from 2500 m up. Let go where the game's pilots let their glide bombs go, 10 to 13 km away,
70 of 72 never got there.

A ship's guns shoot down what comes one by one, and the game's pilots fire one missile every two and a half seconds. So Ship Killers fire
together: when one of them fires at a ship, its other missiles follow half a second apart, and with them those of all the others that were
sent at that ship and have it in range (`Flight.Salvo`). If you told them to attack it, they fire all they have; if they found it
themselves, half as many again as the game reckons with for such a ship. In testing four of them sank a Shard class corvette that way from
20 km with 16 AGM-59, 67 seconds after the order. As many of them get through as of the game's AGM-99, fired the same way: 7 of 16. (At a ship
that can't defend itself about four in five hit, and nine in ten of the AGM-99.) A Dynamo class destroyer shot down all 16, and then the
drones: the game itself reckons with 33 for that. Radar Hunters do the same with their ARAD-58 when
their target is a SAM site or another air defence that can shoot at them, or stands beside one, and they go within 11 km of it first
(`Flight.SiteRange`). From 32 km, the end of its range, an ARAD-58 flies for forty seconds: two Boltstrikes shot down eight of eight, with
21 missiles. From 11 km the same four drones destroyed both, for five or six of theirs, and all four flew home.

Two Swarms destroyed ten of ten trucks in a column with 14 GS25, 65 seconds after the order.

A Wasp (`src/Wasp.cs`) is 1.2 m long, weighs 22 kg and flies some 250 m/s for up to four minutes. It flies with the seeker of the game's
cruise missile ALM-C450, whose copy it is, a fortieth of its weight: low over the ground, round the hills, apart from the others. It has the
Eyeball's eyes, not as good: it sees a truck from 3.5 km. The Wasp-P has the ATP-1's tip and goes through any armour, the Wasp-E bursts with
24 kg and is for what has armour of tier 3 at most. A Hive lets them go four a second, from up to 17 km, as many as it takes by the game's own
reckoning; the others stay aboard for the next ones. On the way each one looks four times a second whether its target is still there. If not, it
takes the best one within 9 km of the first that its tip can hurt and that not enough others are after. With none known it circles over the
place 110 m up, on a ring of its own, and looks. What it sees all of its side know. With *hunt there* and nothing known at the place, a Hive
sends six to search from 11 km away, and the other six when those are gone. Houses they leave alone, and ships that would take a dozen of them.
When the fuel is gone they come down without a bang.

A Wasp falls for 0.8 s before its wings open. Until it is well clear the Hive flies on as it did, no steeper down and in no steep bank, and it
lets none go while it sinks, climbs steeply, banks or gives way to somebody (`src/Clearance.cs`). Before, it often went down right after
them: in a real mission 23 of 73 came up beside it, or through it. Now one of 1000 rose again by a metre and a half, well below it.

Sent at selected targets, a Wasp takes no others: with all of them gone it circles until its fuel is, too. Its Hive then flies back to its place
like every other class, and lets no more go until it is there, and none at all on the way home.

What it looks like is cut from the game's Hammerhead when the game starts (`src/WaspModel.cs`): the skin and all that is seen of it from
outside, a third of its triangles, on the same material, with the wings on the same hinges. So it wears the livery its Hammerhead wears. From
some way off one of a thousand triangles stands in for it.

| In testing | destroyed | Wasps |
|---|---|---|
| One Hive, 4 fuel trucks and 2 main battle tanks, eight flights | 4 to 6 of 6, mostly 5 | 12 |
| Two Hives, 2 Boltstrikes, an SPAAG, 2 trucks and a tank | 4 to 5 of 6 | 16 to 20 |
| Six Hives, 20 trucks and 10 tanks | 30 of 30 | 72 |

With all 72 in the air the game worked 4.9 ms on a picture instead of 4.2 ms (measured alone on the computer, in its middle picture).

They launch like the ones in the bays: choose the drone in the weapon list and fire. A drone of the same kind in the bays
shares the same entry; the wing pods go first, the outer ones before the inner. The pod's doors open, the drone falls clear, and the pod shuts again: it has
supplies aboard for one more flight and waits for its drone to come back.

When the drone has been rearmed there and is launched again, the pod is empty. A second and a half later the pylon lets it
go: it drops, splits along its centre line and tumbles away. The slim pylon stays, and the Mercator loses the pod's weight,
drag and radar signature.

Drones launched from the pods and from the bays are steered out to the side until they are well clear. Left to itself the
game's drone climbs straight back up into the wing it dropped from.

## Orders

The wheel has seven entries: attack my target, escort me, hold here, come home, hunt freely, choose drones, launch all. It opens with a key
of its own (`WheelKey`, C) or out of the game's radial menu, by resting on *Hammerheads* for 0.3 s. Where the game shows no HUD,
outside and behind the map, the button of the radial menu opens it directly. It takes a stick, a mouse, a hat or buttons, as set
for the game's menu. Tapped, it stays open for 5 seconds. *Choose drones* goes on through all of them, each class, and each drone
while you rest on it; the next order within 30 seconds is for those, then it is all of them again.

- **Attack my target**: the targets you have selected, up to twelve, and no others. They go straight for them. Drones that carry
  nothing that can hurt them don't go, and say why; Guardians stay unless you choose them. A target that isn't where it was last
  seen they look for for 45 seconds. Not a shot goes to anything else, however near it stands. Afterwards they go back to what they
  were told before. Those that had no order fly beside the Mercator (*ready for orders*) and shoot at nobody until they get one.
- **Escort me**: 180 m or more to the side of the Mercator. Once there, they leave their place for aircraft within 15 km and air
  defences within 8 km of it, and go no further than 11 km (Guardians: for aircraft within 7 km, and no further than 9 km). If the Mercator lands or flies slower than 95 m/s, they circle over it.
- **Hold here**: a circle of 2.5 km round where the Mercator was, against what comes within 10 km of it. (This, the places of the
  escorts and *hunt there* are measured on the map, however high the Mercator flies.)
- **Come home**: back aboard, whatever they were doing. While the Mercator can't take them (below 60 m, slower than 70 m/s) they
  wait beside it.
- **Hunt freely**: the game's own way, but no further than `HuntRadius` (40 km) from the Mercator. With nothing to hunt they fly
  some 3 km ahead of it. All start with this, the Guardians with *escort me*.
- **Launch all**: every drone that stands ready goes, by its number, one every three seconds, those in the hold as soon as they have
  come up into a bay. It is as if you had fired each of them: at the targets selected at that moment, or else to hunt. It doesn't matter who is chosen for
  the next order. Drones being rearmed stay. They wait while you fly lower than 100 m, slower than 85 m/s, with more than 32 degrees of bank, or
  climb or descend faster than 28 m/s, and you are told so. Until it is out, a drone is *to be launched* on the list, and orders reach it: *come
  home* keeps it aboard. Land, and those still aboard stay. With a hat or buttons, it is left twice: once left is *choose drones*, as before.

Resting on *Come home* for 1.1 s turns the wheel to the classes: see [Another class](#another-class). Resting on *attack my target*,
*escort me*, *hold here* or *hunt freely* for 1.4 s makes the order **non-stop**: when the drone is out of weapons or low on fuel it comes home, and once it is ready, the Mercator
launches it again by itself, one every three seconds, with the same order: the same place to hold, the same place to hunt, and of the
targets to attack those that are left. One that has nothing left when it is told is rearmed first (*rearms first*), as long as there is a
reload aboard. With *come home* and another class it goes on as that. An order given while it is aboard, being rearmed or ready to go, is what it goes out for next. Plain *come home* ends it, and so does any order that isn't non-stop: for that it goes out once more, and then stays. The Mercator launches only in steady flight
above 100 m, and never beside an arm that is out (`src/Relaunch.cs`).

**On the map** (`src/MapOrders.cs`) each drone has its number and class beside its icon, a line to its target or its place, and the circle
it holds or hunts in. A click on a drone picks it, one more click takes it out again; the game's own button for selecting on the map
does the same on a gamepad, for the drone nearest to the middle of the screen, whatever your target filters leave out. What is picked stays picked while the map is open. If the cursor is on the map when the wheel opens, *hold*
and *hunt* are for that place: holding is the same circle of 2.5 km, hunting is for whatever is within 12 km of it. They fly there as
high as the Mercator was, and at least 800 m above the ground there.

An order counts over the drone's own ideas, until the next one. It doesn't shy away from air defences on its way, and it obeys also
without weapons or low on fuel. Two things come before an order: dodging a missile, and coming home with the last 6 % of fuel.

If their Mercator is lost, escorts and those that hold go back to the game's own AI one after the other, five seconds apart: all at
once they would turn for the same base and could run into each other. If its pilot comes back in another Mercator, those still in the air
go onto the new one's list, under a free number, as soon as it is 60 m up. One that is already landing, or on its way to another
Mercator, goes on with that.

Drones you haven't told anything come home when they are out of weapons, low on fuel, or have had nothing to do for 15 seconds.
Those told to escort or to hold stay until you call them; those told to hunt come home when they are out of weapons. One launched with a target selected goes for that first. The list on the screen (`ShowStatus`) shows ammunition as "2+2", inner bays first; "L85" is a Guardian's laser with
85 % charge.

## Guardians

A Guardian watches for missiles on their way to its Mercator or to any of that Mercator's drones. Its two turrets, one under
the nose and one on the back, each take the missile that would arrive first, from 7.5 km on, and burn it for about a second. The beam
never fires with something friendly in its way. A full battery is enough for about four missiles; an empty one takes about half a
minute to fill. The turrets fold in with the wheels down and before the clamp takes the drone. A Guardian goes home when it
is low on fuel, or when told to.

Guardians that stand ready aboard launch by themselves when a missile is less than 22 km away and on its way to the Mercator, until two
are out (`GuardiansLaunch`).

## Scouts

A Scout hunts nothing. With *hunt freely*, which it starts with, it flies some 8 km ahead of the Mercator and a few to the side, and
looks: a Hammerhead sees a target from 0.7 times the distance at which that is visible, the Mercator from twice, a Scout from two and a
half times. Every 75 seconds, if no enemy is known within 11 km ahead of it, it sends an Eyeball straight on; two Scouts take turns.
That flies some 10 km and reports whatever it passes. With *attack my target* each Scout sends one Eyeball to one of the
targets, then it goes on with what it was doing. Out of Eyeballs it comes home. Its two IRM-S2 are for aircraft within 8 km.

## Interceptors and Decoys

An Interceptor told to escort or to hold takes on aircraft up to 45 km away. As an escort it goes no further than 25 km from the
Mercator for that, holding a place no further than 13 km from it.
In testing two of them shot down three trainers, the first missile launched from 37 km.

A Decoy has a radar signature of 20, as the Mercator has; a Hammerhead has 0.001. It can be seen from as far, too. With *hunt freely*,
which it starts with, it flies some 6 km ahead and a little to the side, and shoots only at aircraft within 8 km of itself. Missiles
that are already on their way to the Mercator it doesn't draw away. On the screens of players on the other side it is a C-75, also when it
is the computer's that sends it; in multiplayer the host tells their games which ones are Decoys (`src/Decoy.cs`).

All of that starts when it is 4 km away from every Mercator of its side and 1.5 km away from any other Decoy in disguise. It ends when it
comes within 2.5 km of a Mercator, when its own Mercator is lost, or when two of them come within 1 km of each other: then one of the two
is a Hammerhead again. Otherwise the other side would see several C-75s on top of each other. So a Decoy told to escort you flies beside
you as an ordinary Hammerhead. In front of you several Decoys fly in rows, 2.4 km from side to side in the first and wider in the next.

## How many aircraft a side gets

A mission says how many aircraft the computer may have in the air for each side at a time, six as a rule, and the game counts Hammerheads
among them. With this mod they don't count, so that six drones out don't keep your side's other aircraft on the ground. The drones of the
computer's motherships don't count either, but for those of the third one on a side and of any after it: without that the computer
could send more and more of them, as they stay up so long (`src/SideLimit.cs`).

## Motherships of the computer's

In the game a computer-flown C-75 with drones flies at its objective, drops them all and goes home. With `ComputerCarriers` it has a
pilot of its own (`src/Carrier.cs`): it circles 26 km short of the nearest enemy its side knows of, on the side of its own base,
launches when the enemy is within 50 km, takes its drones back and sends them out again, non-stop. When a missile is after it or an
enemy aircraft comes within 15 km it turns away for home, with flares. Its fighters (A2A, Interceptor, Gunfighter) go out against any
aircraft within 40 km, also then; the others stay aboard as long as somebody is after it. On its circle it banks no more than 17 degrees and keeps
its height, so that drones can come aboard at any time. It lands when it has no reloads left, when it is low on fuel, or when parts of
it are gone. Three loadouts with pods are added to those the game chooses from for the computer: ground attack, air
superiority, against air defences. How often it flies a C-75 at all is up to the mission. Two of a side often share the same circle: the one
behind flies 15 m/s slower until they are 8 km apart.

## The mission

*C-75 Mothership* is in the game's list of single-player missions. It is this mod's own (`tools/showcase.py` writes `src/showcase.json`) and
is handed to the game when it lists its missions (`src/Showcase.cs`); no file is written to your missions folder. The drones you start with
can win it: in testing they did in 11 minutes, two of them as Radar Hunters in the end, while the Mercator only circled south of it all.

## Kills

The game credits a kill to whoever did most of the damage. If that was one of your drones, it counts for it, under its number, also
when it has been rearmed since. Missiles count only for Guardians.

The points, the money and the rank go to the player whose Mercator the drone came from, by the game's own rules, as if it had been the
player's shot (`KillPatch` in `src/Flight.cs`). Without the mod a dropped drone belongs to nobody, and only the side gets its share.

## Away from the Mercator, and back to it

The game locks a dropped aircraft's controls for four seconds and leaves it to fall clear. A drone then goes on down with level wings until it
is some 30 m below, slides out to the side down there, to the outside if the Mercator is turning, and turns away only when it is clear of the
wing (`src/Departure.cs`). If the Mercator noses down after the drop and the gap doesn't open, the drone gets its controls sooner.
Those launched first fly straight on until the last one on their side is clear, too, unless a missile is after them or the enemy they
are sent at is nearer than 5 km: turning back at once, they met the later ones head on. While another one is coming down right above it, a
drone doesn't level off below the Mercator, but goes on down and out: under a Mercator that gathers speed it doesn't get ahead of it, and the
next one fell onto it.

On its way home, or to its place as an escort, it flies to where it will meet the Mercator, as fast as it can, but no faster than what it
can still lose before it is there (it slows down by some 1.2 m/s²). One that is down low climbs first, unless the Mercator is down there
as well; then it follows the ground. Only one that is ahead of the Mercator and within 5 km slows down
and lets it come. From 12 km ahead that takes some two and a half minutes until it is aboard, from 28 km behind about five.

## Not into the ground, not into each other

Ten times a second a drone checks whether pulling up now would still clear the ground ahead, and if it is close, it does
(`GroundGuard`). Only with its wheels out, on its way down to a runway, it doesn't. Behind a Mercator that dives, or has been shot down, it
goes down no faster than it can still level off from.

The game's autopilot doesn't look out for other aircraft. A drone looks where the others of its Mercator, and the Mercator itself, will be
in the next nine seconds. If two would come nearer than 48 m to each other, both give way, each to its own side; if it isn't clear which
side that is, one goes over the other, and from ahead each to its right (`src/Clearance.cs`). In a fight it is 32 m and six seconds:
there they have to aim. The faster two come at each other, the more room they take, and if it is fast, one goes over and the other under.
In the self-test (`crowd`: six drones let go at once, sent at one target, and coming home together) 44 of 2,369 pairs came nearer than
30 m to each other without this, and four drones were lost in two collisions. With it none of 840 did, the nearest two were 34 m apart.

In a hard turn below some 180 m/s a drone's nose can go far out of the wind, and now and then all the way round. The game's pilots leave an
aircraft that flies backwards. A drone has nobody in it, so it turns into the wind again, with all its power, and goes on
(`src/Catch.cs`), which takes it up to five seconds. It is given up only if it is in pieces, under water or on the ground, or hasn't come round after twelve seconds.

## Liveries

The pods wear whatever livery the Mercator wears: the game's own, any from the workshop, and any made later. Nobody has to
paint pods for it. The mod unwraps the paint of the Mercator's engine nacelles, takes off what belongs to the engines (soot,
stencils, vents), and lays it round the pods, camouflage at the same scale and a plain belly where the nacelles have one. Each
of the four pods gets a different piece. A pod that breaks away keeps its paint.

The Hammerheads get the same cloth: one piece of the camouflage in one go over the whole upper side, wings spread, and what is under the
nacelles on the belly, in their own texture, lighter and darker by what is drawn there (`src/DroneCut.cs`, `src/DronePaint.cs`). The
exhaust and the lamps stay bare. All drones of one Mercator share one picture; it is made in the background, once for each livery. A drone
keeps the paint of the Mercator it came out of. `DronesWearLivery` switches it off.

Every drone has its number from the list on both fins, on the left wing above and on the right wing below, and the sign of its class, the one on
the orders wheel, on the other two sides of the wings and beside the nose. They are cut out of the drone's own skin and lie a few millimetres above it, on
the part they belong to: they fold with the wings, go with a wing that is shot off, and burn away with the paint. Dark on light paint, light on dark.
The drones aboard are numbered before they are launched, in the order of the weapon groups, and the host tells the others. Numbers above 19 aren't
painted. `DroneMarkings` switches them off.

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
inside to make room, and an empty bay is filled again from there.

### Another class

A drone keeps its number and its class, whichever bay or pod it comes home to. With an order from the wheel's second page it goes out
again as another one: given on its way home or at any time until it is ready. Any later order to a drone still out there takes it back.
It takes the same minute and the same reload. The difference in price is paid, or given back, when it is ready; without the money for it
the drone stays what it was. Classes a mission has forbidden aren't offered.

In the weapon list the drones are grouped by class, so the list changes with them; other weapons keep their place in it. The host
works out the groups and sends them as one small table (`src/Refit.cs`), again and again, so that whoever joins later has the same.

With nothing left, drones are still taken aboard, but they stay there. Land at a base and rearm: that brings back all
drones, all reloads and new pods. You pay for the places whose drone is gone, not for those whose drone is aboard: they are made ready
first, with the class you asked for (`AtTheBase` in `src/Recovery.cs`). The hold is emptied into the bays, and what is left over is paid back.

Fly reasonably straight while one is on its way in: less than about 30 degrees of bank, above 100 m, faster than 85 m/s.
In a hard turn it backs off and waits. A steady turn is fine. What is wrong is on the list as long as it lasts, with your own figure
(*LEVEL YOUR WINGS (BANK 41°)*), and comes as a message: at once if a drone was already under the arm, after three seconds otherwise, and again after
20 seconds, then 40, then 80, if it goes on. No bay launches while a bay's
arm is out; the pods still do.

A drone lands at an air base as before if there is no room, its Mercator is lost, or a part of it has been shot off. If the
Mercator is only too low or too slow, it waits for it, and also while the Mercator stands at a base, for a minute and a half: long enough
to be rearmed and to take off again. After that it lands there, too. What lands at a base is paid back.

Settings, in `BepInEx\config\c75.mothership.cfg`: `Enabled` and `ReloadSeconds` under `[Recovery]`; `WheelKey`, `HuntRadius`,
`ShowStatus`, `GroundGuard` and `GuardiansLaunch` under `[Orders]`; `ComputerCarriers` under `[Computer]`; `DronesWearLivery` and `DroneMarkings` under
`[Looks]`; `CinematicGraphics` and `CinematicKey` under `[Pictures]`. In multiplayer the host's count, but for the key, the list, the
livery, the markings and the pictures. With recovery off, a pod breaks away with its first launch.

## Pictures and films

`CinematicGraphics` (`src/CinemaProfile.cs`) draws the game better than its own menu allows, for pictures and films. All of it is drawn half as large again and then made
smaller, with edges smoothed eightfold. (That takes a graphics card with 6 GB for a screen of 1920 x 1080, 8 GB for 2560 x 1440 and 10 GB for 3840 x 2160; with less it is
enlarged less.) The sun's shadows have 8192 pixels; the menu ends at 4096. Shapes keep their finest form three and a half times as far as at the
menu's best, and trees reach half as far again. The dark of corners and seams is drawn at the full resolution. The volumetric clouds are drawn at the full
resolution, in steps of 20 m (or finer, if yours are), and the light goes through them in twice as many. On a GeForce RTX 3080 Ti and a screen of 2560 x 1440 a picture takes
27 to 50 ms, depending on the clouds. With `CinematicKey` a key switches it on and off in flight. All of it is changed in the running
game only. Switched off, everything is as it was: the self-test's part `cinematic` compares the
settings one by one, and what the game draws of one and the same moment before and after.

The pictures here, and the film, are the self-test's (`SelfTestParts = gallery, film`, or `mission cold front, film, takes, scene hive`). It takes the game's own camera and draws into a picture of
3840 x 2160. For a picture time stands still and it is drawn 64 to 128 times, each time a fraction of a pixel to the side, and seen from another point of a lens with an
opening: the average has smooth edges, clean clouds, and what is far behind the subject is out of focus. For a film the game's clock goes on by the same step from
one drawing to the next, however long one takes, and ten drawings while the shutter is open make one of 24 pictures a second, so that what moves is blurred, as in the cinema. That takes
about 15 seconds for a second of film. The camera is held by somebody (it follows what it films a little late, and a bang shakes it), or bolted to an aircraft. The sound is taken in a second
go (`ear`), as fast as the game goes, and what bursts in the picture gets one of the game's own explosions, where it bursts.

The film for 1.2 is shot in the game's own mission *Cold Front* on the Inverno map. The war in it is the mission's; for the camera the Mercators can't be shot down, and are put into the air near
what they are sent to. The armoured column is the mission's own reinforcement for that place, brought in early and twice over: 34 vehicles, 12 of them against aircraft. Six Hives with 70 Wasps
destroyed 13 to 25 of them in one go. When the Swarms come, those against aircraft are gone. One scene is posed: the 72 Wasps in rows with their Hives and the Mercator. In the war they fly low, and
apart from each other.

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
- `src/Hammerheads.cs`: the classes; `src/Missiles.cs`: the ARAD-58, the AGM-59, the AAM-32, the Wasps, and
  the mounts for the GS25 and the Eyeballs; `src/Wasp.cs`: where a Wasp goes; `src/WaspModel.cs`: what it looks like
- `src/Refit.cs`: another class for a drone while it is rearmed, and the weapon list on every machine
- `src/BaySound.cs`, `src/Recordings.cs`: what the bays sound like, made from the game's own sounds
- `src/Hints.cs`: what the pilot has to do so that the drones can come aboard
- `src/Relaunch.cs`: non-stop orders, Guardians that launch by themselves, *Launch all*; `src/MapOrders.cs`: the map; `src/Decoy.cs`: the Decoy's disguise
- `src/Carrier.cs`: the computer's motherships; `src/Showcase.cs`, `tools/showcase.py`: the mission
- `src/Flight.cs`: the drones a Mercator has out, their orders, and which targets they may have; `src/EscortPilot.cs`: flying beside
  it or in a circle
- `src/Wheel.cs`, `src/StatusPanel.cs`: the wheel (icons: `tools/wheel_icons.py`) and the list
- `src/GuardLaser.cs`, `src/Shield.cs`: the Guardian's turrets, and the missiles they are for
- `src/GroundGuard.cs`: not into the ground; `src/Clearance.cs`: not into each other; `src/Catch.cs`: back into the wind
- `src/SelfTestTwo.cs`: the check with two players, two copies of the game on one machine
- `src/Loaded.cs`, `src/Missing.cs`: when it goes in, and what the main menu says
- `src/Pylon.cs`: the pylon and its paint
- `src/PodPaint.cs`, `src/Paintwork.cs`: the pods' own skin, and the livery on it; `src/Markings.cs`: the numbers and signs
  on the drones (picture: `tools/markings.py`); `src/DronePaint.cs`, `src/DroneCut.cs`: the livery on
  the drones (`Paintwork.cs` and `DroneCut.cs` use nothing of Unity, so they can be tried outside the game)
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
  Results and pictures go to `BepInEx\MercatorStealthPods-selftest`. `SelfTestParts` picks some of it; with `map inverno` or `map ignus` among them it
  flies over another map, and with `up 7000` some of them that high. While it runs the game is drawn as
  cheaply as possible (`src/LightProfile.cs`), so that four or five copies of it can be tested side by side on one computer; your graphics
  settings stay as they are. `SelfTestLight = false` leaves the graphics alone, for the pictures.
- `src/SelfTestFilm.cs`: its camera for pictures and films; `src/SelfTestGallery.cs`, `src/SelfTestScenes.cs`, `src/SelfTestTrailer.cs`, `src/SelfTestStory.cs`, `src/SelfTestHome.cs`: the scenes. `src/SelfTestWar.cs` plays in one of the game's
  own missions (`mission cold front, watch`: what the computer's motherships do there by themselves). `tools/develop.py` makes pictures of what it
  keeps, `tools/pictures.py` those of the read-me, `tools/film.py` cuts a film (`tools/trailer.json` is the cut of the one for 1.2), and `tools/film_sound.ps1` puts the sound to it, with what Windows has for that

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
Mercator's laser turret, the ARAD-116, the AGM-99, the AAM-36, the GS25 and the Eyeball.
