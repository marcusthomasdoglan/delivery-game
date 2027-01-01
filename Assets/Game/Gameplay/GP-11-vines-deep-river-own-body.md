# GP-11: vines, the deep river and the own body

## Vines

- Look at a vine within reach and press **E** to grab it. **W** and **S** pull you hand over hand towards where you look, **Shift** is faster, **Space** lets go. On a deck or on firm ground the feet take over by themselves.
- A package goes on your back while you climb. A lantern hangs on the belt, a flashlight is put away from the hands.
- `FirstPersonPlayer.Climbing.cs`: the owner moves along the line that `MapLayout.Vines` gives for the vine, and only the number of the vine is sent (`vine`, -1 for none). The others work out the rest from where the body is. `CourierAnimator.Climbing.cs` puts the hands on the vine.
- Numbers on `PF_Player`: `Climb Speed` 2 m/s, `Climb Sprint` 3.2 m/s, `Vine Reach` 1.9 m from the eyes.

## The river

Nobody can swim (`FirstPersonPlayer.Water.cs`).

- Up to the chest you can wade. Without ground under the feet you paddle for three seconds (`Paddle Seconds`) and can still reach the bank or climb into a boat (**F**).
- Then you sink and lose sight. The breath lasts five seconds under water (`Breath Seconds`). After that you have drowned: the host decides (`DrownRpc`), and the others read "The river took you" as the cause.
- Packages float on top of the water, so a lost one can be fished out.
- `WaterView.cs` draws the warning and the dark edges; `ForestHaze.shader` turns everything below the surface into murky green water.

## The own body

Players used to be a ghost with a pair of arms. Now they see their whole body when they look down (`CourierAnimator.Own.cs`).

- It is a copy of the courier without the head, drawn for the own eyes only. The round belly would hide the legs from above, so this copy is slimmer, a little larger, and its feet stand ahead: `Own Standing`, `Own Seated`, `Own Hanging` and `Own Shape` on the courier in `PF_Player`.
- The hands really hold the package, the lantern, the flashlight and the oars, for yourself and for everybody who watches.
- Low plants lie down around the feet of every player and rise again behind them (`Tread`, done in `ForestWind.hlsl`). Before this, legs disappeared in the ivy.

## Tests

`Tools/Run-Playtest.ps1 -Mode vines` and `-Mode drown`, each with a second player who watches.
