using System.Collections.Generic;
using DeliveryGame.Shared;
using UnityEngine;

namespace DeliveryGame.World
{
    // Breaks up the green carpet: patches of fallen leaves with wood sorrel, moss cushions and mushrooms,
    // mostly in the shade and around the feet of the big trees. Nothing here has a collider.
    public sealed partial class ForestDressing
    {
        private const float LitterCell = .5f;
        private Material[] floorSurfaces = new Material[0];
        private bool[] litter;
        private int litterX, litterZ, cushions, mushrooms;

        // Sorrel grows in drifts among the leaves.
        private static bool Sorrel(Vector3 p, float pick) =>
            Mathf.PerlinNoise(p.x*.23f+31,p.z*.23f+67)+.25f*(pick-.5f) > .56f;
        private bool Littered(Vector3 p) => litter != null &&
            litter[Mathf.Clamp((int)(p.z/LitterCell),0,litterZ-1)*litterX+Mathf.Clamp((int)(p.x/LitterCell),0,litterX-1)];

        // How the ground sounds under a foot: what lies on it counts, not the paint hidden beneath the plants.
        internal Footing FootingAt(Vector3 p)
        {
            if (p.x < 0 || p.z < 0 || p.x > data.MapSize.x || p.z > data.MapSize.y) return Footing.Grass;
            if (Smoothed(water,p) < 2.5f) return Footing.Mud;
            if (Weight(Biome.Swamp,p) > .5f) return Footing.Mud;
            if (Littered(p)) return Footing.Leaves;
            var terrain = data.Terrain.terrainData; int size = terrain.alphamapResolution;
            var paint = terrain.GetAlphamaps(Mathf.Clamp((int)(p.x/data.MapSize.x*size),0,size-1),Mathf.Clamp((int)(p.z/data.MapSize.y*size),0,size-1),1,1);
            // Worn patches of the trail.
            return paint[0,0,1] > .28f ? Footing.Mud : Footing.Grass;
        }

        // Under trees to walk under, and between the roots of the others, it is so dark that bare soil and fallen leaves look like
        // a black hole. Low, bright green grows there instead, over the whole foot, also in the middle.
        private bool[] feetGreen;
        private bool AtFoot(Vector3 p) => feetGreen != null &&
            feetGreen[Mathf.Clamp((int)(p.z/LitterCell),0,litterZ-1)*litterX+Mathf.Clamp((int)(p.x/LitterCell),0,litterX-1)];
        private void GreenFeet()
        {
            feetGreen = new bool[litterX*litterZ];
            foreach (var tree in trees)
            {
                if (!roots.ContainsKey(tree.Id)) continue;
                float reach = Open(tree.Id) ? Reach(tree.Id,tree.Scale)+.8f : Mathf.Max(tree.Girth+.9f,Reach(tree.Id,tree.Scale)+.4f); var middle = Open(tree.Id) ? tree.Point : tree.Axis;
                int x0 = Mathf.Max(0,(int)((middle.x-reach)/LitterCell)), x1 = Mathf.Min(litterX-1,(int)((middle.x+reach)/LitterCell));
                int z0 = Mathf.Max(0,(int)((middle.z-reach)/LitterCell)), z1 = Mathf.Min(litterZ-1,(int)((middle.z+reach)/LitterCell));
                for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                    // A ragged edge.
                    if (LayoutGeometry.Distance(middle,new Vector3((x+.5f)*LitterCell,0,(z+.5f)*LitterCell)) < reach-.9f*Mathf.PerlinNoise(x*.7f+3,z*.7f+8)) feetGreen[z*litterX+x] = true;
            }
        }

        // Decides where leaves have piled up. Reads only the seed and what already grows there.
        private void SpreadLitter()
        {
            litterX = Mathf.CeilToInt(data.MapSize.x/LitterCell); litterZ = Mathf.CeilToInt(data.MapSize.y/LitterCell);
            GreenFeet();
            if (s.Litter <= 0) { litter = null; return; }
            litter = new bool[litterX*litterZ];
            var rng = new LayoutRandom(data.Seed,121);
            float ox = rng.Range(0f,400f), oz = rng.Range(0f,400f);
            var near = new float[litterX*litterZ];
            foreach (var tree in trees)
            {
                if (!ForestKit.Emergent(tree.Id) || rng.Unit() < .3f) continue;
                float reach = tree.Girth+rng.Range(1.6f,3.4f);
                int x0 = Mathf.Max(0,(int)((tree.Axis.x-reach)/LitterCell)), x1 = Mathf.Min(litterX-1,(int)((tree.Axis.x+reach)/LitterCell));
                int z0 = Mathf.Max(0,(int)((tree.Axis.z-reach)/LitterCell)), z1 = Mathf.Min(litterZ-1,(int)((tree.Axis.z+reach)/LitterCell));
                for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                {
                    float d = LayoutGeometry.Distance(tree.Axis,new Vector3((x+.5f)*LitterCell,0,(z+.5f)*LitterCell));
                    near[z*litterX+x] = Mathf.Max(near[z*litterX+x],1-d/reach);
                }
            }
            System.Threading.Tasks.Parallel.For(0,litterZ,z => { for (int x = 0; x < litterX; x++)
            {
                var p = new Vector3((x+.5f)*LitterCell,0,(z+.5f)*LitterCell);
                float patch = Mathf.PerlinNoise(p.x*.115f+ox,p.z*.115f+oz)+.3f*(Mathf.PerlinNoise(p.x*.6f+oz,p.z*.6f+ox)-.5f);
                // Bank mud and the short grass at doors and in the clearing stay as they are.
                if (feetGreen[z*litterX+x] || Sample(water,p) < 2.5f || LayoutGeometry.Distance(p,data.StartCenter) < s.ClearingRadius) continue;
                litter[z*litterX+x] = patch+.1f*Zone(p)+.5f*near[z*litterX+x] > 1-.4f*Mathf.Clamp(s.Litter,0,1.5f)-.02f;
            } });
        }

        private static ForestSkin Skin(int id) => ForestKit.Kind(id) switch
        {
            ForestKind.Tree => ForestSkin.Tree, ForestKind.Vine => ForestSkin.Liana, ForestKind.Deadwood or ForestKind.Root => ForestSkin.Wood,
            ForestKind.Plant => ForestSkin.Plant, ForestKind.Cover => ForestSkin.Plant, _ => ForestSkin.Stone
        };

        // Wind for what is soft, moss for what is old. Heights and distances come from the measured model.
        private void Enliven(int id, Prototype model, Material material)
        {
            ForestWind.Made(material,Skin(id));
            float wind = s.Wind;
            if (roots.TryGetValue(id,out var foot)) ForestWind.Rooted(material,FollowTop,foot.Lift,groundMap,data.MapSize.x);
            switch (ForestKit.Kind(id))
            {
                case ForestKind.Tree:
                    if (wind > 0) ForestWind.Sway(material,model.CrownBase*.8f,model.Height,(id == Env.Palm ? .65f : .55f)*wind,.06f*wind,model.Trunk.extents.x,model.Radius);
                    ForestWind.Mossy(material,s.Moss,id == Env.Palm ? 1.5f : 3.5f,Mathf.Min(4,model.CrownBase*.8f));
                    break;
                case ForestKind.Plant: case ForestKind.Cover:
                    if (wind > 0) ForestWind.Sway(material,.05f,Mathf.Max(.4f,model.Height),.15f*wind,.03f*wind);
                    break;
                case ForestKind.Vine:
                    if (wind > 0) ForestWind.Sway(material,model.Height,-model.Downward-.1f,.3f*wind,.03f*wind);
                    break;
                default: ForestWind.Mossy(material,s.Moss,.9f,100); break;
            }
        }

        private Matrix4x4 Lay(Vector3 p, float yaw, Vector3 size, float sink)
        {
            float y = Floor(p.x,p.z,out float slopeX,out float slopeZ);
            var up = new Vector3(-slopeX,1,-slopeZ).normalized;
            return Matrix4x4.TRS(new Vector3(p.x,y-sink,p.z),Quaternion.FromToRotation(Vector3.up,up)*Quaternion.Euler(0,yaw,0),size);
        }

        private void FloorDetails()
        {
            cushions = mushrooms = 0;
            if (litter == null) return;
            var rng = new LayoutRandom(data.Seed,122);
            Material Surface(int i)
            {
                var saved = s.FloorMaterials != null && i < s.FloorMaterials.Length ? s.FloorMaterials[i] : null;
                return owner.Own(saved ? new Material(saved) : i == 0 ? FloorKit.Moss(texture => owner.Own(texture)) :
                    i == 1 ? FloorKit.Caps(texture => owner.Own(texture)) : FloorKit.GlowCaps(texture => owner.Own(texture)));
            }
            Material moss = Surface(0), cap = Surface(1);
            Material bright = Surface(2);
            floorSurfaces = new[] { moss, cap, bright };
            Renderer.ShineAtNight(bright,new Color(.2f,.95f,.72f));
            ForestWind.Made(moss,ForestSkin.Moss);
            var domes = new ForestRenderer.Part[3]; var caps = new ForestRenderer.Part[6];
            for (int i = 0; i < 3; i++)
            {
                domes[i] = new ForestRenderer.Part { Local = Matrix4x4.identity, Mesh = owner.Own(FloorKit.Cushion(i)), Material = moss, Far = s.PlantDistance, Shadow = 20 };
                caps[i] = new ForestRenderer.Part { Local = Matrix4x4.identity, Mesh = owner.Own(FloorKit.Mushrooms(i)), Material = cap, Far = s.CoverDistance, Shadow = 20 };
                caps[i+3] = new ForestRenderer.Part { Local = Matrix4x4.identity, Mesh = caps[i].Mesh, Material = bright, Far = s.CoverDistance, Shadow = 20 };
            }
            bool Free(Vector3 p) => p.x > 1 && p.z > 1 && p.x < data.MapSize.x-1 && p.z < data.MapSize.y-1 && (Littered(p) || AtFoot(p)) &&
                !Buried(p) && Sample(trail,p) > .3f && !OnDeck(p,1) && HouseGap(p,out bool door) > 1 && !door;
            void Cushion(Vector3 p, float width)
            {
                float yaw = rng.Unit()*360, tall = width*rng.Range(.5f,.85f), squash = rng.Range(.75f,1.2f); int shape = rng.Range(0,3);
                if (!Free(p)) return;
                var matrix = Lay(p,yaw,new Vector3(width,tall,width*squash),.04f*width);
                Renderer.Add(matrix.GetColumn(3),matrix,domes[shape]); cushions++;
                Mix(shape); Mix(Mathf.RoundToInt(p.x*1000)); Mix(Mathf.RoundToInt(p.z*1000));
            }
            void Mushroom(Vector3 p, float size)
            {
                float yaw = rng.Unit()*360; int shape = rng.Range(0,3);
                // About one group in three glows after dark.
                if (Mathf.PerlinNoise(p.x*.09f+13,p.z*.09f+41) > .56f) shape += 3;
                // Sorrel would hide them, and on a cliff they would seem to float.
                Floor(p.x,p.z,out float slopeX,out float slopeZ);
                if (!Free(p) || Sorrel(p,.5f) || slopeX*slopeX+slopeZ*slopeZ > .4f) return;
                var matrix = Lay(p,yaw,Vector3.one*size,.02f);
                Renderer.Add(matrix.GetColumn(3),matrix,caps[shape]); mushrooms++;
                Mix(shape); Mix(Mathf.RoundToInt(p.x*1000)); Mix(Mathf.RoundToInt(p.z*1000));
            }
            // Around the big trees, then loose groups wherever leaves lie.
            foreach (var tree in trees)
            {
                if (!ForestKit.Emergent(tree.Id)) continue;
                for (int i = rng.Range(2,6); i > 0; i--) Cushion(tree.Axis+Heading(rng.Unit()*360)*(tree.Girth+rng.Range(.1f,2.2f)),rng.Range(.45f,1.1f));
                if (rng.Unit() < .6f) Mushroom(tree.Axis+Heading(rng.Unit()*360)*(tree.Girth+rng.Range(.2f,1.3f)),rng.Range(1.2f,2.4f));
            }
            for (int i = 0; i < 5200; i++)
            {
                var p = new Vector3(rng.Unit()*data.MapSize.x,0,rng.Unit()*data.MapSize.y);
                bool grows = rng.Unit() < .4f; int count = rng.Range(1,5);
                if (!Free(p)) continue;
                if (grows) Mushroom(p,rng.Range(1,2f));
                else for (int j = 0; j < count; j++) Cushion(p+Heading(rng.Unit()*360)*(j*rng.Range(.35f,.6f)),rng.Range(.4f,1f));
            }
        }

        private void ValidateFloor(RainforestValidationResult result)
        {
            if (litter == null) return;
            int land = 0, leaves = 0;
            for (int z = 0; z < litterZ; z += 2) for (int x = 0; x < litterX; x += 2)
            {
                var p = new Vector3((x+.5f)*LitterCell,0,(z+.5f)*LitterCell);
                if ((data.MaskAt(p)&LayoutMask.Water) != 0) continue;
                land++; if (Littered(p)) leaves++;
            }
            float share = leaves/(float)Mathf.Max(1,land);
            var steps = new int[6]; int asked = 0;
            for (float z = 6; z < data.MapSize.y-6; z += 3) for (float x = 6; x < data.MapSize.x-6; x += 3)
            {
                var p = new Vector3(x,0,z); if ((data.MaskAt(p)&LayoutMask.Water) != 0) continue;
                asked++; steps[(int)FootingAt(p)]++;
            }
            float Part(Footing ground) => steps[(int)ground]/(float)Mathf.Max(1,asked);
            result.Check("ground underfoot",Part(Footing.Grass) > .3f && Part(Footing.Leaves) > .1f && Part(Footing.Mud) > .02f,
                $"grass {Part(Footing.Grass):P0}, leaves {Part(Footing.Leaves):P0}, mud {Part(Footing.Mud):P0}");
            // In a player build a material can lose the glow that it has in the editor.
            int dull = 0;
            foreach (var material in floorSurfaces) if (!material.IsKeywordEnabled("_EMISSION") || !material.GetTexture("_EmissionMap")) dull++;
            result.Check("forest floor glow",dull == 0,$"surfaces without emission={dull}/{floorSurfaces.Length}");
            result.Check("forest floor",share > .1f && share < .6f && cushions > 500 && mushrooms > 200,
                $"fallen leaves on {share:P0} of the land, {cushions} moss cushions, {mushrooms} groups of mushrooms");
        }
    }
}
