using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryGame.World
{
    // Draws the animals and remembers which flocks have flown off. Each copy of the game does this for itself.
    public sealed partial class ForestRenderer
    {
        internal enum Life { Butterflies, Fish, Birds }
        private const float FlightSeconds = 8, Homesick = 50, HomeDistance = 26, ShyOfCamera = 5, AwakeAbove = .3f;
        private static readonly int Since = Shader.PropertyToID("_Since"), Away = Shader.PropertyToID("_Away");
        private static readonly float[] LifeDistance = { 45, 40, 75 };
        private sealed class Flock
        {
            public Vector3 Middle, Away = Vector3.forward; public Mesh Mesh; public Material Material;
            // When they took off; below 0 while they sit.
            public float Left = -1; public readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();
        }
        private readonly List<(Life Kind, Mesh Mesh, Material Material)> herds = new List<(Life, Mesh, Material)>();
        private readonly List<Flock> flocks = new List<Flock>();
        private bool woken;
        internal int Flocks => flocks.Count;
        // For the play tests and pictures.
        internal IEnumerable<(Vector3 Middle, bool Sits)> Macaws { get { foreach (var f in flocks) yield return (f.Middle,f.Left < 0); } }
        private static float Now => Application.isPlaying ? Time.time : Time.realtimeSinceStartup;

        internal void AddLife(Life kind, Mesh mesh, Material material) => herds.Add((kind,mesh,material));
        internal void AddFlock(Vector3 middle, Mesh mesh, Material material) => flocks.Add(new Flock { Middle = middle, Mesh = mesh, Material = material });

        // Somebody is this close: the birds that sit within reach leave, away from there.
        internal void Startle(Vector3 from, float reach)
        {
            foreach (var flock in flocks)
            {
                if (flock.Left >= 0) continue;
                var away = flock.Middle-from; if (away.sqrMagnitude > reach*reach) continue;
                Leave(flock,away);
            }
        }
        private static void Leave(Flock flock, Vector3 away)
        {
            away.y = 0; flock.Away = away.sqrMagnitude > .01f ? away.normalized : Vector3.forward; flock.Left = Now;
        }

        private void DrawLife(Camera camera)
        {
            if (look == null) return;
            var eye = camera.transform.position; bool awake = look.Life > AwakeAbove, playing = Application.isPlaying; float now = Now;
            foreach (var (kind,mesh,material) in herds)
            {
                float strength = kind == Life.Butterflies ? look.Life : 1, reach = LifeDistance[(int)kind];
                if (strength < .02f || mesh.bounds.SqrDistance(eye) > reach*reach || !GeometryUtility.TestPlanesAABB(view,mesh.bounds)) continue;
                material.SetFloat(Strength,strength); Show(camera,mesh,material,mesh.bounds,null);
            }
            foreach (var flock in flocks)
            {
                float far = (flock.Middle-eye).sqrMagnitude;
                if (playing)
                {
                    // Birds that wake up elsewhere at night are simply not there yet.
                    if (!woken && !awake) flock.Left = now-FlightSeconds-Homesick;
                    else if (flock.Left < 0 && (!awake || far < ShyOfCamera*ShyOfCamera)) Leave(flock,flock.Middle-eye);
                    else if (flock.Left >= 0 && awake && now-flock.Left > Homesick && far > HomeDistance*HomeDistance && !GeometryUtility.TestPlanesAABB(view,flock.Mesh.bounds)) flock.Left = -1;
                }
                float since = flock.Left < 0 ? -1 : now-flock.Left;
                if (since > FlightSeconds || far > LifeDistance[2]*LifeDistance[2]) continue;
                var bounds = flock.Mesh.bounds; if (since >= 0) bounds.Encapsulate(new Bounds(flock.Middle+flock.Away*(3.2f*since)+Vector3.up*(2*since),new Vector3(9+8*since,6+5*since,9+8*since)));
                if (!GeometryUtility.TestPlanesAABB(view,bounds)) continue;
                flock.Block.SetFloat(Since,since); flock.Block.SetVector(Away,flock.Away); Show(camera,flock.Mesh,flock.Material,bounds,flock.Block);
            }
            woken = true;
        }
        private static void Show(Camera camera, Mesh mesh, Material material, Bounds bounds, MaterialPropertyBlock block) =>
            Graphics.RenderMesh(new RenderParams(material) { camera = camera, worldBounds = bounds, receiveShadows = true, matProps = block,
                shadowCastingMode = ShadowCastingMode.Off, lightProbeUsage = LightProbeUsage.Off },mesh,0,Matrix4x4.identity);
    }
}
