namespace DeliveryGame.World
{
    // Fixed integer arithmetic: streams do not share state with other stages or Unity.
    internal sealed class LayoutRandom
    {
        private uint state;
        public LayoutRandom(int seed, uint stage)
        {
            state = Mix(unchecked((uint)seed) ^ Mix(stage));
            if (state == 0) state = 0xA341316Cu;
        }
        public static uint Mix(uint n)
        {
            unchecked { n ^= n >> 16; n *= 0x7FEB352Du; n ^= n >> 15; n *= 0x846CA68Bu; return n ^ (n >> 16); }
        }
        public uint Next()
        {
            unchecked { state ^= state << 13; state ^= state >> 17; state ^= state << 5; return state; }
        }
        public float Unit() => (Next() >> 8) * (1f / 16777216f);
        public float Range(float a, float b) => a + (b - a) * Unit();
        public int Range(int a, int b) => a + (int)(Next() % (uint)(b - a));
    }
}
