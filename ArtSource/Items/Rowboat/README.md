# Rowboat

The starter boat: a small cartoon rowboat with two loose oars. Made for this game with Tripo HD v3.1 (text to model,
2026-12-30); task numbers are in `blender/process_rowboat.py`. That script turns `source/*.glb` into the light models in
`Assets/Game/Art/Items/Rowboat` (11,000 and 1,500 triangles). **Delivery Game > Set up rowboat model** then makes the
materials and `PF_Rowboat_Model`, which is only the look: it does not float, carry or drive yet.

The hull is 3 m long and 1.84 m wide. Keel at y = 0, floor at .55, benches at .9, rim at 1.1, waterline at .42.
