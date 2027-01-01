using DeliveryGame.Shared;
using UnityEngine;

namespace DeliveryGame.Gameplay
{
    // Hand over hand along a vine, with the legs kicking below. The courier's arms are short, so they stretch under the weight.
    public sealed partial class CourierAnimator
    {
        private const float Longest = 2.8f; // How far an arm may stretch.
        private float hang;
        private Vine lastVine;
        private float lastAt;

        private void Climbing()
        {
            if (spine == null) return;
            hang = Mathf.MoveTowards(hang, player.IsClimbing ? 1 : 0, 6 * Time.deltaTime);
            if (player.IsClimbing) { lastVine = player.Vine; lastAt = player.VineAt; }
            if (hang <= 0 || lastVine == null) { lastVine = null; return; }
            Hang(lastVine, lastAt, transform.rotation, hang, player.IsOwner);
        }
        // Also used by editor pictures. In the own view the hands are further ahead and the elbows further out, to be seen without being in the way.
        public void Hang(Vine vine, float at, Quaternion facing, float amount, bool own = false)
        {
            if (spine == null) FindBones();
            Unstretch();
            // One hand holds on while the other reaches past it to the next grip. Both are a little ahead, in view.
            float step = at / FirstPersonPlayer.Pull; int count = Mathf.FloorToInt(step); float part = Mathf.SmoothStep(0, 1, step - count), steep = FirstPersonPlayer.Steep(vine, at);
            var way = vine.Way(at); float ahead = (own ? .5f : .12f) * Vector3.Dot(new Vector3(way.x, 0, way.z), facing * Vector3.forward);
            float swing = Mathf.Sin(Mathf.PI * step);
            var roll = Quaternion.AngleAxis(-7 * swing * amount, facing * Vector3.forward); spine.rotation = roll * spine.rotation;
            for (int side = 0; side < 2; side++)
            {
                bool holds = (count & 1) == side; float grip = holds ? count + .5f : Mathf.Lerp(count - .5f, count + 1.5f, part);
                float metres = Mathf.Clamp(grip * FirstPersonPlayer.Pull + ahead, 0, vine.Length); var target = vine.At(metres);
                if (!holds) target += (Vector3.down * (1 - steep) - facing * Vector3.forward * steep) * (.16f * Mathf.Sin(Mathf.PI * part));
                target += facing * new Vector3(side == 0 ? -.06f : .06f, -.05f, 0);
                Stretch(side, target, facing * (own ? new Vector3(side == 0 ? -1 : 1, .1f, .5f) : new Vector3(side == 0 ? -1 : 1, -.3f, .1f)), amount, Longest, own ? 1.22f : 1.04f);
                // The legs kick against the swing.
                Transform thigh = legs[side * 3], shin = legs[side * 3 + 1], foot = legs[side * 3 + 2]; float kick = (side == 0 ? swing : -swing) * .38f;
                Aim(thigh, shin, facing * new Vector3(side == 0 ? -.1f : .1f, -1, .22f + kick), amount); Aim(shin, foot, facing * new Vector3(0, -1, -.3f + kick * .6f), amount);
            }
        }

    }
}
