# River boat

Rainforest runs start on the water: everyone sits in the boat at the river mouth with
the packages aboard. Drive in, park at any bank, walk to the house. The land clearing
(`PlayerSpawn`, `VehicleSpawn`) stays in every map for a second way in later.

## Controls

- F beside the boat: get in, also while carrying a package. The first free seat is the driver's; there are four.
  E on the boat works too when no package is in the way.
- W/S drive, A/D steer. F or Space gets out when the bank is close enough to stand on.
- E on a package picks it up, also while seated. E on the boat, or G while seated, stows it (six places).
- If the driver leaves, a passenger looks at the boat and presses E to take the wheel.

## How it works

- `RiverBoat` runs on the host; `NetworkTransform` shows it to the others. The driver only
  sends steering (`FirstPersonPlayer.Steering`). Seats are stored on the players (`Seat`),
  so a player who disconnects frees theirs.
- There are no water physics. The hull follows the river's level, may rest on the bank, and is
  blocked by ground, trees, rocks and logs. If steering or reversing moves nothing for a second,
  the boat works itself free. `Run-Playtest.ps1 -Mode beach` rams the banks of eight maps to check
  this, and gets out, up the bank and back in at every landing.
- `CargoHolder` sits on `CargoArea` at the bow, the end that touches the bank.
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

- No motor sound, wake or splash.
- Steering goes through the host, so a driver on a slow connection feels a delay.
