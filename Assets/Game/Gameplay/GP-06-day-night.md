# GP-06 Day and night

Every run starts by day. If the players take too long, night falls.

| Part | Default length | Look |
| --- | --- | --- |
| Day | 8 min | Misty green daylight, turning gold in the second half |
| Dusk | 2.5 min | Pale warm grey sky, trees almost black, crescent moon |
| Night | 6 min | Nearly black. Boat lantern, door lamps, moon and stars |
| Dawn | 1 min | Pale fog, then day again |

- `DayNightClock` sits next to `RunSession` in the RainforestCoop scene. Change the four lengths there. The flat test map has no clock.
- The host stores when the day began; everyone reads the shared network clock, so late joiners see the right time. Time waits until the players are placed, and New Run starts a new day.
- `PhaseChanged` is raised on every machine and `IsNight` can be read at any time. **Monsters do not exist yet**: a host-side spawner should start on `DayPhase.Night` and use `MapLayout.MonsterSpawns`.
- The host can press Esc and use "Skip ahead" to jump to the next part of the day.
- Colors, light, fog and stars for each look are in `RainforestMapSettings` (Day, Golden, Dusk, Night, Dawn). `ForestRenderer.Sky.cs` blends them; `ForestSky.shader` draws the sky.
- Test: `Tools/Run-Playtest.ps1 -Mode daynight`.

Players have no light of their own yet, so walking at night away from the boat is close to blind.
