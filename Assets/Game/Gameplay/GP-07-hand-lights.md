# GP-07: lantern and flashlights

Every player carries one light. **Q** takes it out (on) or puts it away (off). It is one upgrade path:

| Level | Light | Reach | Feel |
| --- | --- | --- | --- |
| 1 (start) | Oil lantern | 7.5 m, all around | Weak, warm, wavering flame |
| 2 | Dented red flashlight | 15 m, narrow | Dim yellow beam that dips now and then |
| 3 | Yellow work flashlight | 24 m | Steady |
| 4 | Black expedition flashlight | 36 m, wide | Strong white beam |

They are weak on purpose, so the night stays frightening.

- `HandLight` is on `PF_Player`. The owner decides whether the light is out; the host decides the level with `SetLevel(0..3)`.
- Nothing in the game hands out upgrades yet. For trying them, the host's Esc menu has a "Lights: level ... Change" button that changes everyone. A shop or reward only has to call `SetLevel` on the host.
- Levels last until the player leaves; New Run keeps them.
- Strength, colour, reach and cone: the `Light` inside `Prefabs/PF_HandLight_*.prefab`. Where it is held: the `HandLight` fields on `PF_Player`.
- `Delivery Game > Rebuild flashlights and lantern` rebuilds those prefabs from the models and overwrites hand-made changes to them.
- Models: Tripo HD v3.1, cleaned up by `ArtSource/Items/HandLights/blender/process_hand_lights.py` (task ids are listed there).
- Test: `Tools/Run-Playtest.ps1 -Mode lights`.
