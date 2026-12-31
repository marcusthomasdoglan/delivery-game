# GP-10: footsteps

Every step sounds like what is under the foot: grass, fallen leaves, mud, stone, wood or water.

- `Footsteps` is on `PF_Player`. It plays when a foot of the courier's walk animation comes down, so the sound fits what the other players see. Each copy of the game works it out from where the players are; nothing is sent over the network.
- The courier takes 4 to 6 tiny steps a second. `Shortest Gap` (0.3 s) keeps every second one, which gives a natural pace: about 2 a second walking and 3 running.
- Sneaking is quiet, walking normal, running loud; a landing after a jump or a fall is the loudest. Nothing plays while sitting in the boat or standing still. Swimming makes slow strokes.
- Your own steps are heard in the middle, a little softer. Other players are heard from where they are, up to 28 m away.
- **Which ground:** colliders called Stone or Rock are stone, every other collider (bridges, houses, logs, fallen trunks, the boat) is wood. On the bare ground `MapLayout.GroundAt` decides: mud on the river banks and on worn parts of the trail, leaves where leaves lie, otherwise grass. Below the water surface and in the pools of the swamps it is water.
- Monsters do not react to the sound.
- Volumes per ground and per way of moving: the `Footsteps` fields on `PF_Player`. `Delivery Game > Set up footsteps` assigns the sounds again and keeps those volumes.
- **Sounds:** eight recordings for each ground, cut by `ArtSource/Audio/Footsteps/make_footsteps.py` from Creative Commons 0 field recordings (sources and links are in that file).
- Test: `Tools/Run-Playtest.ps1 -Mode steps`. It saves what both players heard as `own-steps.wav` and `other-steps.wav`.
