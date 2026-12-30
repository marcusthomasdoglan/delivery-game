#if DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using DeliveryGame.Gameplay;
using DeliveryGame.Shared;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeliveryGame.Testing
{
    // Flashlights and lantern: two players in the forest at night.
    public sealed partial class PlaytestBot
    {
        private static HandLight MyLight => Me.GetComponent<HandLight>();
        private static HandLight OtherLight => FirstPersonPlayer.Active.FirstOrDefault(p => p != Me)?.GetComponent<HandLight>();
        private static bool Lit(HandLight light) => light != null && light.IsLit && light.Bulb != null && light.Bulb.isActiveAndEnabled && light.Bulb.intensity > 0;
        private static bool Dark(HandLight light) => light != null && !light.IsLit && light.Bulb == null;

        // Open ground with a clear view of the first house, and room for the other player on the way there.
        private bool FindOpenSpot(out Vector3 mine, out Vector3 other)
        {
            Physics.SyncTransforms();
            for (float away = 11; away >= 5; away -= 1)
                for (int angle = 0; angle < 360; angle += 12)
                {
                    var from = Quaternion.Euler(0, angle, 0) * Vector3.forward; var side = Vector3.Cross(Vector3.up, from);
                    if (!Clear(HousePoint(0) + from * away, out mine) || !Clear(mine - from * 2.6f + side * 1.3f, out other)) continue;
                    var eye = mine + Vector3.up; var line = HousePoint(1.2f) - eye;
                    if (!Physics.SphereCast(eye, .35f, line, out _, line.magnitude - 1.5f, ~0, QueryTriggerInteraction.Ignore) &&
                        Leafless(mine, mine - from * 3) && Leafless(mine, other)) return true;
                }
            mine = other = default; return false;
        }
        // Plants have no colliders, so ask the forest whether any stand in the view.
        private bool Leafless(Vector3 from, Vector3 to)
        {
            for (int i = 0; i <= 6; i++) if (Forests.Dressing.Overgrown(Vector3.Lerp(from, to, i / 6f), .9f)) return false;
            return true;
        }
        private bool Clear(Vector3 at, out Vector3 ground)
        {
            ground = at;
            var terrain = Terrain.activeTerrain; ground.y = terrain.SampleHeight(at) + terrain.transform.position.y;
            return !runs.CurrentLayout.WaterAt(ground, out _) && Mathf.Abs(ground.y - HousePoint(0).y) < 2.5f &&
                !Physics.OverlapCapsule(ground + Vector3.up * 1.1f, ground + Vector3.up * 2.5f, .7f, ~0, QueryTriggerInteraction.Ignore).Any(c => !(c is TerrainCollider));
        }
        private IEnumerator PutAt(Vector3 spot)
        {
            var controller = Me.GetComponent<CharacterController>();
            controller.enabled = false;
            Me.GetComponent<OwnerNetworkTransform>().Teleport(spot + Vector3.up * .1f, Me.transform.rotation, Me.transform.localScale);
            controller.enabled = true;
            yield return new WaitForSeconds(1);
        }
        private Vector3 HousePoint(float up) => runs.CurrentLayout.DeliveryPoints[0].DropOff.position + Vector3.up * up;

        private IEnumerator LightHost()
        {
            yield return OpenCoop(); Begin(true);
            yield return Until(() => Playing, 40); Check("host starts", ok, Status); if (!ok) yield break;
            Signal("l_up"); yield return Await("l_joined", 60);
            Check("everyone starts with the light put away", Dark(MyLight) && Dark(OtherLight));
            Check("a lantern and three flashlights to upgrade through", MyLight.LevelCount == 4 && MyLight.Level == 0, MyLight.LevelCount);
            Clock.SkipAhead(); Clock.SkipAhead(); yield return new WaitForSeconds(.5f);
            Check("it is night", Clock.Phase == DayPhase.Night, Clock.Phase);
            yield return PlayerShot("boat-dark"); float boatDark = brightness;
            yield return Tap(Key.Q); yield return null;
            Check("Q takes out the lantern first", Lit(MyLight) && MyLight.Level == 0 && MyLight.Bulb.type == LightType.Point);
            yield return PlayerShot("boat-lantern");
            yield return Tap(Key.Q); yield return null;
            Check("the same key puts it away", Dark(MyLight));

            var wallet = CrewWallet.Find(Net);
            Check("the boat offers the next light and the crew starts poor", wallet != null && wallet.Money == 0 && MyLight.Offer.Contains("Old flashlight: $40"), MyLight.Offer);
            yield return Tap(Key.B); yield return new WaitForSeconds(.3f);
            Check("nothing is sold without money", MyLight.Level == 0 && wallet.Money == 0, wallet.Money);
            wallet.Add(130); yield return null; yield return null;
            Check("the offer changes once there is enough", MyLight.Offer == "B: buy Old flashlight for $40", MyLight.Offer);
            yield return Tap(Key.B); yield return new WaitForSeconds(.3f);
            Check("B buys one level and takes the money", MyLight.Level == 1 && wallet.Money == 90, $"level {MyLight.Level}, ${wallet.Money} left");
            Signal("l_buy"); yield return Await("l_bought", 20);
            Check("another player buys from the same money", OtherLight.Level == 1 && MyLight.Level == 1 && wallet.Money == 50, $"${wallet.Money} left");
            MyLight.SetLevel(0); OtherLight.SetLevel(0); wallet.Add(500);
            Signal("l_walk"); yield return Await("l_out", 30);
            foreach (var p in FirstPersonPlayer.Active.ToArray()) if (p.IsSeated) p.GetType().GetMethod("StandUp", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(p, new object[] { p.transform.position });
            yield return new WaitForSeconds(.5f);
            bool open = FindOpenSpot(out var mine, out var beside); Check("found open ground by a house", open, V(mine)); if (!open) yield break;
            yield return PutAt(mine); Check("no shopping away from the boat", MyLight.Offer == "", MyLight.Offer); yield return Tap(Key.B); yield return new WaitForSeconds(.3f); Check("B does nothing there", MyLight.Level == 0 && wallet.Money == 550, wallet.Money);
            Signal("l_stand", V(beside)); yield return Await("l_stood", 20);
            yield return LookAt(() => HousePoint(1.2f));
            yield return PlayerShot("walk-dark"); float dark = brightness;
            yield return Speed("night, no light", Me.PlayerCamera); Me.PlayerCamera.enabled = true;
            var seen = new float[4]; var reach = new float[4];
            yield return Tap(Key.Q);
            for (int level = 0; level < 4; level++)
            {
                MyLight.SetLevel(level); yield return new WaitForSeconds(.3f);
                Check($"level {level + 1} is in the hand", MyLight.Level == level && Lit(MyLight) && (MyLight.Bulb.type == LightType.Spot) == level > 0, $"reaches {MyLight.Bulb.range} m"); reach[level] = MyLight.Bulb.range;
                yield return PlayerShot("walk-level-" + (level + 1)); seen[level] = brightness;
            }
            yield return Speed("night, best flashlight", Me.PlayerCamera); Me.PlayerCamera.enabled = true;
            Signal("l_best"); yield return Await("l_best_ok", 20);
            Check("each upgrade reaches further, and each flashlight is brighter", seen[0] > dark && seen[2] > seen[1] && seen[3] > seen[2] && reach[0] < reach[1] && reach[1] < reach[2] && reach[2] < reach[3],
                $"average brightness of 255: no light {dark:F1}, lantern {seen[0]:F1}, flashlights {seen[1]:F1}, {seen[2]:F1}, {seen[3]:F1}; on the boat {boatDark:F1}");
            yield return LookAt(() => OtherLight.transform.position + Vector3.up * .7f); yield return new WaitForSeconds(.5f); yield return PlayerShot("close-up");
            Check("the beam eases off on a player up close", MyLight.Bulb.intensity < 50, MyLight.Bulb.intensity);
            // Any direction with nothing close by.
            var eye = Me.PlayerCamera.transform.position; var clearWay = Enumerable.Range(0, 48).Select(k => Quaternion.Euler(-20 - k / 24 * 25, k * 15, 0) * Vector3.forward).FirstOrDefault(w => !Physics.SphereCast(eye, .6f, w, out _, 12, ~0, QueryTriggerInteraction.Ignore));
            yield return LookAt(() => eye + clearWay * 12); yield return new WaitForSeconds(.6f); float far = MyLight.Bulb.intensity;
            yield return LookAt(() => Me.transform.position + Me.transform.forward * 1.5f); yield return new WaitForSeconds(.6f);
            Check("and on the ground at your feet, not in the distance", MyLight.Bulb.intensity < 50 && far > 100, $"{MyLight.Bulb.intensity:F0} against {far:F0}");
            yield return LookAt(() => HousePoint(1.2f));
            MyLight.SetLevel(0); OtherLight.SetLevel(1);
            Signal("l_lantern"); yield return Await("l_lantern_ok", 20);
            // The other player's lights, as seen from here.
            yield return LookAt(() => OtherLight.transform.position + Vector3.up * .7f);
            yield return Until(() => Lit(OtherLight), 10); Check("host sees the other player's flashlight", ok);
            yield return Until(() => OtherLight.Bulb != null && Mathf.Abs(Mathf.DeltaAngle(0, OtherLight.Bulb.transform.eulerAngles.x) - 25) < 4, 5);
            Check("it points where they look", ok, OtherLight.Bulb != null ? OtherLight.Bulb.transform.eulerAngles.x : -1);
            yield return PlayerShot("other-flashlight"); OtherLight.SetLevel(0);
            yield return Until(() => Lit(OtherLight) && OtherLight.Level == 0, 10); Check("host sees the other player's lantern", ok);
            yield return new WaitForSeconds(.3f); yield return PlayerShot("other-lantern");
            var item = Items.First(); item.GetType().GetMethod("Take", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.Invoke(item, new object[] { Hands });
            MyLight.SetLevel(1); yield return new WaitForSeconds(.4f);
            Check("a light can be used while carrying a package", Hands.IsHoldingPackage && Lit(MyLight), Hands.IsHoldingPackage);
            yield return LookAt(() => HousePoint(1.2f)); yield return PlayerShot("walk-carrying");
            Signal("l_done"); yield return Await("l_done_ok", 20);
        }

        private IEnumerator LightClient()
        {
            yield return OpenCoop(); yield return Await("l_up", 40); Begin(false);
            yield return Until(() => Playing && OtherLight != null, 40); Check("client joins", ok, Status); if (!ok) yield break;
            yield return new WaitForSeconds(.5f); Signal("l_joined");
            yield return Await("l_buy", 60); yield return new WaitForSeconds(.3f);
            Check("client sees the crew's money", CrewWallet.Find(Net).Money == 90, CrewWallet.Find(Net).Money);
            yield return Tap(Key.B); yield return Until(() => MyLight.Level == 1, 3); Check("client buys a light", ok, MyLight.Level); Signal("l_bought");
            yield return Await("l_walk", 60); Signal("l_out"); yield return Await("l_stand", 30);
            yield return PutAt(V(Received("l_stand"))); Signal("l_stood");
            yield return Await("l_best", 90); yield return new WaitForSeconds(.4f);
            Check("client sees the host's upgraded flashlight", Lit(OtherLight) && OtherLight.Level == 3, OtherLight.Level);
            Check("an upgrade is per player", MyLight.Level == 0, MyLight.Level); Signal("l_best_ok");
            yield return Await("l_lantern", 30); yield return new WaitForSeconds(.4f);
            Check("client sees the host's lantern", Lit(OtherLight) && OtherLight.Level == 0);
            yield return LookAt(() => Me.PlayerCamera.transform.position + Quaternion.Euler(25, Quaternion.LookRotation(Vector3.ProjectOnPlane(OtherLight.transform.position - Me.transform.position, Vector3.up)).eulerAngles.y + 60, 0) * Vector3.forward);
            yield return Tap(Key.Q); Check("client takes the light out", Lit(MyLight) && MyLight.Level == 1, MyLight.Level); Signal("l_lantern_ok");
            yield return Await("l_done", 60); yield return new WaitForSeconds(.3f);
            Check("client sees the host's first flashlight", Lit(OtherLight) && OtherLight.Level == 1); Signal("l_done_ok");
        }
    }
}
#endif
