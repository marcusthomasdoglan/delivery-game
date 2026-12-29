# GP-08: the bamboo stalker

The first monster: a spider as tall as the canopy whose legs pass for bamboo. Its face is under its body, so whoever stands between the legs and looks up sees it looking back.

## What it does

| Mood | What happens |
| --- | --- |
| Statue | Stands in a bamboo grove, legs together, and does not move at all. |
| Wake | Someone alive and on foot came within 9 m: the nearest leg slowly lifts out of the ground (1.5 s). |
| Hunt | Crouches with its knees up and follows whoever it can see, a little faster than walking. |
| Lash | Its tongue shoots down at a spot. Stepping aside in time dodges it. |
| Lift | It hit someone: they are pulled up to the mouth and die. |
| Roam | Now and then (after 55 to 120 s) it walks to another grove and becomes a statue there. |

- **Getting away:** it has one observer under its body. Without a clear line to the player's head or chest for **3.5 s** it gives up and becomes a statue again. Trunks, rocks, houses, hills and low palm crowns hide you; bamboo and the boat do not.
- People **sitting in the boat** are left alone.
- One stalker by day, a second one at night. They start at least 60 m from the players.
- **Dead players** watch their teammates (Space changes who) until the next run. When everyone is dead a new run starts after 10 s; money is kept. A carried package stays where they were taken.

## Where things are

- `BambooStalker.cs`: the brain, on the host only. All distances and times are Inspector fields on `Prefabs/PF_BambooStalker.prefab`.
- `BambooStalker.Body.cs`: legs, tongue and sounds. Nothing of it goes over the network; every machine works it out from the position and the mood.
- `StalkerLimbs.cs`: the leg parts (thigh, knee, shin, ankle, foot, claws), made in code in the colours of the groves (`Shared/BambooKit.cs`).
- `MonsterDirector.cs` on the `RunSession` object: how many, where, and the restart when everyone is dead.
- `FirstPersonPlayer.Taken.cs`: being held, dying and watching teammates.
- Groves: `World/Runtime/ForestDressing.Bamboo.cs`, up to 16 per map, listed in `MapLayout.AmbushSpots`. These are the places it walks between.
- Body: Tripo HD v3.1, cleaned up by `ArtSource/Monsters/BambooStalker/blender/process_stalker_body.py` (task ids are listed there). After changing it: `Delivery Game > Rebuild bamboo stalker prefab`, which keeps the Inspector numbers.
- The sounds (creak, knock, whoosh) are made in code and are placeholders.
- Test: `Tools/Run-Playtest.ps1 -Mode stalker`. The `portrait-*.png` pictures in its result folder show the monster on a plain background.
