#if DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using DeliveryGame.Shared;
using DeliveryGame.World;
using UnityEngine;

namespace DeliveryGame.Testing
{
    public sealed partial class PlaytestBot
    {
        // The animals are in the build, and birds mind loud steps but not quiet ones.
        private IEnumerator Wildlife(RainforestMapGenerator generator, Camera camera)
        {
            var shader = Resources.Load<Shader>("ForestLife");
            Check("animals can be drawn", shader != null && shader.isSupported, shader != null ? shader.name : "missing");
            var forest = generator.Dressing.Renderer; generator.ShowTime(DayPhase.Day, .4f);
            var flocks = forest.Macaws.ToList(); int sitting = flocks.Count(f => f.Sits);
            Check("birds sit in the forest", flocks.Count >= 10 && sitting > flocks.Count / 2, $"{sitting} of {flocks.Count} flocks");
            int one = flocks.FindIndex(f => f.Sits); if (one < 0) yield break;
            var at = flocks[one].Middle; bool Sits() => forest.Macaws.ElementAt(one).Sits;
            var side = Vector3.forward * 7;
            for (int i = 0; i < 12; i++) { side = Quaternion.Euler(0, i * 30, 0) * Vector3.forward * 7; if (!Physics.Linecast(at + side + Vector3.up * 1.6f, at + Vector3.up * .8f)) break; }
            camera.transform.position = at + side + Vector3.up * 1.6f; camera.transform.LookAt(at + Vector3.up * .5f);
            yield return FrameShot("life-birds", camera);
            generator.CurrentLayout.Disturb(at + side, .25f); yield return null; Check("birds ignore sneaking 7 m away", Sits());
            generator.CurrentLayout.Disturb(at + side, .9f); yield return null; Check("birds fly from running 7 m away", !Sits());
            yield return new WaitForSeconds(.9f); yield return FrameShot("life-birds-fly", camera);
            yield return Speed("among flowers and animals", camera);
            generator.ShowTime(DayPhase.Night, .5f); forest.Draw(camera, false); yield return null;
            Check("birds are gone at night", forest.Macaws.All(f => !f.Sits)); generator.ShowTime(DayPhase.Day, .4f);
        }
    }
}
#endif
