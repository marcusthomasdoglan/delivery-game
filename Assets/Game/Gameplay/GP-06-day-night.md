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
- `PhaseChanged` is raised on every machine and `IsNight` can be read at any time. `MonsterDirector` uses it to send out a second bamboo stalker (see GP-08).
- The host can press Esc and use "Skip ahead" to jump to the next part of the day.
- Colors, light, fog and stars for each look are in `RainforestMapSettings` (Day, Golden, Dusk, Night, Dawn). `ForestRenderer.Sky.cs` blends them; `ForestSky.shader` draws the sky.
- `ForestAmbience`, also next to `RunSession`, plays the sound of the forest: soft birds by day, crickets at night, a calm wind all the time. Its three volumes are in the Inspector. The birds fade out during dusk before the crickets come in. The loops in `Assets/Game/Audio/Forest` are mixed from Creative Commons 0 recordings; `ArtSource/Audio/Forest/make_forest_loops.py` lists them and mixes them again. From 30 m away from a bamboo stalker or the Hedgegrin the forest goes quiet, and within 16 m it is silent, also while they still hide. Life comes back slowly once you are away. Each player hears it for their own place.
- Test: `Tools/Run-Playtest.ps1 -Mode daynight`.

`ZoneSounds`, also next to `RunSession`, plays rain in the swamps and, every 45 to 110 s, strange steps somewhere near you. `ForestAmbience` is switched off in the scene until its sounds have been listened to.

For the lantern and flashlights see GP-07.
