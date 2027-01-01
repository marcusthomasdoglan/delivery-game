#if DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeliveryGame.Testing
{
    // Where a player may not go: up the ridge around the map.
    public sealed partial class PlaytestBot
    {
        private IEnumerator Limits()
        {
            yield return OpenCoop(); UseGivenMap(); Begin(true);
            yield return Until(() => Playing && Boat != null && Me.IsSeated, 60);
            Check("a run starts", ok, Status); if (!ok) yield break;
            yield return new WaitForSeconds(1);
            Me.StandUp(Me.transform.position); yield return new WaitForSeconds(.5f);

            var plan = Forests.Plan; float band = Forests.Settings.BoundaryBand, size = Forests.Settings.MapSize.x;
            int runsAt = 0, past = 0; float furthest = float.MaxValue;
            foreach (var way in new[] { Vector3.left, Vector3.right, Vector3.back, Vector3.forward })
                for (int i = 0; i < 4; i++)
                {
                    var along = new Vector3(Mathf.Abs(way.z), 0, Mathf.Abs(way.x)); var middle = new Vector3(size / 2, 0, size / 2);
                    var from = Vector3.zero; bool found = false;
                    for (int k = 0; k < 120 && !found; k++)
                    {
                        from = middle + way * (size / 2 - band - 5) + along * ((i - 1.5f) * 160 + k * 1.1f - 60);
                        found = plan.ShoreAt(from) > 8 && Clear(from, from + way * 5.5f, .5f);
                    }
                    if (!found) continue;
                    runsAt++; from.y = Forests.Dressing.Ground(from) + .1f; yield return PutAt(from); yield return LookAt(() => Me.transform.position + way * 10 + Vector3.up * 1.5f);
                    Hold(Key.W, true); Hold(Key.LeftShift, true); float least = float.MaxValue;
                    for (float end = Time.time + 4; Time.time < end;) { yield return Tap(Key.Space); least = Mathf.Min(least, plan.Edge(Me.transform.position)); }
                    if (runsAt == 1) yield return PlayerShot("limits-edge");
                    LetGo(); furthest = Mathf.Min(furthest, least); if (least < band - .6f) past++;
                }
            Check("nobody climbs the ridge around the map", runsAt >= 12 && past == 0 && furthest < band + 1, $"{runsAt} runs with jumps, {past} got past, closest {furthest:F1} m from the edge (ridge starts at {band:F0})");
        }
        // No trunk, root or stone between two places at chest height.
        private static bool Clear(Vector3 from, Vector3 to, float wide)
        {
            for (float t = 0; t <= 1; t += .1f)
            {
                var p = Vector3.Lerp(from, to, t); p.y = Forests.Dressing.Ground(p);
                foreach (var hit in Physics.OverlapCapsule(p + Vector3.up * .65f, p + Vector3.up * .75f, wide * .9f, ~0, QueryTriggerInteraction.Ignore)) if (!(hit is TerrainCollider) && !hit.name.StartsWith("MapBoundary")) return false;
            }
            return true;
        }
    }
}
#endif
