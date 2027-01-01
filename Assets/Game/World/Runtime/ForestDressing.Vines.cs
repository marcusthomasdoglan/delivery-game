using System;
using System.Collections.Generic;
using DeliveryGame.Shared;
using UnityEngine;

namespace DeliveryGame.World
{
    // Nobody can swim, so the way over the river is a vine. Each crossing has a deck on poles on both banks, with a leaning
    // trunk to walk up, and a vine from a tree behind one deck to a tree behind the other. It hangs low enough over the decks
    // to be grabbed and high enough over the water for a boat to pass below somebody's feet.
    // The old bridge has lost its middle and is crossed the same way.
    public sealed partial class ForestDressing
    {
        internal const string VineDeck = "Vine deck", VineRamp = "Vine ramp";
        // All in metres. Back to front runs towards the water, with the water's edge at 0. The ramp comes in over the far corner, past the tree.
        private const float DeckBack = -2.2f, DeckFront = .85f, DeckNear = -1.35f, DeckFar = 2.95f, RampX = 2.6f, RampZ = -1.85f, RampStart = .75f, RampRadius = .68f, RampWide = .66f;
        // Above the deck: where the vine is tied, and the least that its lowest point keeps above the water.
        private const float KnotHeight = 3.05f, VineSag = .045f, VineRoom = 4.5f;
        private sealed class VineStand
        {
            public Vector3 Edge, Over; // The water's edge at the height of the water, and the way to the other bank.
            public float Deck, Length, Foot, Slant; // Heights above the water, how long the ramp is, and how far it turns away from the tree.
            public int Side, Tree = -1; // The ramp is on the right (1) or left (-1) of the vine, looking across.
            public bool Bridge;
            public Vector3 Knot;
            public Quaternion Turn => Quaternion.LookRotation(Over);
            public Vector3 At(float side, float up, float ahead) => Edge+Turn*new Vector3(side*Side,up,ahead);
            // A place on the ramp, so many metres down from the deck and to the side that faces the water.
            public Vector2 RampAt(float down, float aside = 0)
            {
                float x = Mathf.Sin(Slant*Mathf.Deg2Rad), z = Mathf.Cos(Slant*Mathf.Deg2Rad); down += RampStart; return new Vector2(RampX+x*down+z*aside,RampZ-z*down+x*aside);
            }
            public Vector3 Ramp(float down, float up, float aside = 0) { var p = RampAt(down,aside); return At(p.x,up,p.y); }
            public float Slope => (Deck-Foot)/Length;
        }
        private sealed class Crossing { public VineStand A, B; public Vector3[] Line; public Mesh Rope; }
        private readonly List<VineStand> vineStands = new List<VineStand>();
        private readonly List<Crossing> crossings = new List<Crossing>();
        private bool holding; // While the trees that carry the vines are planted.

        private void VineStands()
        {
            vineStands.Clear(); crossings.Clear();
            BridgeStands();
            if (s.VineCrossingSpacing > 0) BankStands();
            foreach (var c in crossings) { HoldVine(c.A); HoldVine(c.B); }
            foreach (var stand in vineStands) BuildStand(stand);
        }

        // One crossing for every stretch of river, at the place that is easiest to reach.
        private void BankStands()
        {
            var river = data.Rivers[0]; var line = river.Centerline; var points = line.Points; var along = new float[points.Count];
            for (int i = 1; i < points.Count; i++) along[i] = along[i-1]+LayoutGeometry.Distance(points[i-1],points[i]);
            var found = new List<float>();
            void Seek(float from, float to, float every, bool hard)
            {
                Crossing best = null; float score = float.MaxValue, at = 0, last = -1000; int window = 0; onRoute = hard;
                void Keep()
                {
                    if (best == null) return;
                    crossings.Add(best); vineStands.Add(best.A); vineStands.Add(best.B); found.Add(at); last = at; best = null; score = float.MaxValue;
                }
                for (int i = 3; i < points.Count-3; i++)
                {
                    if (along[i] < from || along[i] > to) continue;
                    int now = Mathf.FloorToInt((along[i]-from)/every); if (now != window) { Keep(); window = now; }
                    // A little wider where nothing better is near.
                    float wide = Mathf.Max(0,line.HalfAt(i)*2-s.VineReach); if (along[i]-last < every*.55f || wide > (hard ? 12 : 9)) continue;
                    var way = points[i+2]-points[i-2]; way.y = 0; way.Normalize();
                    foreach (float turn in hard ? new[] { 90f,78f,102f,66f,114f,54f,126f } : new[] { 90f,78f,102f })
                    {
                        var over = Quaternion.Euler(0,turn,0)*way;
                        var a = FindStand(points[i],-over,line.HalfAt(i),river.WaterLevel); if (a == null) continue;
                        var b = FindStand(points[i],over,line.HalfAt(i),river.WaterLevel); if (b == null) continue;
                        // Both decks at the same height, high enough for the vine to clear the boats.
                        float span = LayoutGeometry.Distance(a.Edge,b.Edge)+8, deck = Mathf.Max(Mathf.Max(a.Deck,b.Deck),VineRoom+VineSag*span-KnotHeight);
                        if (deck > s.VineDeckHeight+(hard ? 2.8f : 1.4f)) continue;
                        a.Deck = b.Deck = deck; if (!FindRamp(a) || !FindRamp(b)) continue;
                        float cost = Reached(a)+Reached(b)+span*.12f+wide*2+(a.Length+b.Length)*.15f+Mathf.Abs(turn-90)*.05f;
                        if (cost < score) { score = cost; best = new Crossing { A = a, B = b }; at = along[i]; }
                    }
                }
                Keep(); onRoute = false;
            }
            Seek(0,float.MaxValue,s.VineCrossingSpacing,false);
            // Where that leaves a long stretch without a way across, a harder place is better than none.
            foreach (var c in data.Crossings) if (owner.BridgeGap(c) > 0) { int near = 0; for (int i = 1; i < points.Count; i++) if (LayoutGeometry.Distance(points[i],c.Center) < LayoutGeometry.Distance(points[near],c.Center)) near = i; found.Add(along[near]); }
            found.Sort(); var all = found.ToArray();
            for (int i = 1; i < all.Length; i++) if (all[i]-all[i-1] > s.VineCrossingSpacing*2.4f) Seek(all[i-1]+s.VineCrossingSpacing*.6f,all[i]-s.VineCrossingSpacing*.6f,all[i]-all[i-1],true);
        }
        // Little for a ramp that starts on one of the easy ways through the forest, more the further off it is.
        private float Reached(VineStand stand) => Mathf.Clamp(owner.Plan.OpenAt(stand.Ramp(stand.Length+1,0)),-3,12);

        // Where somebody stands who wants to cross here.
        private static Vector3 Landing(VineStand stand) => stand.Bridge ? stand.At(0,0,-1.6f) : stand.Ramp(stand.Length+1.6f,0);

        private float Above(VineStand stand, float side, float ahead) { var p = stand.At(side,0,ahead); return GroundAt(p.x,p.z)-stand.Edge.y; }
        private float Above(VineStand stand, Vector2 p) => Above(stand,p.x,p.y);
        private VineStand FindStand(Vector3 middle, Vector3 away, float half, float level)
        {
            float t = half-4; while (t < half+6 && Sample(water,middle+away*t) < 0) t += .25f;
            if (t >= half+6) return null;
            var edge = middle+away*t; edge.y = level; var stand = new VineStand { Edge = edge, Over = -away, Side = 1 };
            for (float back = 0; back <= 8.5f; back += 1.7f) for (float side = -3.4f; side <= 3.4f; side += 1.7f)
            {
                var p = stand.At(side,0,-back); if (Sample(water,p) < back*.55f-1.2f || !FreeForStand(p,2.2f)) return null;
                foreach (var c in data.Crossings) if (LayoutGeometry.Distance(p,c.Center) < c.Length/2+16) return null;
            }
            float high = 0; for (float back = 0; back <= 3; back++) for (float side = -3; side <= 3; side += 1.5f) high = Mathf.Max(high,Above(stand,side,-back));
            stand.Deck = Mathf.Max(s.VineDeckHeight,high+2.3f); return stand;
        }
        private bool onRoute; // The old route of the van may run below a deck. Nothing shows it, and there is a way around.
        private bool FreeForStand(Vector3 p, float way) =>
            owner.Plan.Edge(p) > s.BoundaryBand+9 && Sample(trail,p) > way && (onRoute || Sample(route,p) > way*.6f) && Glade(p) > 2 && LayoutGeometry.Distance(p,data.StartCenter) > s.StartRadius+7 && !owner.Plan.InPool(p,1) && !owner.Plan.InHole(p,1) && !NearSpawn(p);
        private bool NearSpawn(Vector3 p) { foreach (var spawn in data.MonsterSpawns) if (LayoutGeometry.Distance(p,spawn.position) < s.MonsterClearRadius+2) return true; return false; }
        // The shortest trunk that is easy to walk up, on the better side and turned away from the tree.
        private bool FindRamp(VineStand stand)
        {
            float best = float.MaxValue; int side = 0; float foot = 0, slant = 0, shortest = 0;
            foreach (int k in new[] { 1,-1 }) foreach (float turn in new[] { 45f,33f,58f,70f })
            {
                stand.Side = k; stand.Slant = turn;
                for (float length = 5; length <= 15; length += .5f)
                {
                    var end = stand.RampAt(length); float ground = Above(stand,end), slope = (stand.Deck-ground)/length, cost = length+Mathf.Abs(turn-45)*.03f;
                    if (slope > .44f) continue; if (cost >= best) break;
                    bool fits = slope > .1f && Sample(water,stand.Ramp(length,0)) > .7f && Mathf.Abs(Above(stand,stand.RampAt(length+1.6f))-ground) < .9f && Mathf.Abs(Above(stand,stand.RampAt(length,-1))-Above(stand,stand.RampAt(length,1))) < .9f;
                    for (float down = 0; fits && down < length+1.2f; down += .8f) fits = FreeForStand(stand.Ramp(down,0),1.6f) && (down > length-1 || Above(stand,stand.RampAt(down)) < stand.Deck-slope*down+.1f);
                    if (!fits) continue;
                    best = cost; shortest = length; side = k; foot = ground; slant = turn; break;
                }
            }
            if (side == 0) return false;
            stand.Side = side; stand.Slant = slant; stand.Length = shortest; stand.Foot = foot; return true;
        }

        // What is left of the old bridge on both sides, with a frame that holds the vine.
        private void BridgeStands()
        {
            foreach (var c in data.Crossings)
            {
                float gap = owner.BridgeGap(c); if (gap <= 0) continue;
                var ahead = c.Rotation*Vector3.forward; var level = data.Rivers[c.RiverIndex].WaterLevel;
                VineStand Half(Vector3 away)
                {
                    var edge = c.Center+away*(gap+DeckFront); edge.y = level;
                    return new VineStand { Edge = edge, Over = -away, Side = 1, Bridge = true, Deck = c.Center.y-level };
                }
                var crossing = new Crossing { A = Half(-ahead), B = Half(ahead) }; crossings.Add(crossing); vineStands.Add(crossing.A); vineStands.Add(crossing.B);
            }
        }

        // Plants the tree behind the deck that the vine hangs from. Where none fits, a frame of poles does the same.
        private void HoldVine(VineStand stand)
        {
            stand.Knot = stand.At(0,stand.Deck+KnotHeight-.15f,stand.Bridge ? -1.3f : DeckBack+.25f); if (stand.Bridge) return;
            holding = true;
            // On level ground first, where all of the roots reach down.
            foreach (float even in new[] { .5f,1f }) foreach (float back in new[] { 0f,.5f,1f,1.6f }) foreach (float aside in new[] { -.15f,.35f,-.65f }) foreach (int id in new[] { Env.CanopyB,Env.Fig })
            {
                if (stand.Tree >= 0) break;
                evenness = even;
                // The trunk does not stand in the middle of the model.
                float scale = id == Env.Fig ? 1.05f : 1, girth = scale*Mathf.Max(kit[id].Trunk.extents.x,kit[id].Trunk.extents.z), yaw = Mathf.Repeat(stand.Edge.x*41+stand.Edge.z*17+aside*90+back*60,360);
                var middle = kit[id].Trunk.center; middle.y = 0; var p = stand.At(aside-.35f,0,DeckBack-.35f-girth-back)-Quaternion.Euler(0,yaw,0)*middle*scale;
                if (!TryPlace(new Placement { Id = id, Point = p, Scale = scale, Yaw = yaw, Shore = true },3.5f)) continue;
                var tree = trees[trees.Count-1]; stand.Tree = trees.Count-1; stand.Knot = TrunkAt(tree,stand.Edge.y+stand.Deck+KnotHeight-tree.Point.y);
            }
            holding = false; evenness = 1;
        }

        private void BuildStand(VineStand stand)
        {
            var rng = new LayoutRandom(data.Seed,(uint)(160+vineStands.IndexOf(stand)*3)); var turn = stand.Turn;
            if (standWood == null)
            {
                standWood = owner.Own(new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Vine deck", enableInstancing = true });
                standWood.SetTexture("_BaseMap",Texture2D.whiteTexture); standWood.SetColor("_BaseColor",ForestKit.Tint("75644E")*s.NightTint); standWood.SetFloat("_Smoothness",.05f);
                ForestWind.Made(standWood,ForestSkin.Wood); ForestWind.Mossy(standWood,s.Moss*.45f,1.1f,2.5f);
            }
            var mesh = owner.Own(StandMesh(stand,rng));
            Renderer.Add(stand.Edge,Matrix4x4.TRS(stand.Edge,turn,Vector3.one),new ForestRenderer.Part { Local = Matrix4x4.identity, Mesh = mesh, Material = standWood, Far = s.TreeDistance, Shadow = 60 });
            Lantern(stand);
            Mix(Mathf.RoundToInt(stand.Edge.x*1000)); Mix(Mathf.RoundToInt(stand.Edge.z*1000)); Mix(Mathf.RoundToInt(stand.Deck*1000)); Mix(Mathf.RoundToInt(stand.Length*1000)); Mix(stand.Side);
            if (stand.Bridge) return;
            var deck = new GameObject(VineDeck).AddComponent<BoxCollider>(); deck.transform.SetParent(Renderer.transform,false);
            deck.transform.SetPositionAndRotation(stand.At((DeckNear+DeckFar)/2,stand.Deck-.1f,(DeckBack+DeckFront)/2),turn); deck.size = new Vector3(DeckFar-DeckNear,.2f,DeckFront-DeckBack);
            // A trunk with planks across its back, which carry on for a few steps over the corner of the deck.
            float slope = stand.Slope, drop = (RampRadius+Plank)*Mathf.Sqrt(1+slope*slope); const float buried = 1.2f;
            Vector3 high = stand.Ramp(-.35f,stand.Deck-drop-.02f), low = stand.Ramp(stand.Length+buried,stand.Foot-drop-slope*buried), way = (stand.Ramp(0,stand.Deck)-stand.Ramp(stand.Length,stand.Foot)).normalized, up = Vector3.ProjectOnPlane(Vector3.up,way).normalized;
            DrawLog(Env.LogB,low,high,RampRadius);
            var round = new GameObject(VineRamp).AddComponent<CapsuleCollider>(); round.transform.SetParent(Renderer.transform,false); round.transform.SetPositionAndRotation((low+high)/2,Quaternion.LookRotation(way,up));
            round.direction = 2; round.radius = RampRadius*.9f; round.height = Vector3.Distance(low,high);
            void Flat(Vector3 from, Vector3 to)
            {
                var turned = Quaternion.LookRotation(to-from); var flat = new GameObject(VineRamp).AddComponent<BoxCollider>(); flat.transform.SetParent(Renderer.transform,false);
                flat.size = new Vector3(2*RampWide,.24f,Vector3.Distance(from,to)); flat.transform.SetPositionAndRotation((from+to)/2-turned*Vector3.up*.12f,turned);
            }
            Flat(stand.Ramp(stand.Length+.3f,stand.Foot-slope*.3f),stand.Ramp(0,stand.Deck+Plank)); Flat(stand.Ramp(0,stand.Deck+Plank),stand.Ramp(-RampOver,stand.Deck+Plank));
            for (float t = 0; t <= 1; t += .07f) { var p = Vector3.Lerp(low,high,t); if (p.y-RampRadius-GroundAt(p.x,p.z) < .9f) solids.Add(new Disc { Root = p, Center = p, Radius = RampRadius }); }
        }
        private const float Plank = .05f, RampOver = 1.35f;
        private Material standWood;

        // Poles, planks and rails, seen from the water's edge with z towards the other bank.
        private Mesh StandMesh(VineStand stand, LayoutRandom rng)
        {
            var shape = new WoodShape(); float d = stand.Deck; int side = stand.Side;
            Vector3 P(float x, float y, float z) => new Vector3(side*x,y,z);
            void Pole(Vector3 a, Vector3 b, float thick)
            {
                float bow = rng.Range(-.05f,.05f)*Mathf.Min(1,(b-a).magnitude/3), twist = rng.Unit()*6; var aside = Vector3.Cross((b-a).normalized,Mathf.Abs((b-a).normalized.y) > .8f ? Vector3.right : Vector3.up).normalized;
                shape.Tube(t => Vector3.Lerp(a,b,t)+aside*(bow*Mathf.Sin(Mathf.PI*t)),(t,angle) => thick*(1.08f-.16f*t)*(1+.09f*Mathf.Cos(2*angle+twist+3*t)),5,7);
            }
            float Ground(float x, float z) => Above(stand,x,z)-.5f;
            void Frame(float half, float z, float from)
            {
                // Two posts and a beam with the vine over the middle, and a strut on each side.
                for (int k = -1; k <= 1; k += 2) { Pole(P(k*half,from,z-.05f),P(k*half*.9f,d+KnotHeight+.18f,z),.13f); Pole(P(k*half*1.02f,stand.Bridge ? d-.1f : from,z-1.5f),P(k*half*.92f,d+KnotHeight-.75f,z),.08f); }
                Pole(P(-half-.35f,d+KnotHeight-.06f,z),P(half+.4f,d+KnotHeight+.04f,z),.12f);
            }
            if (stand.Bridge)
            {
                Frame(1.5f,-1.3f,d-.35f);
                // Snapped planks at the end of the deck.
                for (float x = -2.8f; x < 2.95f; x += .43f)
                {
                    float reach = DeckFront+rng.Range(-.1f,1.15f), tilt = rng.Range(3f,17f); var turn = Quaternion.Euler(tilt,rng.Range(-5f,5f),rng.Range(-4f,4f));
                    shape.Board(new Vector3(x,d-.07f,DeckFront-.55f)+turn*Vector3.forward*(reach/2),new Vector3(.185f,.045f,reach/2),turn);
                }
                return shape.Make("Broken bridge end");
            }
            for (float z = DeckBack+.17f; z < DeckFront; z += .34f)
            {
                float a = DeckNear-rng.Range(0,.2f), b = DeckFar+rng.Range(-.05f,.22f);
                shape.Board(P((a+b)/2,d-.045f+rng.Range(-.012f,.012f),z),new Vector3((b-a)/2,.045f,.155f),Quaternion.Euler(rng.Range(-1.2f,1.2f),rng.Range(-1.8f,1.8f),rng.Range(-.6f,.6f)));
            }
            const float left = -1.15f, right = 2.68f, back = -1.95f, front = .58f;
            Pole(P(left-.3f,d-.18f,back),P(right+.35f,d-.18f,back),.1f); Pole(P(left-.3f,d-.18f,front-.05f),P(right+.35f,d-.18f,front-.05f),.1f);
            Pole(P(left,Ground(left,back),back),P(left,d+.98f,back),.13f); Pole(P(right+.1f,Ground(right,back),back),P(right,d-.05f,back),.13f);
            Pole(P(left,Ground(left,front),front+.1f),P(left,d+1.02f,front),.13f); Pole(P(right+.1f,Ground(right,front),front+.1f),P(right,d+2.2f,front),.13f);
            Pole(P(left,.3f,front+.1f),P(right,d-.45f,front+.1f),.06f); Pole(P(right,.3f,front+.16f),P(left,d-.45f,front+.16f),.06f);
            Pole(P(left,d+.88f,back),P(left,d+.92f,front),.05f); Pole(P(right+.1f,d+2.02f,front),P(right-.72f,d+2.14f,front-.05f),.05f);
            if (stand.Tree < 0) Frame(1.02f,DeckBack+.25f,Ground(0,DeckBack));
            // The planks of the ramp and a rail on the side of the water.
            Vector3 R(float down, float up, float aside) { var p = stand.RampAt(down,aside); return P(p.x,up,p.y); }
            float slope = stand.Slope; var level = Quaternion.LookRotation(R(0,0,0)-R(1,0,0)); var tilted = Quaternion.LookRotation(R(0,d,0)-R(1,d-slope,0));
            for (float down = -RampOver+.14f; down < stand.Length+.1f; down += down < 0 ? .29f : .43f)
            {
                bool over = down < .02f; float half = RampWide+rng.Range(-.02f,.14f);
                shape.Board(R(down,over ? d+Plank/2 : d+Plank/2-slope*down,rng.Range(-.05f,.05f)),new Vector3(half,Plank/2,over ? .135f : .1f),(over ? level : tilted)*Quaternion.Euler(rng.Range(-1.5f,1.5f),rng.Range(-4f,4f),rng.Range(-1.5f,1.5f)));
            }
            float Top(float down) => d-slope*Mathf.Max(0,down);
            float[] posts = { -.15f,stand.Length*.36f,stand.Length*.72f };
            foreach (float down in posts) Pole(R(down,Top(down)-.55f,RampWide+.02f),R(down,Top(down)+1,RampWide+.12f),.065f);
            Pole(R(posts[0]-.2f,Top(0)+.9f,RampWide+.12f),R(posts[2]+.35f,Top(posts[2]+.35f)+.9f,RampWide+.12f),.045f);
            return shape.Make("Vine deck");
        }

        // A small light that somebody left burning: the sign for a way across at night.
        private void Lantern(VineStand stand)
        {
            var at = stand.Bridge ? stand.At(.95f,stand.Deck+KnotHeight-.55f,-1.3f) : stand.At(2.05f,stand.Deck+1.72f,.53f);
            if (s.VineLantern) { var lamp = UnityEngine.Object.Instantiate(s.VineLantern,Renderer.transform); lamp.name = "Vine lantern"; lamp.transform.SetPositionAndRotation(at,stand.Turn*Quaternion.Euler(0,stand.Side*35,0)); foreach (var c in lamp.GetComponentsInChildren<Collider>()) c.enabled = false; }
            var glow = new GameObject("Vine light").AddComponent<Light>(); glow.transform.SetParent(Renderer.transform,false); glow.transform.position = at+Vector3.up*.05f;
            glow.type = LightType.Point; glow.shadows = LightShadows.None; glow.color = s.VineGlow; glow.range = 9; glow.intensity = s.VineGlowStrength; standLights.Add(glow);
        }
        private readonly List<Light> standLights = new List<Light>();

        // The vines themselves, once the pieces of liana are ready.
        private void CrossingVines()
        {
            foreach (var c in crossings)
            {
                Vector3 a = c.A.Knot, b = c.B.Knot; float span = Vector3.Distance(a,b), sag = span*VineSag, phase = a.x+b.z; var side = Vector3.Cross(Vector3.up,b-a).normalized;
                Vector3 Curve(float t) => LianaPoint(a,b,sag,t)+side*(.12f*Mathf.Sin(2*Mathf.PI*t+phase)*Mathf.Sin(Mathf.PI*t))+Vector3.up*(.05f*Mathf.Sin(5*Mathf.PI*t+phase)*Mathf.Sin(Mathf.PI*t));
                var middle = (a+b)/2; c.Rope = owner.Own(LianaKit.Strand(vinePiece,vinePieceLength,"Crossing vine",t => Curve(t)-middle,1.45f));
                c.Line = new Vector3[33]; for (int i = 0; i < c.Line.Length; i++) c.Line[i] = Curve(i/32f);
                // Kept in view from further off than other lianas, since it shows the way.
                for (int i = 0; i < c.Rope.subMeshCount && i < lianaMaterials.Length; i++) Renderer.Add(middle,Matrix4x4.Translate(middle),new ForestRenderer.Part { Local = Matrix4x4.identity, Mesh = c.Rope, Submesh = i, Material = lianaMaterials[i], Far = s.TreeDistance, Shadow = 42 });
                foreach (var (stand,towards) in new[] { (c.A,b-a),(c.B,a-b) })
                {
                    if (stand.Tree >= 0) { Wrap(stand.Tree,stand.Knot,towards,DrawCoil); continue; }
                    // Two turns around the beam.
                    for (int k = -1; k <= 1; k += 2) { var at = stand.Knot+stand.Turn*new Vector3(k*.1f,.16f,0); DrawCoil(coils[0],at,Matrix4x4.TRS(at,stand.Turn*Quaternion.Euler(0,0,90),new Vector3(.45f,.5f,.45f))); }
                }
                Mix(Mathf.RoundToInt(span*1000));
            }
            void DrawCoil(Mesh mesh, Vector3 p, Matrix4x4 matrix)
            { for (int i = 0; i < mesh.subMeshCount && i < lianaMaterials.Length; i++) Renderer.Add(p,matrix,new ForestRenderer.Part { Local = Matrix4x4.identity, Mesh = mesh, Submesh = i, Material = lianaMaterials[i], Far = s.LianaDistance, Shadow = 42 }); }
        }

        // Every vine of the map that a player can hang on, crossings first.
        internal VineField Vines()
        {
            var field = new VineField();
            foreach (var c in crossings)
            {
                var vine = new Vine(c.Line) { Crossing = true }; vine.Near = End(vine,c.A.Tree,1); vine.Far = End(vine,c.B.Tree,-1); field.Add(vine);
            }
            // As far along as somebody below it is clear of the trunk.
            float End(Vine vine, int tree, int from)
            {
                float t = .3f; if (tree < 0) return t;
                while (t < vine.Length*.3f && LayoutGeometry.Distance(vine.At(from > 0 ? t : vine.Length-t),trees[tree].Axis) < trees[tree].Girth+.42f) t += .1f;
                return t;
            }
            int first = field.Count;
            foreach (var liana in lianas)
            {
                var points = new Vector3[13]; for (int i = 0; i < points.Length; i++) points[i] = liana.Matrix.MultiplyPoint3x4(LianaKit.RopePoint(liana.Shape,i/12f));
                var vine = new Vine(points); vine.Near = End(vine,liana.From,1); vine.Far = End(vine,liana.To,-1); field.Add(vine);
            }
            for (int k = 0; k < lianaDrops.Count; k++)
            {
                var (shape,matrix) = lianaDrops[k]; var points = new Vector3[5]; for (int i = 0; i < points.Length; i++) points[i] = matrix.MultiplyPoint3x4(LianaKit.DropPoint(shape,i/4f));
                int above = first+dropFrom[k]; field.Add(new Vine(points) { Above = above, AboveAt = field[above].Closest(points[0],out _) });
            }
            return field;
        }
        private readonly List<int> dropFrom = new List<int>(); // The liana that each loose end hangs from.

        // Metres to the nearest deck or ramp on the ground plan, below zero under it. The start of a ramp keeps some room in front of it.
        private float StandGap(Vector3 p)
        {
            float best = float.MaxValue;
            foreach (var stand in vineStands)
            {
                float dx = p.x-stand.Edge.x, dz = p.z-stand.Edge.z; if (dx*dx+dz*dz > 900) continue;
                var q = Quaternion.Inverse(stand.Turn)*new Vector3(dx,0,dz); q.x *= stand.Side;
                best = Mathf.Min(best,Mathf.Max(Mathf.Max(DeckNear-q.x,q.x-DeckFar),Mathf.Max(DeckBack-q.z,q.z-DeckFront)));
                if (stand.Bridge) continue;
                Vector2 to = new Vector2(q.x,q.z), from = stand.RampAt(0), foot = stand.RampAt(stand.Length), way = foot-from; float t = Mathf.Clamp01(Vector2.Dot(to-from,way)/way.sqrMagnitude);
                best = Mathf.Min(best,Mathf.Min((to-from-way*t).magnitude-RampRadius,(to-stand.RampAt(stand.Length+1.3f)).magnitude-1.6f));
            }
            return best;
        }
        // Metres beside the line of a vine over the river.
        private float VineGap(Vector3 p)
        {
            float best = float.MaxValue; foreach (var c in crossings) best = Mathf.Min(best,LayoutGeometry.SegmentDistance(p,c.A.Knot,c.B.Knot,out _)); return best;
        }

#if UNITY_EDITOR
        // Views of a crossing. a: from the start of the ramp. b: from the water. c: on the deck. d: hanging over the river. e: from land beside it.
        public Pose PreviewCrossing(int index, char view)
        {
            var c = crossings[Mathf.Clamp(index,0,crossings.Count-1)]; var stand = view < 'a' ? c.B : c.A; view = char.ToLower(view); Vector3 eye, look;
            switch (view)
            {
                case 'a': eye = stand.Bridge ? stand.At(.6f,0,-7) : stand.Ramp(stand.Length+4.5f,0,.9f); eye.y = stand.Bridge ? stand.Edge.y+stand.Deck+1.5f : GroundAt(eye.x,eye.z)+1.6f; look = stand.At(.9f,stand.Deck+.9f,-.5f); break;
                case 'b': eye = stand.At(-7,1.7f,13); look = stand.At(.5f,stand.Deck,-1); break;
                case 'c': eye = stand.At(.1f,stand.Deck+1.5f,-.6f); look = c.Line[stand == c.A ? 10 : 22]-Vector3.up*.6f; break;
                case 'd': { int k = stand == c.A ? 8 : 24; eye = c.Line[k]-Vector3.up*.55f; look = (stand == c.A ? c.B : c.A).At(0,stand.Deck+1,0); break; }
                default: eye = stand.At(-9,0,-4); eye.y = Mathf.Max(GroundAt(eye.x,eye.z),stand.Edge.y)+1.8f; look = stand.At(.6f,stand.Deck*.7f,0); break;
            }
            return new Pose(eye,Quaternion.LookRotation(look-eye));
        }
#endif

        private void ValidateVines(RainforestValidationResult result)
        {
            if (s.VineCrossingSpacing <= 0) return;
            Physics.SyncTransforms(); var field = Vines(); float low = float.MaxValue, near = float.MaxValue, far = 0, gap = 0, lastAt = 0; int held = 0, blocked = 0, poor = 0; string where = "";
            var body = new GameObject("Player size").AddComponent<CapsuleCollider>(); body.radius = .3f; body.height = 1.6f;
            bool Stuck(Vector3 feet, string what)
            {
                var p = feet+Vector3.up*.85f;
                foreach (var hit in Physics.OverlapCapsule(p-Vector3.up*.5f,p+Vector3.up*.5f,.28f,~0,QueryTriggerInteraction.Ignore))
                    if (hit != body && hit.GetComponentInParent<Terrain>() == null && Physics.ComputePenetration(body,p,Quaternion.identity,hit,hit.transform.position,hit.transform.rotation,out _,out float deep) && deep > .05f) { where += $" [{hit.name} {what} {p.x:F0},{p.y:F1},{p.z:F0}]"; return true; }
                return false;
            }
            foreach (var c in crossings)
            {
                foreach (var p in c.Line) if (Sample(water,p) < 0) low = Mathf.Min(low,p.y-s.WaterLevel);
                foreach (var stand in new[] { c.A,c.B })
                {
                    if (stand.Tree >= 0) held++;
                    // Over the deck the vine must be within reach of somebody who stands there.
                    float best = float.MaxValue; var deck = stand.At(0,stand.Deck,0); foreach (var p in c.Line) if (LayoutGeometry.Distance(p,deck) < 1.3f) best = Mathf.Min(best,p.y-deck.y); near = Mathf.Min(near,best); far = Mathf.Max(far,best);
                    if (stand.Bridge) continue;
                    // Up the trunk and over the deck, step by step.
                    for (float t = -RampOver; t <= stand.Length; t += .5f) if (Stuck(stand.Ramp(t,Mathf.Min(stand.Deck,stand.Deck-stand.Slope*t)+Plank+.1f),"ramp")) { blocked++; break; }
                    if (Stuck(stand.At(.1f,stand.Deck+.1f,-.2f),"deck") || Stuck(stand.At(1.9f,stand.Deck+.1f,-.1f),"deck")) blocked++;
                    var start = stand.Ramp(stand.Length+1.2f,0); start.y = GroundAt(start.x,start.z)+.3f; if (Stuck(start,"foot")) blocked++;
                }
                var vine = field[crossings.IndexOf(c)]; for (float t = vine.Near+.1f; t < vine.Length-vine.Far; t += .8f) if (Stuck(vine.At(t)-Vector3.up*1.9f,"vine")) { poor++; break; }
            }
            UnityEngine.Object.DestroyImmediate(body.gameObject);
            // How far along the river one may have to walk to the next way across.
            var line = data.Rivers[0].Centerline.Points; float along = 0; Vector3 before = line[0]; string stretch = "";
            for (int i = 1; i < line.Count; i++)
            {
                along += LayoutGeometry.Distance(line[i-1],line[i]); if (owner.Plan.Edge(line[i]) < s.BoundaryBand+20) { if (i < line.Count/2) { lastAt = along; before = line[i]; } continue; }
                foreach (var c in crossings) if (LayoutGeometry.Distance(line[i],(c.A.Edge+c.B.Edge)/2) < 4)
                {
                    if (along-lastAt > gap) { gap = along-lastAt; stretch = $" from {before.x:F0},{before.z:F0} to {line[i].x:F0},{line[i].z:F0}"; }
                    lastAt = along; before = line[i];
                }
            }
            result.Check("vines across the river",crossings.Count >= 6 && low >= VineRoom-.4f && near > 2 && far < 2.9f && blocked == 0 && poor == 0 && gap < 330,
                $"{crossings.Count} crossings at {string.Join(" ",crossings.ConvertAll(c => $"{(c.A.Edge.x+c.B.Edge.x)/2:F0},{(c.A.Edge.z+c.B.Edge.z)/2:F0}"))}, {held} of {vineStands.Count} ends held by trees, lowest {low:F1} m over the water, {near:F2} to {far:F2} m over the decks, longest stretch without {gap:F0} m{stretch}, blocked ramps or decks {blocked}, blocked vines {poor}{where}");
        }
    }
}
