# Rowboat

The starter boat: a small cartoon rowboat with three benches and two oars. Made for this game with Tripo HD v3.1
(text to model, 2026-12-30); task numbers are in `blender/process_rowboat.py`. That script repeats the middle of the hull
to add the third bench, and turns `source/*.glb` into the light models in `Assets/Game/Art/Items/Rowboat` (14,600 and
3,000 triangles). **Delivery Game > Set up rowboat model** then makes the materials and `PF_Rowboat_Model`;
**Delivery Game > Rebuild rowboat prefab** builds the boat of the game from it, see `Assets/Game/Gameplay/GP-05-river-boat.md`.

The hull is 4.13 m long and 2 m wide. Keel at y = 0, floor at .55, benches at .9 (z -1.6, -.4 and .72), rim at 1.1,
waterline at .42. Between the benches there is room for two packages side by side, twice.
