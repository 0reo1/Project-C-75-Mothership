// The arrestor arm of a drop bay or a wing pod. A boom hinged ahead under the ceiling is pushed down by two rams, two
// chromed stages slide out of it, and from the wrist at its end hangs a clamp: a head that stays level and two jaws, each
// closed by a small jack. Folded, it lies over the drone in its bay. To take one aboard it comes down and waits with its jaws
// open, half a metre over the place where the drone will be. The drone does nothing but fly there and hold still. The clamp
// comes down the last bit to it, its jaws close ahead of and behind the bar on the drone's back (GrabPoint.cs), and only then is
// the drone the arm's: it rocks back and forth in the clamp (Swing.cs), its wings fold up, and it is drawn up between the doors,
// where it settles (the bay is 9.2 m long, the drone 9.0; folded it is as wide as the bay: there is only one way in).
//
// The model is built by tools/arm_model.py and embedded in the plugin (Model.cs). Lengths are metres in the arm's own frame,
// which is that of the drone's mount as it lies in the bay: x right, y up, z ahead. This is the picture only, the same on
// every machine; who is taken aboard and when is decided in Recovery.cs.
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed class RecoveryArm : MonoBehaviour
    {
        internal enum Phase { Stowed, Lowering, Down, Closing, Carrying, Raising }

        internal const float Reach = 5.2f;                                      // how far under its place in the bay the drone is taken
        internal const float Gap = 0.6f;                                        // the clamp waits that far above it
        private const float Wait = Reach - Gap;
        /// <summary>The grab point's bar, raised, from the drone's origin: what the clamp holds.</summary>
        internal static readonly Vector3 Grip = GrabPoint.At + new Vector3(0f, GrabPoint.High, 0f);

        // as in tools/arm_model.py
        private static readonly Vector3 RamTop = new Vector3(0.27f, 2.82f, -0.2f);
        private static readonly Vector3 Head = new Vector3(0f, 0.40f, 0f), Jaw = new Vector3(0f, 0.17f, 0.075f), JackTop = new Vector3(0f, 0.32f, 0.105f), JackAt = new Vector3(0f, 0.10f, 0.135f);
        private const float RamAt = 1.8f, Folded = 3.90f, Extended = 6.54f, JawsOpen = 52f;

        private const float LowerTime = 3f, ReachTime = 1.5f, CloseTime = 0.45f, SettleTime = 1f, FoldTime = 2.2f, RaiseTime = 4.4f, RetractTime = 2.8f;

        public Transform Boom = null!, Stage = null!, Wrist = null!, Clamp = null!;
        public Transform[] Barrels = new Transform[0], Rods = new Transform[0], Jaws = new Transform[0], Jacks = new Transform[0], JackRods = new Transform[0];
        public bool Pod;                                                        // in a wing pod, not a drop bay
        public Vector3 Pivot;                                                   // the boom's hinge

        private Hardpoint _hardpoint = null!;
        private MountedUnit _unit = null!;
        private GrabPoint _grab = null!;
        private GrabPoint? _on;                                                      // the grab point of the drone below it
        private Vector3 _stowed;                                                // the mount's place beside its drone
        private float _t, _depth, _from;                                        // seconds in this phase; how far down it is, and was when the phase began
        private float _jaws;                                                    // 0 shut .. 1 open
        private Vector3 _aside;                                                 // how far off its mark the drone is, and the clamp with it
        private readonly Swing _swing = new Swing();
        private Vector3 _v, _pull, _mean;                                       // the arm's velocity, how that changes (its own frame), and what of it is steady
        private float _worn;                                                    // 0..1: how far the clamp has turned to the drone's own attitude
        private readonly List<Wing> _wings = new List<Wing>();

        internal Phase Now { get; private set; }
        internal bool Out => Now != Phase.Stowed;
        /// <summary>A drone is in the bay, or hangs in the clamp; and that one's wings are on the move.</summary>
        internal bool Aboard => _unit != null && _unit.gameObject.activeSelf;
        internal bool Folding => Now == Phase.Carrying && _t > SettleTime && _t < SettleTime + FoldTime + 0.15f;
        /// <summary>Down, or within the last bit to the drone: one may come up under it.</summary>
        internal bool Ready => (Now == Phase.Lowering || Now == Phase.Down || Now == Phase.Closing) && _depth >= Wait - 0.02f;
        /// <summary>The jaws are shut on the bar.</summary>
        internal bool Closed => Now == Phase.Closing && _t >= ReachTime + CloseTime;
        /// <summary>How far off its mark the last drone was when the clamp had it (m).</summary>
        internal float LastMiss { get; private set; }
        /// <summary>The clamp, in the world, and how far its jaws are open (the self-test looks).</summary>
        internal Vector3 ClampAt => Clamp.position;
        internal float Open => _jaws;
        /// <summary>How the drone hangs in the clamp at this moment, off its place (m, degrees), and how far down.</summary>
        internal (Vector3 shift, Vector3 tilt, float depth) Hanging => (_swing.Shift * Loose(_depth), _swing.Tilt * Loose(_depth), _depth);
        /// <summary>From the mount's own frame to the world, if it didn't swing (the self-test compares).</summary>
        internal Matrix4x4 Resting
        {
            get
            {
                Place(_unit, out var lie);
                return transform.parent.localToWorldMatrix * Matrix4x4.TRS(_stowed + GripAt(_depth) - lie * Grip - lie * Vector3.up * _unit.definition.spawnOffset.y, lie, _unit.transform.localScale);
            }
        }
        /// <summary>Free to swing below the bay, held between its doors.</summary>
        private static float Loose(float depth) => Mathf.SmoothStep(0f, 1f, (depth - 1.3f) / 2.3f);

        /// <summary>The drone's place in the bay (its origin), and how it lies there.</summary>
        internal static Vector3 Place(MountedUnit unit, out Quaternion turn)
        {
            turn = Quaternion.Euler((Vector3)AccessTools.Field(typeof(MountedUnit), "angle").GetValue(unit));
            return turn * Vector3.up * unit.definition.spawnOffset.y;
        }

        /// <summary>Where the bar is when the drone is that far down.</summary>
        private Vector3 GripAt(float depth) => Place(_unit, out var lie) + lie * Grip + Vector3.down * depth;

        internal void Attach(Hardpoint hardpoint, MountedUnit unit)
        {
            _hardpoint = hardpoint;
            _unit = unit;
            _stowed = unit.transform.localPosition;
            transform.SetParent(unit.transform.parent, false);
            transform.localPosition = _stowed;
            transform.localRotation = Quaternion.identity;
            _grab = GrabPoint.Fit(unit.transform, Vector3.up * unit.definition.spawnOffset.y);
            Pose(GripAt(0f), Quaternion.identity);
            BaySound.Fit(this, hardpoint);
        }

        /// <summary>Where the drone's origin is to be when the clamp takes it, and its attitude, in the world.</summary>
        internal void CatchPoint(out Vector3 at, out Quaternion turn)
        {
            var place = Place(_unit, out turn) + Vector3.down * Reach;
            at = transform.TransformPoint(place);
            turn = transform.rotation * turn;
        }

        internal void Lower() { if (Now == Phase.Stowed || (Now == Phase.Raising && !_unit.gameObject.activeSelf)) Go(Phase.Lowering); }
        internal void PutAway() { if (Now == Phase.Lowering || Now == Phase.Down || Now == Phase.Closing) Go(Phase.Raising); }

        /// <summary>The drone holds still below: down to it, and shut.</summary>
        internal void Close(Unit? drone)
        {
            if (Now != Phase.Down && Now != Phase.Lowering) return;
            _on = drone != null ? drone.GetComponentInChildren<GrabPoint>(true) : null;
            Go(Phase.Closing);
        }

        /// <summary>Not this time: jaws open, and up out of its way.</summary>
        internal void LetGo() { if (Now == Phase.Closing) Go(Phase.Lowering); }

        /// <summary>The Mercator and the drones are both flown on this machine: then the drone is where it should be to a hand's breadth.</summary>
        private bool Here => Deck.Server && _hardpoint.part != null && _hardpoint.part.parentUnit != null && _hardpoint.part.parentUnit.LocalSim;
        private Vector3 _drawnAt;
        private Quaternion _drawnTurn;
        private int _drawn = -9;

        /// <summary>Just before a picture: where the drone is drawn, from here.</summary>
        internal void Drawn()
        {
            if (Now != Phase.Closing || _on == null || _on.transform.parent == null) return;
            var d = _on.transform.parent;
            (_drawnAt, _drawnTurn, _drawn) = (transform.InverseTransformPoint(d.position), Quaternion.Inverse(transform.rotation) * d.rotation, Time.frameCount);
        }

        /// <summary>The jaws are shut: from here on it is the bay's own (folding) drone, shown where the real one was.</summary>
        internal void Catch(Vector3 at, Quaternion turn)
        {
            // of two aircraft that aren't both flown on this machine, one may be a step ahead of the other between two pictures: as they were drawn
            if (!Here && Time.frameCount - _drawn < 4) (at, turn) = (transform.TransformPoint(_drawnAt), transform.rotation * _drawnTurn);
            Place(_unit, out var lie);
            _aside = Vector3.ClampMagnitude(transform.InverseTransformPoint(at + turn * Grip) - GripAt(Reach), Here ? 0.6f : 1.5f);
            LastMiss = (transform.InverseTransformPoint(at + turn * Grip) - GripAt(Reach)).magnitude;
            var tilt = Quaternion.RotateTowards(Quaternion.identity, Quaternion.Inverse(transform.rotation) * turn * Quaternion.Inverse(lie), 8f).eulerAngles;
            _swing.Start(_aside, new Vector3(Mathf.DeltaAngle(0f, tilt.x), Mathf.DeltaAngle(0f, tilt.y), Mathf.DeltaAngle(0f, tilt.z)));
            // the arm takes the weight: its nose dips, and it starts to rock
            _swing.Kick(new Vector3(Random.Range(-0.05f, 0.05f), -0.3f, -0.15f), new Vector3(Random.Range(13f, 16f), Random.Range(-2f, 2f), (Random.value < 0.5f ? -1f : 1f) * Random.Range(3f, 5f)));
            _worn = 0f;
            _depth = Reach;
            _jaws = 0f;
            _grab.Set(true, instant: true);
            _unit.gameObject.SetActive(true);
            Go(Phase.Carrying);
            Update();
        }

        /// <summary>At once as it is with the drone aboard and the arm folded.</summary>
        private void PutInPlace()
        {
            _tuck = 0f;
            Show(Place(_unit, out var lie), lie, 0f, 0f);
            _grab.Set(false, delay: 3f);                                        // the bay's own locks hold it now
        }

        private void Go(Phase phase) { Now = phase; _t = 0f; _from = _depth; }

        private void Update()
        {
            if (_unit == null || _hardpoint == null) { Destroy(gameObject); return; }
            bool aboard = Aboard;
            if (Now == Phase.Stowed)
            {
                if (Work(aboard ? 1f : 0f)) Pose(GripAt(0f), Quaternion.identity);                   // open again once the drone is locked in, so its mast can lie down
                return;
            }
            _t += Time.deltaTime;
            _hardpoint.SpringOpenBayDoors();
            if (Now == Phase.Carrying) { Carry(); return; }
            // empty it only trembles a little, and not at all when it reaches for a drone
            _swing.Step(Time.deltaTime, aboard ? 1f : 0.3f, aboard ? Sag : 0f, aboard ? _pull - _mean : Vector3.zero);
            switch (Now)
            {
                case Phase.Lowering:                                            // once the doors, or its own jaws, are out of the way
                    float after = _from > 0.1f ? 0.45f : 1f, time = Mathf.Max(0.9f, LowerTime * Mathf.Abs(Wait - _from) / Wait);
                    _depth = Mathf.Lerp(_from, Wait, Mathf.SmoothStep(0f, 1f, (_t - after) / time));
                    if (_t >= after + time) Go(Phase.Down);
                    break;
                case Phase.Closing:
                    _depth = Mathf.Lerp(_from, Reach, Mathf.SmoothStep(0f, 1f, _t / ReachTime));
                    break;
                case Phase.Raising:
                    _depth = Mathf.Lerp(_from, 0f, Mathf.SmoothStep(0f, 1f, _t / (aboard ? RaiseTime : RetractTime)));
                    if (_depth <= 0f) { if (aboard) PutInPlace(); _aside = Vector3.zero; Go(Phase.Stowed); }
                    break;
            }
            // the clamp goes where the drone is, not the drone where the clamp is
            var to = Now == Phase.Closing && _on != null ? Vector3.ClampMagnitude(transform.InverseTransformPoint(_on.Bar) - GripAt(Reach), Here ? 0.35f : 1.5f) : Vector3.zero;
            float soon = Now == Phase.Closing ? 12f * Mathf.Clamp01(_t / (0.7f * ReachTime)) : 2.5f;
            _aside = Vector3.Lerp(_aside, to, 1f - Mathf.Exp(-soon * Time.deltaTime));
            Work(Now == Phase.Down || (Now == Phase.Lowering && _depth > 0.5f * Wait) || (Now == Phase.Closing && _t < ReachTime) ? 1f : 0f);
            if (aboard && Now == Phase.Raising) { Hang(0f, 0f); return; }
            float free = Loose(_depth) * (Now == Phase.Closing ? 1f - Mathf.SmoothStep(0f, 1f, _t / (0.5f * ReachTime)) : 1f);
            Pose(GripAt(_depth) + _aside + _swing.Shift * free, Turned(_swing.Tilt * (1.5f * free), 1f));
        }

        private const float FoldedFor = 0.4f, Tuck = 2.5f, Wide = 8f;            // seconds before the hoist starts; degrees its wings, and the bay's doors, make room
        private float _tuck, _wide;
        private const float Sag = 0.07f;                                        // the arm gives that much under the drone (m)

        /// <summary>How the Mercator's own movement tugs at what hangs from it.</summary>
        private void FixedUpdate()
        {
            var rb = _hardpoint?.part != null ? _hardpoint.part.rb : null;
            if (!Out || rb == null) { _v = Vector3.zero; return; }
            var v = rb.linearVelocity;
            if (_v == Vector3.zero) { _v = v; _pull = _mean = transform.InverseTransformDirection(-Physics.gravity); }
            var now = transform.InverseTransformDirection(Vector3.ClampMagnitude((v - _v) / Time.fixedDeltaTime, 30f) - Physics.gravity);
            _v = v;
            _pull = Vector3.Lerp(_pull, now, 5f * Time.fixedDeltaTime);
            _mean = Vector3.Lerp(_mean, _pull, 0.4f * Time.fixedDeltaTime);
        }

        /// <summary>
        /// The drop bay's doors stand a little further open while the arm works, and their hinges carry them a little outwards:
        /// hanging straight down they leave less room than the folded drone is wide (2.85 m for 2.94), and up at the hinges, where
        /// the doors are thick, opening them further doesn't help. The game sets them only while they move, so this is on top of it.
        /// </summary>
        private void LateUpdate()
        {
            if (Pod || _hardpoint == null) return;
            bool open = Out && _hardpoint.bayDoors.All(d => d == null || d.IsOpen());
            if (!open && _wide == 0f) return;
            _wide = Mathf.MoveTowards(_wide, open ? 1f : 0f, Time.deltaTime / 0.8f);
            foreach (var d in _hardpoint.bayDoors)
            {
                if (d == null || d.GetType() != typeof(BayDoor)) continue;
                float more = Mathf.SmoothStep(0f, 1f, _wide);
                var shut = BaseAngle(d);
                d.transform.localEulerAngles = new Vector3(shut.x, shut.y, OpenAmount(d) * HingeAngle(d) + Mathf.Sign(HingeAngle(d)) * Wide * more);
                if (!_hinges.TryGetValue(d, out var home)) _hinges[d] = home = d.transform.localPosition;
                var frame = d.transform.parent;
                float side = Mathf.Sign(transform.parent.InverseTransformPoint(frame.TransformPoint(home)).x);
                d.transform.localPosition = home + frame.InverseTransformVector(transform.parent.right * (side * Outwards * more));
            }
        }

        private void OnDisable()
        {
            foreach (var h in _hinges) if (h.Key != null) h.Key.transform.localPosition = h.Value;
            _wide = 0f;
        }

        private const float Outwards = 0.065f;                                  // m
        private readonly Dictionary<BayDoor, Vector3> _hinges = new Dictionary<BayDoor, Vector3>();

        private static readonly AccessTools.FieldRef<BayDoor, Vector3> BaseAngle = AccessTools.FieldRefAccess<BayDoor, Vector3>("baseAngle");
        private static readonly AccessTools.FieldRef<BayDoor, float> HingeAngle = AccessTools.FieldRefAccess<BayDoor, float>("hingeAngle"), OpenAmount = AccessTools.FieldRefAccess<BayDoor, float>("openAmount");

        private static Quaternion Turned(Vector3 tilt, float pitch) => Quaternion.Euler(tilt.x * pitch, tilt.y, tilt.z);

        /// <summary>The drone on the arm as it swings: it turns about the bar in the jaws; the clamp hangs almost still, and nods a little on its pin.</summary>
        private void Hang(float left, float right)
        {
            Place(_unit, out var lie);
            float free = Loose(_depth);
            _worn = Mathf.MoveTowards(_worn, 1f, Time.deltaTime / 0.35f);
            var bar = GripAt(_depth) + _swing.Shift * free;
            var turn = Turned(_swing.Tilt * free, 1f) * lie;
            // between the doors its wings are drawn in a little further than they lie in the bay: they would scrape along them
            float since = Now == Phase.Raising ? _t + FoldedFor : _t - SettleTime - FoldTime;
            _tuck = Tuck * Mathf.SmoothStep(0f, 1f, since / 0.6f) * Mathf.SmoothStep(0f, 1f, _depth / 0.8f);
            Show(bar - turn * Grip, turn, left, right);
            Pose(bar, Turned(_swing.Tilt * (free * _worn), 0.12f));
        }

        /// <summary>The jaws towards open or shut; whether they moved.</summary>
        private bool Work(float to)
        {
            if (_jaws == to) return false;
            _jaws = Mathf.MoveTowards(_jaws, to, Time.deltaTime / CloseTime);
            return true;
        }

        /// <summary>In the clamp: the arm takes the weight, the drone rocks, and the wings fold, one a little before the other.</summary>
        private void Carry()
        {
            float Spread(float late) => 1f - Mathf.SmoothStep(0f, 1f, (_t - SettleTime - late) / FoldTime);
            float left = Spread(0f), right = Spread(0.15f);
            _swing.Step(Time.deltaTime, 1f, Sag * Mathf.Clamp01(_t / 0.4f), _pull - _mean);
            Hang(left, right);
            if (_t > SettleTime + FoldTime + FoldedFor)
            {
                _aside = Vector3.zero;
                _swing.Kick(new Vector3(0f, -0.15f, 0.1f), new Vector3(_swing.Tilt.x < 0f ? 6f : -6f, 0f, 0f));       // the hoist's tug sets it rocking again
                Go(Phase.Raising);
            }
        }

        private void Show(Vector3 drone, Quaternion turn, float left, float right)
        {
            _unit.transform.localRotation = turn;
            _unit.transform.localPosition = _stowed + drone - turn * Vector3.up * _unit.definition.spawnOffset.y;
            Fold(left, right);
        }

        /// <summary>The arm from its hinge to the bar; the clamp hangs level, or as it is turned.</summary>
        private void Pose(Vector3 bar, Quaternion hang)
        {
            var end = bar + hang * Head;
            var dir = end - Pivot;
            float length = dir.magnitude;
            dir /= length;
            var along = Quaternion.LookRotation(dir, Vector3.up);
            Boom.localPosition = Pivot;
            Stage.localPosition = Pivot + dir * Mathf.LerpUnclamped(0.3f, 2.6f, Mathf.InverseLerp(Folded, Extended, length));
            Wrist.localPosition = end;
            Boom.localRotation = Stage.localRotation = along;
            Wrist.localRotation = Quaternion.LookRotation(dir, hang * Vector3.up);
            Clamp.localPosition = bar;
            Clamp.localRotation = hang;
            var swing = Quaternion.Euler(-JawsOpen * _jaws, 0f, 0f);
            for (int i = 0; i < Jaws.Length; i++)
            {
                var half = hang * Quaternion.Euler(0f, 180f * i, 0f);                 // the front one, and the same turned round
                Vector3 held = Jaw + swing * (JackAt - Jaw);
                var jack = half * Quaternion.LookRotation(held - JackTop, Vector3.forward);
                Jaws[i].localPosition = bar + half * Jaw;
                Jaws[i].localRotation = half * swing;
                Jacks[i].localPosition = bar + half * JackTop;
                JackRods[i].localPosition = bar + half * held;
                Jacks[i].localRotation = JackRods[i].localRotation = jack;
            }
            for (int i = 0; i < Barrels.Length; i++)
            {
                float side = i == 0 ? -1f : 1f;
                var top = new Vector3(side * RamTop.x, RamTop.y, RamTop.z);
                var bottom = Pivot + dir * RamAt + new Vector3(side * RamTop.x, 0f, 0f);
                var ram = Quaternion.LookRotation(bottom - top, Vector3.up);
                Barrels[i].localPosition = top;
                Rods[i].localPosition = bottom;
                Barrels[i].localRotation = Rods[i].localRotation = ram;
            }
        }

        // ---------- the wings of the drone in the bay ----------

        private sealed class Wing { public Vector3 At, Axis; public float Folded, Spread; public readonly List<(Transform t, Vector3 p, Quaternion r)> Parts = new List<(Transform, Vector3, Quaternion)>(); }

        /// <summary>0 folded up as it lies in the bay, 1 spread as it flies: turned about the drone's own wing hinges.</summary>
        private void Fold(float left, float right)
        {
            if (_wings.Count == 0) FindWings();
            foreach (var w in _wings)
            {
                var turn = Quaternion.AngleAxis(Mathf.Lerp(w.Folded, w.Spread, w.At.x < 0f ? left : right) + Mathf.Sign(w.Folded - w.Spread) * _tuck, w.Axis);
                foreach (var (t, p, r) in w.Parts) { if (t == null) continue; t.localPosition = w.At + turn * (p - w.At); t.localRotation = turn * r; }
            }
        }

        private void FindWings()
        {
            var prefab = _unit.definition.unitPrefab;
            var up = Vector3.up * _unit.definition.spawnOffset.y;
            foreach (var f in prefab.GetComponentsInChildren<FoldingWing>(true))
            {
                T Get<T>(string field) => (T)AccessTools.Field(typeof(FoldingWing), field).GetValue(f);
                var part = Get<AeroPart>("part");
                var anchor = Get<Transform>("anchor");
                if (part == null || anchor == null) continue;
                var w = new Wing { At = prefab.transform.InverseTransformPoint(anchor.position) + up, Axis = prefab.transform.InverseTransformDirection(anchor.forward), Folded = Get<float>("minAngle"), Spread = Get<float>("maxAngle") };
                var names = new HashSet<string>(part.GetComponentsInChildren<MeshFilter>(true).Select(m => m.name));
                foreach (Transform t in _unit.transform) if (names.Contains(t.name)) w.Parts.Add((t, t.localPosition, t.localRotation));
                _wings.Add(w);
            }
        }

        // ---------- the model ----------

        /// <summary>One arm on the shelf, to copy into each bay, or each pod: there it is hinged a little lower, under the sloping roof.</summary>
        internal static GameObject Make(Transform shelf, bool pod)
        {
            var root = new GameObject("Arrestor arm") { layer = PhysicsLayers.CockpitAndExternal };
            root.transform.SetParent(shelf, false);
            var arm = root.AddComponent<RecoveryArm>();
            Transform[] Two(string name) => new[] { Model.Piece(name, root.transform), Model.Piece(name, root.transform) };
            Model.Piece(pod ? "pod_beam" : "beam", root.transform);
            arm.Pod = pod;
            arm.Pivot = new Vector3(0f, pod ? 2.42f : 2.6f, 3.6f);
            arm.Boom = Model.Piece("boom", root.transform);
            arm.Stage = Model.Piece("stage", root.transform);
            arm.Wrist = Model.Piece("wrist", root.transform);
            arm.Clamp = Model.Piece("head", root.transform);
            (arm.Jaws, arm.Jacks, arm.JackRods, arm.Barrels, arm.Rods) = (Two("jaw"), Two("jack"), Two("jackrod"), Two("barrel"), Two("rod"));
            return root;
        }
    }
}
