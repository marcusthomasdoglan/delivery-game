# GP-08: the bamboo stalker

The first monster: a spider as tall as the canopy whose legs pass for bamboo. Its face is under its body, so whoever stands between the legs and looks up sees it looking back.

## What it does

| Mood | What happens |
| --- | --- |
| Statue | Stands in a bamboo grove, legs together, and does not move at all. |
| Wake | Someone alive and on foot came within 9 m: the nearest leg slowly lifts out of the ground (1.5 s). |
| Hunt | Crouches with its legs wide and follows whoever it can see. It starts a little faster than walking (5.3 m/s) and, as long as it sees them, speeds up past a sprint (7.9 m/s after 7 s). Out of sight it slows to 1.8 m/s and searches where it last saw them. |
| Lash | The jaws open and two sticky silk threads shoot from the fangs at a spot. Stepping aside in time dodges them. |
| Lift | They hit someone: the silk winds round them, pulls them up to the fangs and they die. |
| Roam | Now and then (after 55 to 120 s) it walks to another grove and becomes a statue there. |

- **Getting away:** it has one observer under its body. Without a clear line to the player's head or chest for **3.2 s** it gives up and becomes a statue again. It also gives up after a hunt of 40 s. Trunks, rocks, houses, hills and low palm crowns hide you; bamboo and the boat do not.
- People **sitting in the boat** are left alone.
- Three stalkers by day, five at night. They start at least 60 m from the players.
- **Dead players** watch their teammates (Space changes who) until the next run. When everyone is dead a new run starts after 10 s; money is kept. A carried package stays where they were taken.

## Where things are

- `BambooStalker.cs`: the brain, on the host only. All distances and times are Inspector fields on `Prefabs/PF_BambooStalker.prefab`.
- `BambooStalker.Body.cs`: legs, balance and sounds. `BambooStalker.Face.cs`: jaws, feelers and silk. Nothing of it goes over the network; every machine works it out from the position and the mood.
- The head model is one piece. `RigFace` gives it bones when the game starts, so the jaws and feelers can move; the mesh has to stay readable.
- `StalkerLimbs.cs`: the leg parts (furry root, thigh, knee, shin, ankle, foot, claws), made in code in the colours of the groves (`Shared/BambooKit.cs`).
- `MonsterDirector.cs` on the `RunSession` object: how many, where, and the restart when everyone is dead.
- `FirstPersonPlayer.Taken.cs`: being held, dying and watching teammates.
- Groves: `World/Runtime/ForestDressing.Bamboo.cs`, about 46 on seed 1, listed in `MapLayout.AmbushSpots`. These are the places it walks between.
- Body: two halves, as in a real spider. The front one has the jaws, the eyes and eight stumps, and one leg grows out of each; the abdomen hangs on the waist and sways behind it. Both are Tripo HD v3.1, cleaned up by `process_stalker_body.py` and `process_stalker_abdomen.py` in `ArtSource/Monsters/BambooStalker/blender` (task ids are listed there). After changing it: `Delivery Game > Rebuild bamboo stalker prefab`, which keeps the Inspector numbers.
- The sounds (creak, knock, whoosh) are made in code and are placeholders.
- Tests: `Tools/Run-Playtest.ps1 -Mode chase` plays hunts on map 1 (six maps until 2026-12-31) with players who freeze, walk, sprint, hide or run from tree to tree, plus six patrols. Run it after changing any number of the hunt. On 2026-12-29 standing still or walking never saved anyone (0 of 12), sprinting straight on did 3 times in 12, hiding 6 in 12, running from tree to tree 13 in 18 (16 in 18 the run before).
- `Tools/Run-Playtest.ps1 -Mode film` films it walking, hunting and as the caught player sees it (30 pictures a second in the result folders `walk`, `hunt` and `eyes`) and reports how far the worst foot lags behind and how much a shin is stretched.
- `Tools/Run-Playtest.ps1 -Mode stalker` checks the rest with two players. The `portrait-*.png` pictures in its result folder show the monster on a plain background.
