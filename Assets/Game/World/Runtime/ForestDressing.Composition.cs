using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryGame.World
{
    // Where each species grows. Every stage owns a seeded stream, and the shared
    // TryPlace gate keeps tracks, foot routes, water, houses and the clearing free.
    public sealed partial class ForestDressing
    {
        private static readonly int[] Bushes = { Env.BushA, Env.BushB, Env.BushC, Env.BushD };
        private const float OpenSpacing = 7.6f, DarkSpacing = 5.8f, EdgeSpacing = 8.3f;
        // On the ways there is room to walk and to run.
        private const float WaySpacing = 10.8f, DarkWaySpacing = 7.6f;

        // How long each part took, for tuning. Never read by the map itself.
        internal readonly List<(string Name, double Milliseconds)> Timings = new List<(string, double)>();
        private void Stage(Action part)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew(); part(); Timings.Add((part.Method.Name,timer.Elapsed.TotalMilliseconds));
        }
        private void Compose()
        {
            foreach (var part in new Action[] { Giants,Trees,PlanLanes,RiverTrunks,Deadwood,DressBanks,Outcrops,TreeBases,FrameHousesWithPlants,Pools,Curtains,Thickets,Darkness,Canopy,Debris,
                Undercover,FillOpenGround,SpreadLitter,Carpet,FloorDetails,Lianas,Bamboo,Life,Atmosphere,BuildRootBodies }) Stage(part);
        }
        private void Trees()
        {
            BendTrees();
            ScatterTrees(new LayoutRandom(data.Seed,102),34000);
            BankPalms();
            MoreTrees();
        }

        private static float Size(LayoutRandom rng, int id)
        {
            switch (id)
            {
                case Env.Broadleaf: return rng.Range(.9f,1.45f);
                case Env.Heliconia: return rng.Range(.85f,1.3f);
                case Env.Fern: return rng.Range(.95f,1.7f);
                case Env.Undergrowth: return rng.Range(1.05f,1.8f);
                case Env.WaterPlant: return rng.Range(.8f,1.35f);
                case Env.RockS: return rng.Range(.7f,1.5f);
                case Env.RockLA: case Env.RockLB: case Env.RockM: return rng.Range(.8f,1.3f);
                case Env.LogA: return rng.Range(.72f,1f);
                case Env.LogB: return rng.Range(.85f,1.25f);
                case Env.Stump: return rng.Range(.75f,1.1f);
                case Env.Roots: return rng.Range(.85f,1.3f);
                default: return rng.Range(.95f,1.55f);
            }
        }

        private static Vector3 Heading(float angle) => Quaternion.Euler(0,angle,0)*Vector3.forward;
        private static int Low(LayoutRandom rng) => rng.Unit() < .5f ? Env.Undergrowth : Env.Fern;
        private static int Bush(LayoutRandom rng) => Bushes[rng.Range(0,Bushes.Length)];

        private bool Put(LayoutRandom rng, int id, Vector3 p, bool shore = false)
        {
            var item = new Placement { Id = id, Point = p, Scale = Size(rng,id), Yaw = rng.Unit()*360, Shore = shore };
            float lean = rng.Range(-5f,5f);
            if (!shore && ForestKit.Kind(id) == ForestKind.Plant) item.Pitch = lean;
            return TryPlace(item,0);
        }

        // Upper canopy dominates the dark pockets. Understory trees and palms fill
        // the lighter gaps, with palms favoring wet ground.
        private static int TreeSpecies(LayoutRandom rng, float shade, bool wet)
        {
            float layer = rng.Unit(), pick = rng.Unit();
            if (layer < (wet ? .4f : Mathf.Lerp(.65f,.79f,shade)))
                return pick < .12f ? Env.CanopyA : pick < .64f ? Env.CanopyB : Env.Fig;
            return pick < (wet ? .72f : .36f) ? Env.Palm : Env.Understory;
        }

        private const float WalkUnder = 1.45f;
        private static float TreeSize(LayoutRandom rng, int id, float shade)
        {
            float size = rng.Range(.8f,1.25f);
            if (id == Env.Understory) return size;
            if (id == Env.Palm) return Mathf.Clamp(size,.85f,1.15f);
            size = Mathf.Clamp(Mathf.Lerp(size,1.25f,.18f+shade*.55f),.97f,1.16f);
            // Players walk under the first kind. Smaller ones have entrances that are too tight.
            return id == Env.CanopyA ? Mathf.Max(size,1)*WalkUnder : id == Env.Fig ? size*1.09f : size;
        }

        // Vegetation above 1 adds plants between the ones that stand there at 1, which all stay.
        private float Extra => Mathf.Max(0,s.Vegetation-1);
        private void MoreTrees()
        {
            if (Extra <= 0) return;
            var rng = new LayoutRandom(data.Seed,118);
            int wanted = Mathf.RoundToInt(trees.Count*s.Vegetation);
            // The widest gaps first, so no part of the forest is left as an open field.
            for (int i = 0; i < 2500 && trees.Count < wanted; i++)
            {
                var best = Vector3.zero; float room = 0;
                for (int k = 0; k < 24; k++)
                {
                    var p = new Vector3(rng.Unit()*data.MapSize.x,0,rng.Unit()*data.MapSize.y);
                    if (!Plantable(p,2.5f)) continue;
                    float near = float.MaxValue, beat = room*room;
                    foreach (var other in axes)
                    {
                        float x = other.Root.x-p.x, z = other.Root.z-p.z; near = Mathf.Min(near,x*x+z*z);
                        if (near <= beat) break; // A wider gap is known already.
                    }
                    if (near > beat) { room = Mathf.Sqrt(near); best = p; }
                }
                float shade = Zone(best); int id = TreeSpecies(rng,shade,Sample(water,best) < 9);
                float scale = TreeSize(rng,id,shade), yaw = rng.Unit()*360;
                if (room > 0) TryPlace(new Placement { Id=id, Point=best, Scale=scale, Yaw=yaw },DarkSpacing);
            }
            // Stand a little closer each round until there are enough.
            for (int i = 0; i < 40 && trees.Count < wanted; i++)
                ScatterTrees(rng,400,Mathf.Lerp(.95f,.6f,i/39f),wanted);
        }

        private void ScatterTrees(LayoutRandom rng, int attempts, float closer = 1, int most = int.MaxValue)
        {
            for (int i = 0; i < attempts && trees.Count < most; i++)
            {
                var p = new Vector3(rng.Unit()*data.MapSize.x,0,rng.Unit()*data.MapSize.y);
                float shade = Zone(p);
                bool edge = (data.MaskAt(p)&LayoutMask.Boundary) != 0;
                bool wet = Sample(water,p) < 9;
                if (rng.Unit() > .66f+.34f*shade && !edge && !wet) continue;
                float open = OpenAt(p);
                // Leave the narrow middle runnable. Pack trunks closer on the shoulders.
                bool way = open < -1.3f;
                int id = TreeSpecies(rng,shade,wet);
                float scale = TreeSize(rng,id,shade);
                TryPlace(new Placement { Id=id, Point=p, Scale=scale, Yaw=rng.Unit()*360 },
                    closer*(edge ? EdgeSpacing : way ? Mathf.Lerp(WaySpacing,DarkWaySpacing,shade) : Mathf.Lerp(OpenSpacing,DarkSpacing,shade)));
            }
        }

        private void AlongBanks(float stride, Action<Vector3,Vector3,float,int,float> visit)
        {
            foreach (var river in data.Rivers)
            {
                var line = river.Centerline;
                float distance = stride*.5f;
                for (int j = 1; j < line.Points.Count; j++)
                {
                    var a = line.Points[j-1];
                    var delta = line.Points[j]-a;
                    delta.y = 0;
                    float length = delta.magnitude;
                    var along = delta.normalized;
                    float yaw = Mathf.Atan2(along.x,along.z)*Mathf.Rad2Deg;
                    for (; distance < length; distance += stride)
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        var normal = Vector3.Cross(Vector3.up,along)*sign;
                        float half = line.HalfAt(j,distance/length);
                        visit(a+along*distance+normal*half,normal,yaw,sign,half*2);
                    }
                    distance -= length;
                }
            }
        }

        private void BankPalms()
        {
            var rng = new LayoutRandom(data.Seed,113);
            AlongBanks(7,(lip,normal,yaw,sign,width) =>
            {
                float offset = rng.Range(2.4f,5.5f), scale = rng.Range(.85f,1.15f), turn = rng.Unit()*360;
                if (rng.Unit() < .6f)
                    TryPlace(new Placement { Id=Env.Palm, Point=lip+normal*offset, Scale=scale, Yaw=turn, Shore=true },EdgeSpacing);
            });
        }

        // Overgrown logs and stumps, with moss-side stones and layered plants around them.
        private void Deadwood()
        {
            var rng = new LayoutRandom(data.Seed,108);
            for (int i = 0; i < s.ForestLogAttempts; i++)
            {
                var p = new Vector3(rng.Unit()*data.MapSize.x,0,rng.Unit()*data.MapSize.y);
                float pick = rng.Unit();
                int id = pick < .25f ? Env.LogA : pick < .67f ? Env.LogB : Env.Stump;
                if (Put(rng,id,p)) Overgrow(rng,placements[placements.Count-1],rng.Range(5,10));
            }
        }

        private void Overgrow(LayoutRandom rng, Placement item, int count)
        {
            float foot = kit[item.Id].Foot*item.Scale;
            Vector3 Around(float near, float far) =>
                item.Point+Heading(rng.Unit()*360)*(foot*rng.Range(near,1f)+rng.Range(.1f,far));
            for (int i = 0; i < count; i++)
            {
                float pick = rng.Unit();
                int id = pick < .28f ? Env.Fern : pick < .42f ? Env.Undergrowth : pick < .57f ? Env.Broadleaf :
                    pick < .7f ? Env.Heliconia : Bush(rng);
                Put(rng,id,Around(.62f,1f));
            }
            if (rng.Unit() < .65f) Put(rng,Env.RockS,Around(.7f,.7f));
            if (rng.Unit() < .4f) Put(rng,Env.RockM,item.Point+Heading(rng.Unit()*360)*(foot+rng.Range(.7f,1.4f)));
        }

        private void DressBanks()
        {
            DressBanks(new LayoutRandom(data.Seed,109),Mathf.Max(.5f,s.BankPlantSpacing),false);
            if (Extra > 0) DressBanks(new LayoutRandom(data.Seed,119),Mathf.Max(.5f,s.BankPlantSpacing)/Extra,true);
        }
        private void DressBanks(LayoutRandom rng, float stride, bool plantsOnly)
        {
            AlongBanks(stride,(lip,normal,yaw,sign,width) =>
            {
                void At(int id, float near, float far, float chance)
                {
                    float offset = rng.Range(near,far);
                    if (rng.Unit() < chance) Put(rng,id,lip+normal*offset,true);
                }
                void Log(int id, float chance)
                {
                    float turn = rng.Range(-21f,21f), scale = Size(rng,id);
                    if (rng.Unit() < chance)
                        TryPlace(new Placement { Id=id, Point=lip-normal*.15f, Scale=scale, Shore=true,
                            Yaw=yaw+turn+(kit[id].LongX ? 90 : 0) },0);
                }
                if (!plantsOnly)
                {
                    Log(Env.LogB,.05f);
                    Log(Env.LogA,.012f);
                    At(rng.Unit() < .5f ? Env.RockLA : Env.RockLB,2f,2.8f,.05f);
                    At(Env.RockM,1.2f,3f,.08f);
                }
                At(Env.WaterPlant,-.35f,.48f,.9f);
                if (!plantsOnly) At(Env.RockS,.13f,1.45f,.34f);
                At(Env.Undergrowth,.9f,2.6f,.5f);
                At(Env.Fern,1.3f,3.6f,.36f);
                At(Env.Broadleaf,1.4f,4.2f,.4f);
                At(Env.Heliconia,1.7f,4.8f,.3f);
                At(Bush(rng),2.4f,5.4f,.2f);

                // Attach at the upper lip and lean the drop along the bank to the water.
                float drape = rng.Unit();
                int vine = rng.Unit() < .5f ? Env.VineA : Env.VineB;
                var crest = lip+normal*((s.BankWidth+5)*.55f);
                if (drape > .16f || crest.x <= 2 || crest.z <= 2 ||
                    crest.x >= data.MapSize.x-2 || crest.z >= data.MapSize.y-2) return;
                crest.y = Ground(crest);
                float rise = crest.y-Ground(crest-normal);
                if (rise <= .65f) return;
                TryPlace(new Placement { Id=vine, Point=crest+Vector3.up*.15f, Hang=true, Shore=true, Yaw=yaw,
                    Scale=Mathf.Min(1,rise*.41f), Roll=-sign*Mathf.Atan(1.2f/rise)*Mathf.Rad2Deg },0);
            });
        }

        private void Outcrops()
        {
            var rng = new LayoutRandom(data.Seed,105);
            for (int i = 0; i < 480; i++)
            {
                var p = new Vector3(rng.Unit()*data.MapSize.x,0,rng.Unit()*data.MapSize.y);
                float pick = rng.Unit();
                int id = pick < .28f ? Env.RockLA : pick < .55f ? Env.RockLB : Env.RockM;
                if (!Put(rng,id,p)) continue;
                var rock = placements[placements.Count-1];
                float foot = kit[id].Foot*rock.Scale;
                Vector3 Beside(float near, float far) => rock.Point+Heading(rng.Unit()*360)*(foot+rng.Range(near,far));
                if (rng.Unit() < .5f) Put(rng,Env.RockM,Beside(.3f,.9f));
                for (int j = rng.Range(2,5); j > 0; j--) Put(rng,Env.RockS,Beside(-.1f,1.3f));
                for (int j = rng.Range(2,5); j > 0; j--) Put(rng,Low(rng),Beside(0,1f));
                if (id != Env.RockM && rng.Unit() < .4f) DrapeRock(rng,rock);
            }
            for (int i = 0; i < 1100; i++)
                Put(rng,Env.RockS,new Vector3(rng.Unit()*data.MapSize.x,0,rng.Unit()*data.MapSize.y));
        }

        // The vine's thin local X axis faces outward, so the curtain lies on the stone.
        private void DrapeRock(LayoutRandom rng, Placement rock)
        {
            int id = rng.Unit() < .5f ? Env.VineA : Env.VineB;
            float angle = rng.Unit()*360, height = kit[rock.Id].Height*rock.Scale*.97f;
            TryPlace(new Placement { Id=id, Hang=true, Yaw=angle-90, Scale=height/kit[id].Drop,
                Point=rock.Point+Heading(angle)*(kit[rock.Id].Foot*.62f*rock.Scale)+Vector3.up*height },0);
        }

        private void TreeBases()
        {
            var rng = new LayoutRandom(data.Seed,110);
            foreach (var tree in trees)
            {
                bool big = ForestKit.Emergent(tree.Id), fig = tree.Id == Env.Fig;
                if (big)
                {
                    int roots = rng.Unit() < (fig ? .8f : .42f) ? rng.Range(1,3) : 0;
                    for (int i = 0; i < roots; i++)
                    {
                        float angle = rng.Unit()*360, scale = Size(rng,Env.Roots);
                        if (Open(tree.Id)) continue; // They would stand in the way in.
                        TryPlace(new Placement { Id=Env.Roots, Yaw=angle, Scale=scale,
                            Point=tree.Axis+Heading(angle)*(tree.Girth+.3f*scale) },0);
                    }
                    if (rng.Unit() < (fig ? .55f : .34f)+.12f*Zone(tree.Point)) HangVine(rng,tree);
                }
                for (int i = big ? rng.Range(1,4) : rng.Range(0,3); i > 0; i--)
                {
                    int id = Low(rng);
                    Put(rng,id,tree.Axis+Heading(rng.Unit()*360)*(tree.Girth+rng.Range(.55f,1.6f)));
                }
            }
        }

        // Point is the attachment under the crown. TryPlace subtracts the full vine
        // height because the art pivot is at its lowest tip. The wide axis runs outward
        // from the trunk, as if the curtain hangs from a branch.
        private void HangVine(LayoutRandom rng, Placement tree)
        {
            int id = rng.Unit() < .5f ? Env.VineA : Env.VineB;
            float angle = rng.Unit()*360, gap = rng.Range(2.4f,4.6f);
            float top = kit[tree.Id].CrownBase*tree.Scale*1.08f;
            float scale = Mathf.Clamp((top-gap)/kit[id].Drop,.7f,1.85f);
            TryPlace(new Placement { Id=id, Hang=true, Yaw=angle, Scale=scale,
                Point=tree.Axis+Heading(angle)*(tree.Girth*.7f+kit[id].Span*scale*.8f)+Vector3.up*top },0);
        }

        private void FrameHousesWithPlants()
        {
            var rng = new LayoutRandom(data.Seed,112);
            for (int i = 0; i < houses.Count; i++)
            {
                int count = 0;
                for (int k = 0; k < 900*s.Vegetation && count < 26*s.Vegetation; k++)
                {
                    var p = data.HousePads[i].Center+new Vector3(rng.Range(-17f,17f),0,rng.Range(-17f,17f));
                    float gap = WallDistance(i,p,out _);
                    if (gap < WallMargin || gap > 8) continue;
                    int id = Low(rng); float size = rng.Range(.6f,1)*GladeHeight*.98f/kit[id].Height;
                    if (TryPlace(new Placement { Id = id, Point = p, Scale = size, Yaw = rng.Unit()*360 },0)) count++;
                }
            }
        }

        // Irregular islands with tall plants in the middle and a low, spreading rim.
        // The gaps between them stay runnable. Undercover and Carpet fill those below the knee.
        private void Thickets()
        {
            var rng = new LayoutRandom(data.Seed,104);
            int placed = 0, wanted = Mathf.RoundToInt(s.ThicketPlants*s.Vegetation);
            for (int i = 0; i < wanted && placed < wanted; i++)
            {
                var center = new Vector3(rng.Unit()*data.MapSize.x,0,rng.Unit()*data.MapSize.y);
                if (rng.Unit() > .6f+.4f*Zone(center)) continue;
                placed += Thicket(rng,center,rng.Range(1.7f,4.1f),5,12);
            }
        }
        private int Thicket(LayoutRandom rng, Vector3 center, float reach, int fewest, int most)
        {
            float turn = rng.Unit()*360;
            int count = rng.Range(fewest,most), mood = rng.Range(0,4), placed = 0;
            int first = Bush(rng), second = Bush(rng);
            for (int j = 0; j < count; j++)
            {
                float pick = rng.Unit();
                int id;
                if (j*2 >= count) id = Low(rng);
                else if (mood == 0) id = pick < .3f ? Env.Broadleaf : Env.Fern;
                else if (mood == 1) id = pick < .6f ? first : second;
                else if (mood == 2) id = pick < .55f ? Env.Heliconia : Env.Broadleaf;
                else id = pick < .4f ? first : pick < .7f ? Env.Broadleaf : Env.Heliconia;
                float radius = reach*Mathf.Sqrt((j+rng.Unit())/count);
                if (Put(rng,id,center+Heading(turn+j*137.508f)*radius)) placed++;
            }
            return placed;
        }

        // Small art plants between the thickets, favoring dark floors and riverbanks.
        private void Undercover()
        {
            var rng = new LayoutRandom(data.Seed,115);
            void Knee(Vector3 p, bool shore)
            {
                float pick = rng.Unit();
                int id = pick < .3f ? Env.Undergrowth : pick < .58f ? Env.Fern : pick < .8f ? Bush(rng) :
                    pick < .9f ? Env.Broadleaf : Env.Heliconia;
                float scale = Mathf.Clamp(rng.Range(.4f,.75f)/kit[id].Height,.55f,.95f);
                TryPlace(new Placement { Id=id, Point=p, Scale=scale, Yaw=rng.Unit()*360, Shore=shore },0);
            }
            void Banks(float stride) => AlongBanks(stride,(lip,normal,yaw,sign,width) =>
            {
                float offset = rng.Range(.7f,4.5f);
                if (rng.Unit() < .8f) Knee(lip+normal*offset,true);
            });
            void Floor(int count)
            {
                for (int i = 0; i < count; i++)
                {
                    var p = new Vector3(rng.Unit()*data.MapSize.x,0,rng.Unit()*data.MapSize.y);
                    if (rng.Unit() < .35f+.65f*Zone(p)) Knee(p,false);
                }
            }
            Floor(s.KneePlants);
            Banks(2.2f);
            if (Extra <= 0) return;
            Floor(Mathf.RoundToInt(s.KneePlants*Extra));
            Banks(2.2f/Extra);
        }

        private float MeanTrunkGap()
        {
            float sum = 0;
            for (int i = 0; i < trees.Count; i++) sum += NearestTrunk(i);
            return sum/Mathf.Max(1,trees.Count);
        }
        private float NearestTrunk(int index)
        {
            float best = float.PositiveInfinity;
            var p = axes[index];
            for (int i = 0; i < axes.Count; i++)
            {
                if (i == index) continue;
                float x = axes[i].Root.x-p.Root.x, z = axes[i].Root.z-p.Root.z;
                best = Mathf.Min(best,x*x+z*z);
            }
            return Mathf.Sqrt(best);
        }

        // Include river trees without adding them to the land trees used for lianas.
        private readonly Discs shrubObstacles = new Discs();
        private readonly List<(Vector3 Axis, float Girth, Vector3[] Tips)> shrubWood = new List<(Vector3, float, Vector3[])>();
        private void ReserveWood(Vector3 p, Vector3 axis, float girth, Vector3[] tips)
        {
            float reach = LayoutGeometry.Distance(p,axis)+girth;
            foreach (var tip in tips) reach = Mathf.Max(reach,LayoutGeometry.Distance(p,tip));
            shrubObstacles.Add(new Disc { Center=p, Radius=reach });
            shrubWood.Add((axis,girth,tips));
        }

        private bool ShrubTouchesWood(Vector3 p, float radius)
        {
            // Radius includes the empty corners of the mesh bounds. Allow the outer leaves to mingle.
            float crown = .62f*radius, baseRoom = .35f+.25f*radius;
            float reach = Mathf.Max(crown,baseRoom);
            foreach (var wood in shrubObstacles.Near(p,reach))
            {
                if (LayoutGeometry.Distance(p,wood.Center) > wood.Radius+reach) continue;
                var (axis,girth,tips) = shrubWood[wood.Index];
                if (LayoutGeometry.SegmentDistance(p,wood.Center,axis,out _) < girth+crown) return true;
                foreach (var tip in tips)
                    if (LayoutGeometry.SegmentDistance(p,wood.Center,tip,out _) < baseRoom) return true;
            }
            return false;
        }

        // Rejects plants inside trunks, stones or logs, and overlapping solids.
        private bool Overlaps(Vector3 p, float foot, float radius, bool solid)
        {
            float trunkReach = solid ? foot : .25f*radius;
            foreach (var trunk in axes.Near(p,trunkReach))
            {
                float x = trunk.Center.x-p.x, z = trunk.Center.z-p.z, limit = (solid ? Mathf.Max(trunk.Radius,trunk.Clear) : trunk.Radius)+trunkReach;
                if (x*x+z*z < limit*limit) return true;
            }
            foreach (var other in solids.Near(p,solid ? foot : 0))
            {
                float x = other.Center.x-p.x, z = other.Center.z-p.z;
                float limit = solid ? .62f*(foot+other.Radius) : .55f*other.Radius;
                if (x*x+z*z < limit*limit) return true;
            }
            return false;
        }

        // Rest the base on the lower side of a slope without burying the model.
        private float Settle(Vector3 p, float reach, float limit)
        {
            float center = Ground(p), low = center;
            low = Mathf.Min(low,Ground(p+Vector3.right*reach));
            low = Mathf.Min(low,Ground(p-Vector3.right*reach));
            low = Mathf.Min(low,Ground(p+Vector3.forward*reach));
            low = Mathf.Min(low,Ground(p-Vector3.forward*reach));
            return Mathf.Max(low,center-limit);
        }

        private bool Open(int id) => roots.TryGetValue(id,out var shape) && shape.Open;

        // Trees to walk under stand alone: other trees and their roots leave the ways in free.
        private const float OpenRoom = 11, OpenApart = 34;
        private bool Alone(Vector3 p)
        {
            foreach (var other in treeNeighbours.Near(p,OpenRoom)) if (LayoutGeometry.Distance(p,other.Root) < (other.Clear > 0 ? OpenApart : OpenRoom)) return false;
            return true;
        }

        // For pictures: the tall bush nearest to a house, and how far it reaches.
        internal Vector3 PreviewBush(Vector3 house, out float reach)
        {
            var best = Vector3.zero; float near = float.MaxValue; reach = 1;
            foreach (var item in placements)
            {
                if (item.Hang || !Shrub(item.Id) || kit[item.Id].Height*item.Scale < 2) continue;
                float d = LayoutGeometry.Distance(item.Point,house); if (d >= near) continue;
                near = d; best = item.Point; reach = kit[item.Id].Radius*.75f*item.Scale;
            }
            return best;
        }
        private static bool Shrub(int id) => id == Env.BushA || id == Env.BushB || id == Env.BushC || id == Env.BushD || id == Env.Broadleaf || id == Env.Heliconia;
        // Leaves close to the eye fade, for the own camera only.
        private void Veil(Prototype model)
        {
            if (s.BushVeil >= 1) return;
            var made = new Dictionary<Material,Material[]>();
            foreach (var part in model.Parts)
            {
                if (!made.TryGetValue(part.Material,out var veil))
                {
                    veil = ForestWind.Veil(part.Material); if (veil == null) return;
                    foreach (var copy in veil) owner.Own(copy);
                    made.Add(part.Material,veil);
                }
                // The bounds reach into the empty corners around the leaves.
                float unit = part.Local.GetColumn(1).magnitude;
                part.Veil = veil; part.Least = s.BushVeil; part.Reach = model.Radius*.75f/unit; part.Top = model.Height/unit;
            }
        }
        // Bushes are thinned out by their spot, so that nothing else in the forest moves.
        private bool Thinned(in Placement item)
        {
            if (item.Hang || !Shrub(item.Id)) return false;
            uint spot = unchecked((uint)Mathf.RoundToInt(item.Point.x*100)*73856093u ^ (uint)Mathf.RoundToInt(item.Point.z*100)*19349663u ^ (uint)data.Seed);
            return (LayoutRandom.Mix(spot) >> 8)/16777216f >= s.Bushes;
        }

        private bool TryPlace(Placement item, float spacing)
        {
            if (Thinned(item)) return false;
            if (Open(item.Id) && !Alone(item.Point)) { item.Id = Env.CanopyB; item.Scale /= WalkUnder; }
            int id = item.Id;
            var model = kit[id];
            var kind = ForestKit.Kind(id);
            bool tree = kind == ForestKind.Tree, solid = ForestKit.Solid(id);
            Vector3 p = item.Point;
            if (p.x<0 || p.z<0 || p.x>data.MapSize.x || p.z>data.MapSize.y) return false;
            if (!item.Hang && (tree || solid || kind == ForestKind.Root) && (owner.Plan.InHole(p,1.2f) || owner.Plan.InPool(p,tree ? 1.6f : .4f))) return false;
            if (!item.Hang && id != Env.WaterPlant && owner.Plan.InPool(p,-.3f)) return false;
            if (!item.Hang && owner.Plan.InHole(p,-.6f)) return false;
            if (!item.Hang && !item.Shore && Hides(id,item.Scale) && Glade(p) < 0) return false;
            // Nothing tall in the middle of a way, so that it reads as a path between the brush. Wide places keep their islands.
            if (kind == ForestKind.Plant && !item.Hang && !item.Shore && id != Env.WaterPlant && model.Height*item.Scale > .8f)
            { float open = OpenAt(p); if (open < -.7f && open > -4.6f) return false; }
            if (tree && (data.MaskAt(p)&LayoutMask.Boundary) == 0 && !item.Shore && !Level(p,2.2f,2.6f)) return false;
            if (kind == ForestKind.Deadwood && id != Env.Stump && !item.Shore)
            {
                float half = 1.6f*item.Scale;
                var axis = Quaternion.Euler(0,item.Yaw,0)*(model.LongX ? Vector3.right : Vector3.forward)*half;
                float angle = Mathf.Clamp(Mathf.Atan2(Ground(p+axis)-Ground(p-axis),2*half)*Mathf.Rad2Deg,-22,22);
                if (model.LongX) item.Roll = angle; else item.Pitch = -angle;
            }
            float reach = Lean(item);
            float foot = model.Foot*item.Scale+reach, radius = model.Radius*item.Scale+reach;
            int x = Mathf.RoundToInt(p.x/cell), z = Mathf.RoundToInt(p.z/cell);
            bool aquatic = Aquatic(item);
            float margin = foot+cell*.71f;
            if (trail[z,x] < margin ||
                (!aquatic && (data.MaskAt(x,z)&LayoutMask.Water) != 0) ||
                (!item.Shore && water[z,x] < margin) || (solid && route[z,x] < margin) ||
                LayoutGeometry.Distance(p,data.StartCenter) < s.ClearingRadius+StartReach(id,radius) ||
                !HouseClear(p,id,item.Scale,radius)) return false;
            foreach (var c in data.Crossings)
            {
                var q = Quaternion.Inverse(c.Rotation)*(p-c.Center);
                if (Mathf.Abs(q.x) < c.Width/2+foot && Mathf.Abs(q.z) < c.Length/2+foot) return false;
            }
            if ((tree || solid) && LayoutGeometry.Distance(p,data.PlayerSpawn.position) < foot+2) return false;
            if (tree || solid)
                foreach (var spawn in data.MonsterSpawns)
                    if (LayoutGeometry.Distance(p,spawn.position) < foot+s.MonsterClearRadius) return false;
            if (tree)
            {
                if (UnderGiant(p,Mathf.Max(model.Trunk.extents.x,model.Trunk.extents.z)*item.Scale)) return false;
                foreach (var other in treeNeighbours.Near(p,Mathf.Max(spacing,OpenRoom)))
                {
                    float dx = other.Root.x-p.x, dz = other.Root.z-p.z;
                    float apart = other.Clear > 0 ? Mathf.Max(spacing,OpenRoom) : spacing;
                    if (dx*dx+dz*dz < apart*apart) return false;
                }
                if (trail[z,x] < radius+cell && model.CrownBase*item.Scale < 2.5f+radius*.45f) return false;
            }
            else if (!item.Hang && kind != ForestKind.Root && Overlaps(p,foot,radius,solid)) return false;
            if (Shrub(id) && ShrubTouchesWood(p,radius)) return false;
            if (kind == ForestKind.Cover && trail[z,x] < 4 && model.Height*item.Scale > .7f)
                item.Scale = .7f/model.Height;
            if (aquatic)
            {
                p.y = Ground(p);
                if (p.y>s.WaterLevel+.55f || water[z,x]<-1.2f) return false;
                p.y = Mathf.Max(p.y,s.WaterLevel-(id==Env.WaterPlant ? .16f : .32f)*item.Scale);
            }
            else if (!item.Hang) p.y = Settle(p,Mathf.Min(foot,1.4f)*.7f,tree ? .6f : .22f*model.Height*item.Scale);
            var rotation = Quaternion.Euler(item.Pitch,item.Yaw,item.Roll);
            bool rooty = !item.Hang && !aquatic && roots.ContainsKey(id);
            Vector2 slant = Vector2.zero;
            if (rooty)
            {
                if (!FindNeighbours(id,p,item.Scale)) return false;
                // Turn the tree until none of its roots lies on a path.
                int turn = 0; while (turn < 8 && !RootsFit(id,p,rotation,item.Scale)) { turn++; item.Yaw += 45; rotation = Quaternion.Euler(item.Pitch,item.Yaw,item.Roll); }
                if (turn == 8) return false;
                p = SeatRoots(id,p,rotation,item.Scale,out slant);
                if (tree && (data.MaskAt(p)&LayoutMask.Boundary) == 0 && Uneven(id,p,item.Scale,slant)) return false;
            }
            item.Point = p;
            var origin = item.Hang ? p-rotation*Vector3.up*(model.Height*item.Scale) : p;
            var matrix = Matrix4x4.TRS(origin,rotation,Vector3.one*item.Scale);
            if (rooty)
            {
                matrix = Matrix4x4.Translate(origin)*Slanted(slant)*Matrix4x4.Translate(-origin)*matrix;
                rooted.Add((id,matrix,item.Scale));
            }
            if (tree)
            {
                item.Axis = matrix.MultiplyPoint3x4(model.Trunk.center);
                item.Axis.y = p.y;
                item.Girth = Mathf.Max(model.Trunk.extents.x,model.Trunk.extents.z)*item.Scale;
            }
            placements.Add(item);
            foreach (var part in model.Parts) Renderer.Add(origin,matrix,part);
            Mix(id);
            Mix(Mathf.RoundToInt(origin.x*1000));
            Mix(Mathf.RoundToInt(origin.y*1000));
            Mix(Mathf.RoundToInt(origin.z*1000));
            Mix(Mathf.RoundToInt(item.Yaw*100));
            Mix(Mathf.RoundToInt(item.Pitch*100));
            Mix(Mathf.RoundToInt(item.Roll*100));
            Mix(Mathf.RoundToInt(item.Scale*1000));
            if (tree)
            {
                trees.Add(item);
                float rootReach = Reach(id,item.Scale);
                var tips = World(id,p,rotation,item.Scale);
                feet.Add((p,tips,rootReach));
                ReserveWood(p,item.Axis,item.Girth,tips);
                // Include the offset between the root and trunk, and the extra room around walk-through trees.
                float padding = Mathf.Max(rootReach,LayoutGeometry.Distance(p,item.Axis)+item.Girth);
                treeNeighbours.Add(new Disc { Root=p, Center=p, Radius=padding, Clear=Open(id) ? OpenApart : 0 });
                axes.Add(new Disc { Root = p, Center = item.Axis, Radius = item.Girth, Clear = Open(id) ? 4.4f*item.Scale : 0 });
                var trunk = Renderer.gameObject.AddComponent<CapsuleCollider>();
                trunk.center = matrix.MultiplyPoint3x4(model.Trunk.center);
                trunk.radius = item.Girth;
                trunk.height = model.Trunk.size.y*item.Scale;
                // Under an open tree there is room. In the others this core keeps everyone out of the hollow shape.
                float covered = Open(id) && rooty ? (BodyTop-.6f)*item.Scale : 0;
                trunk.height -= covered; trunk.center += Vector3.up*(covered/2);
            }
            if (solid)
            {
                solids.Add(new Disc { Root = p, Center = p, Radius = foot });
                var body = new GameObject(kind == ForestKind.Deadwood ? "Log" : "Stone");
                body.transform.SetParent(Renderer.transform,false);
                body.transform.SetPositionAndRotation(p,rotation);
                var box = body.AddComponent<BoxCollider>();
                box.size = model.Solid.size*item.Scale;
                box.center = model.Solid.center*item.Scale;
            }
            return true;
        }
    }
}
