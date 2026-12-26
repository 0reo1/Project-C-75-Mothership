"""Writes the mod's own mission, "C-75 Mothership": src/showcase.json, and its picture for the game's list, src/showcase.jpg.

  python tools/showcase.py [heights.txt]

Everything in it is placed by hand here, on the map "Heartland" (metres, x to the east, z to the north). What stands on the ground needs the
ground's height: the self-test's part "heights" (SelfTestParts = heights) measures it for the places in tools/showcase_heights.txt; run it again
after moving something, and give this script its result once.
"""
import json, math, sys
from pathlib import Path
from PIL import Image

HERE = Path(__file__).resolve().parent
SRC, KEPT = HERE.parent / "src", HERE / "showcase_heights.txt"
NO = {"IsOverride": False, "Value": 0.0}


def turned(degrees):                                                             # looking that way: 0 north, 90 east
    a = math.radians(degrees) / 2
    return {"x": 0.0, "y": math.sin(a), "z": 0.0, "w": math.cos(a)}


def at(x, y, z): return {"x": float(x), "y": float(y), "z": float(z)}


# ---------- on the ground: name, kind, x, z, which way ----------
COLUMN = [("Truck %d" % (i + 1), "HLT-FT" if i % 4 else "AFV8_APC", 14000 + 25 * math.sin(i), -2500 + 115 * i, 0) for i in range(12)]
DEFENCE = [("Air defence", "RadarSAM1", 20000, 13000, 180), ("Radar", "HLT-R", 20060, 13230, 180)]     # (two Radar Hunters together can beat that; with more round it they can't)
BOATS = [("Patrol boat 1", "PatrolBoat1", -900, -600, 60), ("Patrol boat 2", "PatrolBoat1", 100, 900, 240), ("Landing craft 1", "LandingCraft1", -2100, 300, 90), ("Landing craft 2", "LandingCraft1", -1500, 1500, 90)]
GROUND = COLUMN + DEFENCE

heights = {}
if len(sys.argv) > 1: KEPT.write_text(Path(sys.argv[1]).read_text(encoding="utf-8"), encoding="utf-8")
if KEPT.exists():
    for line in KEPT.read_text(encoding="utf-8").split("\n"):
        if line.count("|") == 2: x, z, y = line.split("|"); heights[round(float(x)), round(float(z))] = float(y)
missing = [(round(g[2]), round(g[3])) for g in GROUND if (round(g[2]), round(g[3])) not in heights]
if missing: KEPT.write_text("\n".join(f"{x}|{z}|" for x, z in missing) + "\n" + "".join(f"{x}|{z}|{y}\n" for (x, z), y in heights.items()), encoding="utf-8"); print(f"{len(missing)} places have no height yet: run the self-test's part \"heights\" first")


def vehicle(name, kind, x, z, way):
    return {"type": kind, "faction": "Boscali", "globalPosition": at(x, heights.get((round(x), round(z)), 150) + 0.6, z), "rotation": turned(way), "CaptureStrength": NO, "CaptureDefense": NO, "UniqueName": name, "holdPosition": True, "skill": 0.4, "waypoints": []}


def ship(name, kind, x, z, way):
    return {"type": kind, "faction": "Boscali", "UniqueName": name, "globalPosition": at(x, 2.5, z), "rotation": turned(way), "CaptureStrength": NO, "CaptureDefense": NO, "holdPosition": True, "skill": 0.4, "waypoints": []}


def aircraft(name, kind, faction, x, y, z, way, loadout, livery, speed, player=False, skill=0.5):
    return {"type": kind, "faction": faction, "globalPosition": at(x, y, z), "rotation": turned(way), "CaptureStrength": NO, "CaptureDefense": NO, "UniqueName": name, "playerControlled": player, "playerControlledPriority": 0,
            "savedLoadout": {"Selected": [{"Key": k} for k in loadout]}, "livery": livery, "liveryType": "Builtin", "liveryName": "", "fuel": 0.7, "skill": skill, "bravery": 0.5, "startingSpeed": float(speed)}


POD = "_StealthPod_CJ1"
D = lambda n: "Msp_UCAV1_" + n
MERCATOR = ["", "Capacitor_20MJ_CJ1", D("Guardian"), "", "", "laser_CargoJet1", "Radar_CJ1", D("Scout") + POD, D("GroundStrike") + POD, D("Swarm") + POD, D("ShipKiller") + POD]

# ---------- what is said, and when (seconds) ----------
SAID = [
    (3, "You are flying a mothership. Six Hammerheads are aboard: two Guardians, a Scout, a Strike, a Swarm and a Ship Killer."),
    (15, "Launch them: choose a drone in the weapon list and fire. The Scout first: it flies ahead and finds targets for the others."),
    (34, "Orders: on a gamepad hold D-Pad Left and rest on Hammerheads, on a keyboard hold C. Point at an order and let go."),
    (54, "There are boats in the strait, a column on its far side, an air defence behind that, and two aircraft on their way to you. The Guardians shoot down missiles."),
    (78, "Open the map: your drones are on it. Click the ones you mean, open the wheel with the cursor on a place, and they hunt there."),
    (104, "Out of weapons they come home by themselves. Fly straight, above 100 m, and the arm takes them aboard. A minute later they are ready again."),
    (134, "On the wheel, stay on Come home for a moment to send them out as another class next time. Stay on any other order, and it is non-stop."),
]
JOBS = [("Sink the boats", BOATS), ("Stop the column", COLUMN), ("Silence the air defence", DEFENCE)]


def objective(kind, name, shown, hidden, outcomes, **more): return {"Type": kind, "UniqueName": name, "Faction": "Primeva" if kind != "None" else "", "DisplayName": shown, "Hidden": hidden, "Outcomes": outcomes, **more}


objectives = [objective("None", "Mission Start", "", True, ["Start"])]
objectives += [objective("WaitSeconds", f"Wait {i + 1}", f"Wait {i + 1}", True, [f"Say {i + 1}"], seconds=float(t)) for i, (t, _) in enumerate(SAID)]
objectives += [objective("DestroyUnits", n, n, False, [f"Done: {n}"], completeOrder="CompleteAll", completeSomePercent=0.5, targetUnits=[u[0] for u in l]) for n, l in JOBS]
objectives += [objective("DestroyUnits", "Everything", "Everything", True, ["Said: all", "Victory"], completeOrder="CompleteAll", completeSomePercent=0.5, targetUnits=[u[0] for _, l in JOBS for u in l])]


def say(name, text): return {"Type": "ShowMessage", "UniqueName": name, "Message": text, "PlaySound": True, "ObjectiveFactionOnly": True}


outcomes = [{"Type": "StartObjective", "UniqueName": "Start", "objectivesToStart": [o["UniqueName"] for o in objectives[1:]]}]
outcomes += [say(f"Say {i + 1}", s) for i, (_, s) in enumerate(SAID)]
outcomes += [say("Done: Sink the boats", "The strait is clear."), say("Done: Stop the column", "The column goes nowhere any more. The air defence is for Radar Hunters: on the wheel stay on Come home, and pick that class for the drones you have left. Send two or more together."), say("Done: Silence the air defence", "The air defence is silent."),
             say("Said: all", "That was all of them. Well flown, mothership."), {"Type": "EndGame", "UniqueName": "Victory", "endType": "Victory", "endDelay": 20.0}]


def faction(name): return {"factionName": name, "preventJoin": name != "Primeva", "preventDonation": True, "supplies": [], "startingBalance": 0.0, "playerJoinAllowance": 500.0, "playerTaxRate": 0.2, "regularIncome": 0.0, "excessFundsDistributePercent": 0.25,
                           "killReward": 1.0, "airSkillMultiplier": 1.0, "surfaceSkillMultiplier": 1.0, "startingWarheads": 0, "reserveWarheads": 0, "reserveAirframes": 0, "extraReservesPerPlayer": 0, "AIAircraftLimit": 0, "reduceAIPerFriendlyPlayer": 0.0,
                           "addAIPerEnemyPlayer": 0.0, "restrictions": {"aircraft": [], "weapons": []}, "cameraStartPosition": {"IsOverride": False, "Value": {"Position": at(0, 0, 0), "Rotation": {"x": 0.0, "y": 0.0, "z": 0.0, "w": 0.0}}}}


# (those near the fighting are nobody's and closed: the drones would go for their hangars and radars instead)
def airbase(name, side, x, y, z): return {"IsOverride": True, "faction": side, "UniqueName": name, "DisplayName": name, "Disabled": side == "None", "Capturable": False, "CaptureDefense": 10.0, "CaptureRange": 800.0, "Center": at(x, y, z), "SelectionPosition": at(x, y, z), "Tower": "", "VerticalLandingPoints": [], "ServicePoints": [], "roads": {"roads": []}, "runways": []}


mission = {
    "JsonVersion": 6, "MapKey": {"Type": "None", "Path": ""},
    "missionSettings": {"description": "Fly the C-75 Mercator as a mothership. You start in the air with six Hammerheads aboard. Launch them, tell them what to do, take them back in flight, rearm them, and send them out again. A few messages on the way tell you how. (This mission comes with the mod C-75 Mothership.)",
                        "allowEventContent": False, "Tags": [], "playerMode": "Singleplayer", "allowRespawn": True, "playerStartingRank": 6, "rankMultiplier": 1.0, "successfulSortieBonus": 0.25, "nuclearEscalationThreshold": 0.0, "strategicEscalationThreshold": 0.0,
                        "minRankTacticalWarhead": 0, "minRankStrategicWarhead": 0, "cameraStartPosition": {"IsOverride": False, "Value": {"Position": at(0, 0, 0), "Rotation": {"x": 0.0, "y": 0.0, "z": 0.0, "w": 0.0}}},
                        "missionRoads": {"roads": []}, "missionSeaLanes": {"roads": []}, "wrecksMaxNumber": 30, "wrecksDecayTime": 300.0},
    "environment": {"timeOfDay": 13.6, "timeFactor": 1.0, "weatherIntensity": 0.28, "cloudAltitude": 1500.0, "windSpeed": 3.0, "windTurbulence": 0.1, "windHeading": 40.0, "windRandomHeading": 0.0, "moonPhase": 14.0},
    "aircraft": [aircraft("Mothership", "CargoJet1", "Primeva", 1500, 3000, -25500, 12, MERCATOR, 1, 185, player=True, skill=1.0),
                 aircraft("Visitor 1", "trainer", "Boscali", 9000, 3300, 38000, 188, ["", "gunpod_20mm", "", "AAM1_single", ""], 0, 190), aircraft("Visitor 2", "trainer", "Boscali", 10200, 3400, 39500, 188, ["", "gunpod_20mm", "", "AAM1_single", ""], 0, 190)],
    "vehicles": [vehicle(*g) for g in GROUND], "ships": [ship(*b) for b in BOATS],
    "buildings": [], "scenery": [], "containers": [], "missiles": [], "pilots": [],
    "factions": [faction("Boscali"), faction("Primeva")],
    "airbases": [airbase("Agrapol Airbase", "Primeva", -1178, 140, -26941), airbase("Dustbowl Highway Strip", "Primeva", 13326, 146, -7450), airbase("Sandrift Airbase", "Primeva", 27808, 135, -18907), airbase("South Boscali General Aviation", "Primeva", -9895, 137, -6310),
                 airbase("Maris Airport", "None", 13042, 135, 19565), airbase("North Boscali Airbase", "Boscali", -18632, 139, 32049), airbase("K92 Highway Strip", "None", 18756, 136, 12406), airbase("Vigil Cay Naval Airbase", "Boscali", -33995, 18, -12111)],
    "unitGroups": [], "objectives": objectives, "outcomes": outcomes,
}
(SRC / "showcase.json").write_text(json.dumps(mission, indent=1), encoding="utf-8", newline="\n")
Image.open(HERE.parent / "docs" / "images" / "mothership.jpg").convert("RGB").resize((640, 360), Image.LANCZOS).save(SRC / "showcase.jpg", quality=88)
print(f"src/showcase.json: {len(GROUND)} vehicles, {len(BOATS)} boats, {len(objectives)} objectives, {len(outcomes)} outcomes")
