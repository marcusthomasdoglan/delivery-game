# Boats on the river

Rainforest runs start on the water: everyone sits in the rowboat at the river mouth with
the packages aboard. Row in, park at any bank, walk to the house. The land clearing
(`PlayerSpawn`, `VehicleSpawn`) stays in every map for a second way in later.

## Controls

- F beside the boat: get in, also while carrying a package. The first free seat is the driver's; there are four.
  E on the boat works too when no package is in the way.
- W/S row (or drive), A/D steer. F or Space gets out when the bank is close enough to stand on.
- E on a package picks it up, also while seated. E on the boat, or G while seated, stows it. From outside, E on a package reaches over the side; it does not get you in.
- If the driver leaves, a passenger looks at the boat and presses E to take the oars or the wheel.

## The boats

| | Rowboat `PF_Rowboat` | Motor boat `PF_RiverBoat` |
|---|---|---|
| Role | every crew starts with it | for a later upgrade; not in the game right now |
| Packages | 4 | 6 |
| Seats | 4 | 4 |
| Top speed | 6.5 m/s | 7.5 m/s |
| Hull | 4.1 m | 7 m |

Boats differ mainly in how many packages they carry. Speed changes only a little, for balance
(decision of 2026-12-30). `RainforestCoopSetup` puts the rowboat in the scene.

## Rowing

- `RowingOars` moves both oars on every machine from the driver's steering, without network traffic:
  the blade stands upright through the water and lies flat on the way back. Turning pulls the outer
  oar, and turning on the spot backs the inner one. Blades stay above the bank and are put away
  along the hull when nobody rows. The rhythm is for show; the host moves the boat evenly.
- Rowing takes both hands. A package in them is stowed when the driver starts, and a lantern hangs on the bow.
- `CourierAnimator.Seated.cs` folds the legs of everyone who sits, in both boats, and puts the rower's
  hands on the handles. Rowers see their own arms. Seated bodies face the bow and only the head
  turns to look around.
- **Delivery Game > Rebuild rowboat prefab** recreates it from `RowboatSetup.cs`. Hand-made prefab
  changes survive normal scene setup, not a rebuild.

## How it works

- `RiverBoat` runs on the host; `NetworkTransform` shows it to the others. The driver only
  sends steering (`FirstPersonPlayer.Steering`). Seats are stored on the players (`Seat`),
  so a player who disconnects frees theirs.
- There are no water physics. The hull follows the river's level, may rest on the bank, and is
  blocked by ground, trees, rocks and logs. If steering or reversing moves nothing for a second,
  the boat works itself free. `Run-Playtest.ps1 -Mode beach` rams the banks of eight maps to check
  this, and gets out, up the bank and back in at every landing.
- `CargoHolder` sits on `CargoArea`: at the bow of the motor boat, between the benches of the rowboat.
- `MapLayout.Rivers`, `ArrivesByRiver` and `BoatSpawn` describe the water. Maps without them,
  such as the flat test course, start on foot as before.
- Players and loose packages float in rivers instead of sinking to the bed.
- **Delivery Game > Rebuild river boat prefab** recreates the boat from `RiverBoatSetup.cs`. The
  model is original, made in code. Hand-made prefab changes survive normal scene setup, not a rebuild.

## The river

`LayoutPlan.PlanRivers` chains sine-generated bends from the bridge to both map edges: about
1.9 times the straight distance, 12 to 16 m wide. The boat fits under the bridge (2.7 m).
Validation checks the bends, the depth along the way and the headroom; the `seeds` playtest also
looks for logs and rocks in the channel. Planned foot routes no longer step off the side of bridge ramps.

## Still open

- No oar or motor sound and no wake. Oars make small splashes.
- Steering goes through the host, so a driver on a slow connection feels a delay.
