# Changelog

Everything added, changed or fixed in C-75 Mothership, newest first. What is under *Unreleased* is finished, but not in a download yet.

The middle number of a version goes up when something new comes in, the last one when an update only fixes things. In multiplayer everyone needs the same version.

## [Unreleased]

## [1.2.0] - 2026-12-25

**The big carrier update.** Send your drones out again as something else, keep them flying by themselves, lead them on the map, and meet other motherships.

### Added

- **Another class for a drone while it is rearmed:** rest on *Come home* for a second and the wheel shows all the classes. Pick one, and the drones come home and go out again as that. It works for all of them, one class or a single drone, also for those that are being rearmed already. A dearer class costs the difference, a cheaper one gives it back. If you only let go, it is *Come home* as before.
- **Non-stop orders:** rest on *Attack my target*, *Escort me*, *Hold here* or *Hunt freely* for a moment longer and it says *non-stop*. The drones then come home by themselves when they are out of weapons or low on fuel, are rearmed, and go out again with the same order. A drone that has nothing left when you give the order is rearmed first. A new order or *Come home* ends it, also for those that stand ready aboard. The list marks them with a star.
- **Launch all:** a new entry on the left of the orders wheel (key 7) launches every drone that stands ready, one every three seconds. Before, you had to go through the weapon list and fire each one. With targets selected they go for those. Those still waiting are on the list, and an order reaches them: *Come home* keeps them aboard. The six other orders are where they were.
- **What keeps your drones from coming aboard, with the figure:** "Hammerheads 2, 3 can't come aboard: level your wings (bank 41°)". The list on the screen only said *FLY LEVEL*, and said nothing if you pulled too hard. Now it is a message too, also in the outside views.
- **Guardians launch by themselves** when a missile is on its way to you, up to two of them (setting `GuardiansLaunch`).
- **Orders on the map:** your drones are on the open map with number and class, what they are after and where they hold. Click a drone, or several, to pick them for the next order. With the wheel open over the map, *Hold here* becomes *Hold there* and *Hunt freely* becomes *Hunt there*: at the place under the cursor.
- **Six new classes:**
  - **Ship Killer:** four AGM-59, a slimmer AGM-99, that skim the waves from up to 40 km. Those sent at the same ship fire together, so that it can't shoot them down one by one.
  - **Swarm:** twelve GS25 submunitions that each steer to a vehicle of their own. For columns and camps.
  - **Hive:** twelve Wasps, small jet drones that look like little Hammerheads, for one flight each. Six pierce armour, six explode. They find their own targets, share them out, and take the next one if theirs is gone. Send a Hive somewhere with *Hunt there*, and they search the place themselves, also where nobody has seen anything yet.
  - **Scout:** flies far ahead of you, sees further than the others, and sends its four Eyeball scout missiles on in front. What it finds, everybody on your side can see. With *Attack my target* it sends one Eyeball there to look.
  - **Interceptor:** four AAM-32, a slimmer AAM-36, for aircraft up to 55 km away.
  - **Decoy:** flies ahead of you and draws the first missiles. From 4 km away from you on it looks like a Mercator to radars and from afar; near you, or near another Decoy in disguise, it is an ordinary Hammerhead.
- **Motherships flown by the computer,** friend and enemy: their C-75s carry pods, stay back, and send their Hammerheads out and take them back as you do. Fly at one, and it turns away and sends its fighters after you (setting `ComputerCarriers`).
- **A mission of its own,** *C-75 Mothership*, in the game's list of missions: you start in the air with a full Mercator, and there is something for every class to do.
- **Hammerheads wear your livery,** as the pods do (setting `DronesWearLivery`).
- **Numbers and class signs on the drones:** each has the number it has on your list, on its fins and wings, and the sign its class has on the orders wheel, on its wings and nose. Dark on light paint, light on dark. One that goes out again as another class gets that one's sign (setting `DroneMarkings`).
- **The drones aboard are numbered before they go,** group after group. Before, a drone got its number when it was launched, so it depended on which one you let go first.
- The list on the screen counts kills, for each drone and for all of them, and shows the drones being rearmed, the seconds left, and the class they will be.
- **You are told when a drone is lost,** with its number, its class and who got it, and it stays on the list as *LOST* for a few seconds. Before, it was simply gone from the list.
- **The list and the messages over the map, and the messages in the outside views.** The game hides its HUD there, and they went with it.
- **The loadout menu shows what each class can do:** the range and strength of its weapons, and its price. Before, it said "Gun" for all of them. The orders wheel shows the price, too, when you choose another class.
- **More to hear and see around the pods:** they break away with a bang and come apart with a crack, raise dust where they hit the ground, and splash into the sea. The engine of a drone in the clamp runs down instead of stopping dead, and one that was hit still shows it until it has been made ready.
- **Cinematic graphics** for your own pictures and films: the game drawn better than its own menu allows, and more slowly. All of it up to half as large again, with the sharpest shadows, finer clouds, and every shape at its best however far away. Switched in the settings (`CinematicGraphics`), or with a key of your choice while you play (`CinematicKey`). Your graphics settings stay as they are.
- **You can hear the bays at work:** the doors, the arm's motor, the jaws shutting on a drone, its wings folding, and the thud when it is locked in. From outside and in the cockpit.

### Changed

- **Your drones' kills are yours:** they earn you points, money and rank as if you had fired yourself, also the missiles your Guardians shoot down. Before, your side got its share and you got nothing.
- **Landing doesn't cost you your drones any more.** A base makes those that are aboard ready at once, as part of what they had already cost; before, it charged the full price for every one that was being rearmed. What it can't put into a bay from the hold it takes back and pays for, and so it does for drones that land at a base themselves. Handing your Mercator back pays for all that are aboard.
- **Shot down, and up again in another Mercator?** The drones that survived the first one are on your list again as soon as you are in the air, and follow your orders.
- Stand at a base for longer than a minute and a half, and drones that wait to come aboard land there, too. Before, they circled until they were almost out of fuel.
- Messages say which drone they are about, and several at once come as one: "Hammerheads 1, 2, 5 returning".
- *Come home* and *non-stop* tell you if there aren't enough reloads left, or not enough money for the new class.
- The list and the messages use the units you have set in the game, and the list has more room for the names of targets.
- **The list on the screen fits the game's new HUD:** the same light green, the same sharp, glowing letters, no dark box behind it, and as large as you have set the texts of the HUD. Before, it looked like the old one.
- **Radar Hunters** sent at the same SAM site fire together, too, and from nearer by. One by one, or from the end of their range, it shot their missiles down.
- **Drones no longer take the place of other aircraft.** The game allows each side only so many computer-flown aircraft at a time, usually six, and counted your drones among them: with six out, your side sent up hardly anybody else. Now they don't count, on either side. Only the drones of a side's third computer mothership still do, so that the sky doesn't fill up with those.
- A drone keeps its number and its class when it comes home, whichever bay or pod it lands in. Before, it took on the class of that bay.

### Fixed

- **An order that came to nothing went to everybody the next time.** If you had chosen some of your drones and the wheel said "select a target first", the choice was gone, and the next order went to all of them. Now the choice stays until an order has gone out. And an order for a drone that has just been lost doesn't go to the others.
- **In multiplayer, guests never got the drones' reports** ("out of weapons", "target not found" and so on), and on a dedicated server nobody did.
- **Gunfighters now and then shot their own nose off.** Their cannon sat so far back under the belly that what they fired at something a little above them went into the drone itself, and ten shells were enough to lose it. Now the cannon are under the front of the nose, clear of it wherever they aim, and you can see their barrels. The bay doors stay shut while they fire.
- **The Guardian's two lasers hung in the air** a finger's breadth off the drone, below its nose and above its back. Now they sit in its skin. And the lower one is no longer left behind in the air when the nose it sat on is shot off.
- Loaded pods stopped shells and lasers without a scratch, and shielded the wing. Now what hits a pod goes on into the wing it hangs on.
- The Strike's two glide bombs stuck out through its shut bay doors. Now they are inside.
- The arms in the drop bays hung in the middle of the air. Now three bars across the bay hold them, bolted to its frame; in the pods, the hinge is fixed to the roof.
- The outer pylons were open on top, where they stand out ahead of the wing, and the pylons came through the ceiling inside the pods.
- Drones now and then ran into each other: right after you had launched them all, on their way home together, or at the same target. If you were gathering speed as you launched them, the next one could fall onto the one before. Now they look out for one another, for those of other motherships on your side, and for the Mercators, and give way in time. After a launch the first ones fly straight on until the last one is clear.
- Very rarely, about once in several hundred launches, a drone broke up by itself a moment after it had left its bay or pod, and was gone for good. The game moves its whole world back to the middle every kilometre or so, and it went wrong when that happened in the very moment it was giving the drone its full flight model. Now the world waits those few hundredths of a second.
- Once in a while a drone was given up in the middle of the air, whole and with nobody near: in a hard turn its nose had gone right round, and the game's pilots bail out then. Now it turns back into the wind and goes on with what it was at.
- Drones that got slow in a hard turn low over the ground lost more and more speed, until they fell out of the turn and hit the ground. Now they turn wide while they are slow and low, until they have their speed back.
- After a hard pull at low speed, a drone's nose could whip far down and up again, and near the ground it crashed: the game's flight computer stops damping a nose that turns that fast. For the drones it goes on damping.
- The ground guard could miss a narrow building on a hill, such as a radar station, and the drone flew into it.
- Drones on their way home followed a Mercator that had been shot down, or that dived hard, almost to the ground, and could hit something there. Now they never go down faster than they can still level off.
- Drones with glide bombs (*Strike*) that had come too close to their target circled right above it and never dropped the rest. Now they fly out and come in again.
- If you pushed the nose down right after a launch, the drone could come up into your wing and take an engine off. Now it goes well below you first and only then turns away.
- Drones that were down low, as after an attack on the ground, didn't come up to you if you flew higher than about 3 km: told to come home or to escort you, they followed the ground underneath you, for minutes or for good. Now they climb to you first.
- Drones on their way home that were far ahead of you, or far out to the side, slowed down and waited for you to catch up, for minutes if you were circling. Now they fly to meet you.
- The higher you flew, the less on the ground was near enough for drones told to hold or to escort you: the distance was measured through the air. Now it is measured on the map.
- Drones that came to you from far off arrived too fast, shot past you by two or three kilometres and had to fall back. Now they slow down in time.
- When every other place aboard was taken, the drone the arm was already down for was told that there is no place left. Now that place counts as its own.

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

[Unreleased]: https://github.com/0reo1/Project-C-75-Mothership/compare/v1.2.0...main
[1.2.0]: https://github.com/0reo1/Project-C-75-Mothership/compare/v1.1.1...v1.2.0
[1.1.1]: https://github.com/0reo1/Project-C-75-Mothership/compare/v1.1.0...v1.1.1
[1.1.0]: https://github.com/0reo1/Project-C-75-Mothership/compare/v1.0.0...v1.1.0
[1.0.0]: https://github.com/0reo1/Project-C-75-Mothership/releases/tag/v1.0.0
