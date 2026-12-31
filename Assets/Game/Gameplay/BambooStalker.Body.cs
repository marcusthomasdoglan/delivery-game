using System;
using System.Collections.Generic;
using DeliveryGame.Shared;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryGame.Gameplay
{
    // Eight stepping legs, a body in the leaves and a face that moves (BambooStalker.Face.cs). Nothing here is sent over the network:
    // each machine works it out from where the host says the stalker is and what it is doing.
    public sealed partial class BambooStalker
    {
        [Header("Looks")]
        [Tooltip("Belly down, facing +Z, origin where the legs meet. Without one a plain stand-in is shown.")]
        [SerializeField] private GameObject bodyModel = null;
        [Tooltip("The rear half. Its origin is the waist, it points backwards along -Z.")]
        [SerializeField] private GameObject abdomenModel = null;
        [SerializeField] private Material dark = null, silkSkin = null;
        [SerializeField, Range(0, 1)] private float loudness = .8f;

        private const float BodyHeight = 13.2f;
        // Direction from the front and distance of each foot. Uneven, because bamboo does not grow in a ring.
        private static readonly Vector2[] Stance = {
            new Vector2(27, 5.2f), new Vector2(66, 4.5f), new Vector2(103, 4.8f), new Vector2(138, 5.5f),
            new Vector2(-134, 5), new Vector2(-100, 4.4f), new Vector2(-61, 5.4f), new Vector2(-25, 4.7f) };
        // The ends of the eight stumps under the front half and the way they point, in the same order. One leg grows out of each.
        private static readonly Vector3[] Sockets = {
            new Vector3(1.5f, -.7f, .03f), new Vector3(1.55f, -.7f, -.58f), new Vector3(1.47f, -.72f, -1.18f), new Vector3(1.17f, -.75f, -1.8f),
            new Vector3(-1.17f, -.75f, -1.8f), new Vector3(-1.47f, -.72f, -1.18f), new Vector3(-1.55f, -.7f, -.58f), new Vector3(-1.5f, -.7f, .03f) };
        // Where the rear half hangs on. A spider is two bodies on a thin waist, and all the legs belong to the front one.
        private static readonly Vector3 Waist = new Vector3(0, .3f, -2.1f);
        private static readonly Vector3[] Opening = {
            new Vector3(.75f, -.25f, .5f), new Vector3(.95f, -.25f, .15f), new Vector3(.95f, -.25f, -.25f), new Vector3(.75f, -.25f, -.6f),
            new Vector3(-.75f, -.25f, -.6f), new Vector3(-.95f, -.25f, -.25f), new Vector3(-.95f, -.25f, .15f), new Vector3(-.75f, -.25f, .5f) };
        private const float CoxaInside = .35f, CoxaOutside = .5f;
        // Metres. The knees stand higher than the body and further out, the ankles above a player's head.
        private const float FemurLength = 4.4f, TibiaLength = 11.8f, AnkleHeight = 2.7f;

        private sealed class Leg
        {
            public Transform Femur, Knee, Tibia, Ankle, Tarsus, Claw;
            public CapsuleCollider Solid;
            public Vector3 Rest, Hip, Foot, From, To;
            public float Femoral, Step = 1, Seconds, Raise;
        }
        private readonly List<Leg> legs = new List<Leg>();
        private readonly List<Renderer> grown = new List<Renderer>();
        private static readonly Mesh[] femurs = new Mesh[2], tibias = new Mesh[3], tarsi = new Mesh[2]; private static Mesh coxa, hipJoint, knee, ankle, claw;
        private static readonly Collider[] touching = new Collider[16];
        private static AudioClip creak, knock, whoosh;
        private Transform visual, trunk, abdomen;
        private Quaternion trail = Quaternion.identity;
        private Mesh silk; private MeshRenderer silkRenderer;
        private AudioSource voice, feet;
        private Mood shown; private float shownFor;
        private Vector3 lastRoot, pace, sway, tip, tipFrom;
        private float reach, lean, alert, dip, dipSpeed;
        private Vector2 tilt; private float spread = 1, prop, spin, lastYaw;
        private readonly int[] turns = new int[8]; private readonly float[] behind = new float[8];
        // How far the worst foot is from where it belongs and how much its shin is stretched, for the tests.
        internal Vector2 Strain { get { var worst = Vector2.zero; foreach (var leg in legs) worst = Vector2.Max(worst, new Vector2(Flat(leg.Foot - Home(leg)), Mathf.Abs(leg.Tibia.localScale.y - 1))); return worst; } }

        // Where the eyes are. Fixed to where the host says it stands, so that it does not depend on the animation.
        internal Vector3 Observer => transform.position + Vector3.up * (BodyHeight - 1.1f) + transform.forward * 1.3f;
        // Jaws, mouth and eyes are under the front end and look down.
        internal Vector3 Mouth => trunk != null ? trunk.TransformPoint(new Vector3(0, -.75f, .55f)) : Observer;
        // What a caught player hangs from and looks at.
        internal Vector3 Grip => tip;
        internal Vector3 Stare => trunk != null ? trunk.TransformPoint(new Vector3(0, -1.1f, .8f)) : Observer;
        internal bool Settled { get { foreach (var leg in legs) if (leg.Step < 1 || leg.Raise > .01f) return false; return shown == Mood.Statue; } }
        // For the play tests: what keeps it from standing still.
        internal string Restless() { string text = shown.ToString(); for (int i = 0; i < legs.Count; i++) if (legs[i].Step < 1 || legs[i].Raise > .01f) text += FormattableString.Invariant($" leg {i} step {legs[i].Step:F2} raise {legs[i].Raise:F2} from home {Flat(legs[i].To - Home(legs[i])):F2} from place {Flat(legs[i].To - Plant(Home(legs[i]))):F2}"); return text; }
        internal IEnumerable<Vector3> Feet { get { foreach (var leg in legs) yield return leg.Foot; } }
        internal float FootLift { get { float most = 0; foreach (var leg in legs) most = Mathf.Max(most, leg.Foot.y - Ground(leg.Foot)); return most; } }

        private void Build()
        {
            if (claw == null)
            {
                for (int i = 0; i < femurs.Length; i++) femurs[i] = StalkerLimbs.Limb("StalkerFemur", FemurLength, new Vector3(.2f, .31f, .17f), .5f, .8f, 60 + i, 30, .5f + i * .3f, 2, .2f);
                for (int i = 0; i < tibias.Length; i++) tibias[i] = StalkerLimbs.Limb("StalkerTibia", TibiaLength, new Vector3(.18f, .205f, .095f), .55f, .66f, 40 + i, 16, .36f + i * .07f);
                for (int i = 0; i < tarsi.Length; i++) tarsi[i] = StalkerLimbs.Limb("StalkerTarsus", AnkleHeight, new Vector3(.095f, .145f, .06f), .11f, .5f, 50 + i, 44, 0, .55f);
                knee = StalkerLimbs.Knuckle("StalkerKnee", .215f, 1.05f, 1, StalkerLimbs.Shell); ankle = StalkerLimbs.Knuckle("StalkerAnkle", .125f, .5f, 2, StalkerLimbs.Dark);
                coxa = StalkerLimbs.Limb("StalkerCoxa", CoxaInside + CoxaOutside, new Vector3(.27f, .29f, .23f), 0, .3f, 70, 40, 0, 0); hipJoint = StalkerLimbs.Knuckle("StalkerHip", .26f, .56f, 3, StalkerLimbs.Dark);
                claw = StalkerLimbs.Claw();
            }
            visual = new GameObject("StalkerVisual").transform; visual.SetParent(transform, false);
            trunk = new GameObject("Trunk").transform; trunk.SetParent(visual, false);
            if (bodyModel != null) RigFace(Instantiate(bodyModel, trunk, false));
            else
            {
                var stand = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(stand.GetComponent<Collider>());
                stand.transform.SetParent(trunk, false); stand.transform.localScale = new Vector3(4, 1.7f, 5);
                if (dark != null) stand.GetComponent<Renderer>().sharedMaterial = dark;
            }
            abdomen = new GameObject("Abdomen").transform; abdomen.SetParent(trunk, false); abdomen.localPosition = Waist; trail = transform.rotation;
            if (abdomenModel != null) Instantiate(abdomenModel, abdomen, false);
            for (int i = 0; i < Stance.Length; i++)
            {
                var way = Quaternion.Euler(0, Stance[i].x, 0) * Vector3.forward;
                var open = Opening[i].normalized; var level = Quaternion.LookRotation(Vector3.Cross(Vector3.up, open), open);
                var leg = new Leg { Rest = way * Stance[i].y, Hip = Sockets[i] + open * CoxaOutside, Femoral = 1 + .09f * Mathf.Sin(i * 2.4f) };
                leg.Femur = Grown("Femur", femurs[i % 2]); leg.Tibia = Grown("Tibia", tibias[i % 3]); leg.Tarsus = Grown("Tarsus", tarsi[i % 2]);
                // The first joint sits in its hole and fills it. It never moves against the body.
                var root = Grown("Coxa", coxa); root.SetParent(trunk, false); root.localPosition = Sockets[i] - open * CoxaInside; root.localRotation = level;
                var joint = Grown("Hip", hipJoint); joint.SetParent(trunk, false); joint.localPosition = leg.Hip; joint.localRotation = level;
                leg.Knee = Grown("Knee", knee); leg.Ankle = Grown("Ankle", ankle); leg.Claw = Grown("Claw", claw);
                leg.Solid = leg.Tarsus.gameObject.AddComponent<CapsuleCollider>();
                leg.Solid.radius = .14f; leg.Solid.height = AnkleHeight; leg.Solid.center = Vector3.up * (AnkleHeight * .5f); leg.Solid.enabled = false;
                leg.Foot = leg.From = leg.To = Plant(transform.TransformPoint(leg.Rest));
                legs.Add(leg);
            }
            silk = new Mesh { name = "StalkerSilk" }; silk.MarkDynamic();
            var line = new GameObject("Silk"); line.transform.SetParent(visual, false);
            line.AddComponent<MeshFilter>().sharedMesh = silk;
            silkRenderer = line.AddComponent<MeshRenderer>(); silkRenderer.sharedMaterial = silkSkin; silkRenderer.enabled = false;
            voice = Speaker(trunk, 5, 70); feet = Speaker(transform, 4, 55);
            if (creak == null) { creak = Creak(); knock = Knock(); whoosh = Whoosh(); }
            lastRoot = transform.position; shown = Mood.Statue; tip = Observer;
            Pose(0);
        }
        private void TearDown()
        {
            if (visual != null) Destroy(visual.gameObject);
            if (voice != null) Destroy(voice); if (feet != null) Destroy(feet);
            if (silk != null) Destroy(silk);
            visual = trunk = null; legs.Clear(); grown.Clear();
        }
        private Transform Grown(string name, Mesh mesh)
        {
            var go = new GameObject(name); go.transform.SetParent(visual, false); go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var look = go.AddComponent<MeshRenderer>(); look.lightProbeUsage = LightProbeUsage.Off; look.sharedMaterials = Skin(look); grown.Add(look);
            return go.transform;
        }
        private Material[] Skin(Renderer part) => new[] { BambooKit.Shell, BambooKit.Current[1], part.name == "Claw" ? dark : StalkerLimbs.Fur };

        private void LateUpdate()
        {
            if (!IsSpawned || visual == null) return;
            // A new map brings new bamboo. The legs always wear the colours of the groves.
            if (grown.Count > 0 && grown[0].sharedMaterial != BambooKit.Shell) foreach (var look in grown) look.sharedMaterials = Skin(look);
            float dt = Time.deltaTime;
            shownFor += dt;
            if (Current != shown) Changed(shown, Current);
            Pose(dt);
        }

        private void Changed(Mood before, Mood now)
        {
            shown = now; shownFor = 0; tipFrom = tip;
            if (now == Mood.Wake) voice.PlayOneShot(creak, loudness);
            else if (now == Mood.Lash) voice.PlayOneShot(whoosh, loudness);
            else if (now == Mood.Lift) { var prey = Find(act.Value.Prey); tipFrom = prey != null ? prey.transform.position + Vector3.up * prey.Chest : act.Value.At; }
            else if (now == Mood.Statue && before != Mood.Statue) voice.PlayOneShot(creak, loudness * .4f);
        }

        private void Pose(float dt)
        {
            var root = transform.position;
            if ((root - lastRoot).sqrMagnitude > 36) foreach (var leg in legs) { leg.Foot = leg.To = Plant(transform.TransformPoint(leg.Rest)); leg.Step = 1; }
            if (dt > 0) pace = Vector3.Lerp(pace, Vector3.ClampMagnitude((root - lastRoot) / dt, 8), 1 - Mathf.Exp(-8 * dt));
            float yaw = transform.eulerAngles.y; if (dt > 0) spin = Mathf.Lerp(spin, Mathf.Clamp(Mathf.DeltaAngle(lastYaw, yaw) / dt, -90, 90), 1 - Mathf.Exp(-8 * dt));
            lastRoot = root; lastYaw = yaw;
            Step(dt);

            // The body hangs between the feet that are on the ground. As a statue nothing at all moves.
            bool still = shown == Mood.Statue;
            // Its weight moves over the legs that stand, it dips when feet land and lies along the slope.
            Vector3 middle = Vector3.zero; float bears = 0, front = 0, rear = 0, rights = 0, lefts = 0;
            for (int i = 0; i < legs.Count; i++)
            {
                var leg = legs[i]; float load = leg.Step < 1 || leg.Raise > .1f ? .25f : 1; bears += load; middle += (leg.To - root) * load;
                if (i < 2 || i > 5) front += leg.To.y / 4; else rear += leg.To.y / 4; if (i < 4) rights += leg.To.y / 4; else lefts += leg.To.y / 4;
            }
            middle /= bears; middle.y = 0;
            dipSpeed += (-130 * dip - 11 * dipSpeed) * Mathf.Min(dt, .033f); dip += dipSpeed * Mathf.Min(dt, .033f); if (still && Mathf.Abs(dip) + Mathf.Abs(dipSpeed) < .002f) dip = dipSpeed = 0;
            var slope = still ? Vector2.zero : new Vector2(Mathf.Clamp(rear - front, -4, 4) * 4, Mathf.Clamp(rights - lefts, -4, 4) * 4);
            var wanted = still ? Vector3.zero : Vector3.ClampMagnitude(middle, 3) * .5f + Vector3.up * (Mathf.Sin(Time.time * 2.3f) * .12f - Crouch);
            float ease = 1 - Mathf.Exp(-3 * dt);
            sway = Vector3.Lerp(sway, wanted, ease); tilt = Vector2.Lerp(tilt, slope, ease);
            lean = Mathf.Lerp(lean, still || shown == Mood.Lift ? 0 : shown == Mood.Roam ? -4 : -20, ease); // Tips the face towards the prey.
            alert = Mathf.MoveTowards(alert, shown == Mood.Statue || shown == Mood.Roam ? 0 : 1, dt * 1.4f);
            trunk.SetPositionAndRotation(root + Vector3.up * (BodyHeight + dip) + sway, transform.rotation * Quaternion.Euler(lean + tilt.x + dip * 9, life * Mathf.Sin(Time.time * .9f) * 2, tilt.y + life * Mathf.Sin(Time.time * 1.7f) * 1.5f));

            // A leg folds only so far. While the feet are still close together the body stays higher.
            float need = 0; foreach (var leg in legs) if (leg.Step >= 1) need = Mathf.Max(need, -Room(leg, leg.Foot));
            prop = dt > 0 && need < prop ? Mathf.Lerp(prop, need, 1 - Mathf.Exp(-5 * dt)) : need; trunk.position += Vector3.up * prop;

            // The rear half follows a moment later, dips against the head and swells as it breathes.
            var after = trunk.rotation * Quaternion.Euler(-lean * .55f + (still ? 0 : Mathf.Sin(Time.time * 2.3f - .9f) * 2.5f), 0, 0);
            trail = dt > 0 ? Quaternion.Slerp(trail, after, 1 - Mathf.Exp(-(still ? 6 : 4) * dt)) : after;
            if (Quaternion.Angle(trail, after) > 28) trail = Quaternion.RotateTowards(after, trail, 28);
            if (still && Quaternion.Angle(trail, after) < .05f) trail = after;
            abdomen.rotation = trail; abdomen.localScale = Vector3.one * (1 + alert * .025f * Mathf.Sin(Time.time * 4.1f));

            bool solid = Settled;
            foreach (var leg in legs)
            {
                Bend(leg);
                if (leg.Solid.enabled != solid) leg.Solid.enabled = solid;
            }
            Face(dt);
            Silk(dt);
        }

        // Awake it is a spider: lower, wider, knees up. As a statue it stands tall and narrow like the canes around it.
        private float Crouch => shown == Mood.Roam ? .5f : shown == Mood.Wake ? 1.6f : shown == Mood.Hunt ? 2.8f : shown == Mood.Lash ? 3.2f : 2;
        private float Spread => shown == Mood.Statue || shown == Mood.Wake ? 1 : shown == Mood.Roam ? 1.15f : 2;

        // How much higher the foot could be before thigh and shin are folded completely.
        private float Room(Leg leg, Vector3 foot)
        {
            var hip = trunk.TransformPoint(leg.Hip); float least = TibiaLength - FemurLength * leg.Femoral + .45f, away = Mathf.Max(0, Flat(foot - hip) - .8f);
            return hip.y - foot.y - AnkleHeight - .15f - Mathf.Sqrt(Mathf.Max(0, least * least - away * away));
        }
        // Where a foot belongs, and how fast that place moves over the ground while the body walks and turns.
        private Vector3 Home(Leg leg) => transform.TransformPoint(leg.Rest * spread);
        private Vector3 Drift(Vector3 home) => Vector3.ClampMagnitude(pace + Vector3.Cross(Vector3.up * (spin * Mathf.Deg2Rad), home - transform.position), 11);

        // Hip to foot in one plane: the thigh rises to the knee, the shin comes down to the ankle, the foot leans out to the claws.
        private void Bend(Leg leg)
        {
            var hip = trunk.TransformPoint(leg.Hip); var out_ = leg.Foot - hip; out_.y = 0;
            out_ = out_.sqrMagnitude > .04f ? out_.normalized : (trunk.rotation * new Vector3(leg.Hip.x, 0, leg.Hip.z)).normalized;
            var side = Vector3.Cross(Vector3.up, out_).normalized;
            float lifted = Mathf.Clamp01(leg.Raise * .6f + (leg.Step < 1 ? Mathf.Sin(Mathf.PI * leg.Step) : 0));
            var heel = leg.Foot + Vector3.up * .2f;
            var ankleAt = heel + (Vector3.up - out_ * Mathf.Lerp(.16f, .42f, alert) + out_ * (lifted * .5f)).normalized * AnkleHeight;
            float a = FemurLength * leg.Femoral, b = TibiaLength; var span = ankleAt - hip; float d = span.magnitude;
            float open = Mathf.Acos(Mathf.Clamp((a * a + d * d - b * b) / (2 * a * d), -.94f, .97f)) * Mathf.Rad2Deg;
            var kneeAt = hip + Quaternion.AngleAxis(-open, side) * (span / d) * a;
            Segment(leg.Femur, hip, kneeAt, side, FemurLength); Segment(leg.Tibia, kneeAt, ankleAt, side, b); Segment(leg.Tarsus, ankleAt, heel, side, AnkleHeight);
            leg.Knee.SetPositionAndRotation(kneeAt, Quaternion.LookRotation(side, (kneeAt - hip).normalized + (ankleAt - kneeAt).normalized));
            leg.Ankle.SetPositionAndRotation(ankleAt, Quaternion.LookRotation(side, (ankleAt - kneeAt).normalized + (heel - ankleAt).normalized));
            // The claws grip the ground, spread when it is awake and hang down when the foot is up.
            leg.Claw.SetPositionAndRotation(leg.Foot + Vector3.up * .12f, Quaternion.AngleAxis(lifted * 48, side) * Quaternion.LookRotation(side, Vector3.up));
            leg.Claw.localScale = new Vector3(Mathf.Lerp(.75f, 1.1f, alert), 1, Mathf.Lerp(.5f, 1.15f, alert));
        }
        // The outer side of the part, its +X, faces up along the thigh and outwards along the shin.
        private static void Segment(Transform part, Vector3 from, Vector3 to, Vector3 side, float length)
        {
            var way = to - from; part.SetPositionAndRotation(from, Quaternion.LookRotation(side, way)); part.localScale = new Vector3(1, way.magnitude / length, 1);
        }

        private void Step(float dt)
        {
            bool still = shown == Mood.Statue || shown == Mood.Wake, fast = shown == Mood.Hunt || shown == Mood.Lash;
            float stride = still ? .06f : fast ? 1.9f : 1.25f, ahead = fast ? .3f : .4f;
            spread = still ? Spread : Mathf.MoveTowards(spread, Spread, dt * 1.1f);
            int lifted = 0; foreach (var leg in legs) if (leg.Step < 1) lifted++;
            // The foot that is furthest behind goes first. Neighbours take turns, unless one is about to be left behind.
            for (int i = 0; i < legs.Count; i++) { turns[i] = i; var at = Home(legs[i]); behind[i] = Flat(legs[i].Foot - at - Drift(at) * (fast ? .1f : .2f)); }
            System.Array.Sort(turns, (a, b) => behind[b].CompareTo(behind[a]));
            foreach (int i in turns)
            {
                var leg = legs[i];
                var home = Home(leg); var drift = Drift(home);
                if (leg.Step >= 1)
                {
                    bool beside = legs[(i + 1) % legs.Count].Step < 1 || legs[(i + legs.Count - 1) % legs.Count].Step < 1, urgent = behind[i] > stride * 1.6f;
                    // Beside a log or a rock its place is taken: a statue rests next to it instead of trying again for ever.
                    if (still && behind[i] >= stride && Flat(leg.Foot - Plant(home)) < stride) continue;
                    if (shown == Mood.Wake || behind[i] < stride || lifted >= (urgent ? 5 : fast ? 4 : 3) || (beside && !urgent)) continue;
                    leg.Seconds = fast ? Mathf.Lerp(.38f, .27f, pace.magnitude / 8) * (urgent ? .85f : 1) : .75f; leg.Step = 0; leg.From = leg.Foot; lifted++;
                    leg.To = Plant(still ? home : home + drift * (leg.Seconds + ahead));
                    continue;
                }
                leg.Step = Mathf.Min(1, leg.Step + dt / leg.Seconds);
                if (!still) leg.To = Vector3.Lerp(leg.To, Plant(home + drift * (leg.Seconds * (1 - leg.Step) + ahead)), 1 - Mathf.Exp(-6 * dt));
                float t = leg.Step, along = t * t * (3 - 2 * t);
                leg.Foot = Vector3.Lerp(leg.From, leg.To, along);
                leg.Foot += Vector3.up * (Mathf.Sin(Mathf.PI * Mathf.Sqrt(t)) * Mathf.Clamp(Room(leg, leg.Foot), .4f, fast ? 1.9f : 1.5f));
                if (t < 1) continue;
                leg.Foot = leg.To; dipSpeed -= fast ? .55f : .3f;
                feet.pitch = UnityEngine.Random.Range(.85f, 1.12f); feet.PlayOneShot(knock, loudness * (fast ? .75f : .45f));
            }
            // The scare: the cane beside you is slowly pulled out of the ground. When it lashes, the front legs go up.
            int first = -1;
            if (shown == Mood.Wake && Find(act.Value.Prey) is FirstPersonPlayer prey)
            {
                float best = float.MaxValue;
                for (int i = 0; i < legs.Count; i++) { float d = Flat(legs[i].To - prey.transform.position); if (d < best) { best = d; first = i; } }
            }
            for (int i = 0; i < legs.Count; i++)
            {
                var leg = legs[i]; if (leg.Step < 1) { leg.Raise = 0; continue; }
                float up = 0;
                if (i == first) up = Mathf.SmoothStep(0, 2.2f, shownFor / wakeSeconds) + Mathf.Sin(Time.time * 31) * .03f * Mathf.Clamp01(shownFor);
                else if (shown == Mood.Lash && (i == 0 || i == legs.Count - 1)) up = 2.4f;
                leg.Raise = Mathf.MoveTowards(leg.Raise, up, dt * (up > leg.Raise ? 9 : 6));
                leg.Foot = leg.To + Vector3.up * leg.Raise;
            }
        }
        // A little into the ground, and never inside a trunk or a rock.
        private Vector3 Plant(Vector3 p)
        {
            var center = transform.position;
            foreach (float k in new[] { 1, .8f, 1.2f, .6f })
            {
                var q = center + (p - center) * k; q.y = Ground(q);
                int count = Physics.OverlapSphereNonAlloc(q + Vector3.up * 1.2f, .3f, touching, ~0, QueryTriggerInteraction.Ignore); bool free = true;
                for (int i = 0; i < count; i++) free &= touching[i] is TerrainCollider || !Blocks(touching[i]);
                if (free) return q - Vector3.up * .12f;
            }
            p.y = Ground(p) - .12f; return p;
        }

        // ---------- sounds, all worked out here ----------
        private const int Rate = 44100;
        private static AudioSource Speaker(Transform at, float near, float far)
        {
            var s = at.gameObject.AddComponent<AudioSource>(); s.playOnAwake = false; s.spatialBlend = 1; s.dopplerLevel = 0;
            s.rolloffMode = AudioRolloffMode.Logarithmic; s.minDistance = near; s.maxDistance = far; return s;
        }
        private static AudioClip Clip(string name, float seconds, Func<float[], System.Random, float[]> fill)
        {
            var data = fill(new float[(int)(seconds * Rate)], new System.Random(7)); float peak = .001f;
            foreach (float f in data) peak = Mathf.Max(peak, Mathf.Abs(f));
            for (int i = 0; i < data.Length; i++) data[i] *= .9f / peak;
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false); clip.SetData(data, 0); return clip;
        }
        private static void Ring(float[] into, int at, float hertz, float decay, float loud)
        {
            for (int i = 0; at + i < into.Length && i < decay * 6 * Rate; i++)
                into[at + i] += loud * Mathf.Exp(-i / (decay * Rate)) * Mathf.Sin(2 * Mathf.PI * hertz * i / Rate);
        }
        // Wood under strain: small slips that come faster and faster, ringing a hollow cane.
        private static AudioClip Creak() => Clip("StalkerCreak", 1.7f, (d, r) =>
        {
            for (float t = .02f; t < 1.5f;)
            {
                float k = t / 1.5f, loud = Mathf.Sin(Mathf.PI * Mathf.Clamp01(k * .95f + .05f)) * (.5f + .5f * (float)r.NextDouble()); int at = (int)(t * Rate);
                Ring(d, at, 310 + 130 * k, .011f, loud); Ring(d, at, 790 + 260 * k, .006f, loud * .6f); Ring(d, at, 1730, .003f, loud * .35f);
                t += Mathf.Lerp(.052f, .014f, Mathf.Sin(k * Mathf.PI * .8f)) * (.7f + .6f * (float)r.NextDouble());
            }
            return d;
        });
        // A foot: a hollow knock, weight in the ground and leaves.
        private static AudioClip Knock() => Clip("StalkerStep", .5f, (d, r) =>
        {
            Ring(d, 0, 235, .035f, .8f); Ring(d, 0, 612, .018f, .45f); Ring(d, 0, 54, .085f, 1.1f); float low = 0;
            for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate; low += ((float)r.NextDouble() * 2 - 1 - low) * .25f; d[i] += low * .5f * Mathf.Exp(-t * 11) * Mathf.Clamp01(t * 60); }
            return d;
        });
        private static AudioClip Whoosh() => Clip("StalkerLash", .6f, (d, r) =>
        {
            float low = 0, band = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)d.Length, f = 2 * Mathf.Sin(Mathf.PI * Mathf.Lerp(350, 2600, t * t) / Rate);
                float high = (float)r.NextDouble() * 2 - 1 - low - .35f * band; band += f * high; low += f * band;
                d[i] = band * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Pow(t, 1.6f)), 2);
            }
            return d;
        });
    }
}
