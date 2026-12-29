# GP-07: lantern, flashlights and money

Every player carries one light. **Q** takes it out (on) or puts it away (off). It is one upgrade path:

| Level | Light | Price | Reach | Feel |
| --- | --- | --- | --- | --- |
| 1 (start) | Oil lantern | free | 7.5 m, all around | Weak, warm, wavering flame |
| 2 | Old flashlight (dented red) | $40 | 15 m, narrow | Dim yellow beam that dips now and then |
| 3 | Work flashlight (yellow) | $80 | 24 m | Steady |
| 4 | Expedition flashlight (black) | $160 | 36 m, wide | Strong white beam |

They are weak on purpose, so the night stays frightening.

- `HandLight` is on `PF_Player`. The owner decides whether the light is out; the host decides the level with `SetLevel(0..3)`.
- **Money:** each package pays its value ($25) into the crew's shared purse the moment it is delivered at the house (`CrewWallet` on the `RunSession` object). New Run keeps the money; hosting again starts at $0.
- **Buying:** in the boat or within 5 m of it, **B** buys your own next light from the shared purse. The host checks distance and money. Prices and names: the `HandLight` fields on `PF_Player`.
- For trying the lights, the host's Esc menu has a "Test: lights level" button that changes everyone for free.
- Levels last until the player leaves; New Run keeps them.
- Strength, colour, reach and cone: the `Light` inside `Prefabs/PF_HandLight_*.prefab`. Where it is held: the `HandLight` fields on `PF_Player`.
- `Delivery Game > Rebuild flashlights and lantern` rebuilds those prefabs from the models and overwrites hand-made changes to them.
- Models: Tripo HD v3.1, cleaned up by `ArtSource/Items/HandLights/blender/process_hand_lights.py` (task ids are listed there).
- Test: `Tools/Run-Playtest.ps1 -Mode lights`.
