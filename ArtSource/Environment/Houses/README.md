# Houses

All sixteen in the game: [by day](overview-day.jpg), [at night](overview-night.jpg).

Sixteen houses, one for every name in HouseLabels. The color in the name is the color of its door and its walls or roof. Most are angular, four are round (Black, Orange, Brown, Gray).

The models are our own, generated from text with Tripo Studio (HD v3.5, textures without baked light) on the account of DOGLAN INC. on 2027-01-01. No pictures or models of others were used. Tripo then made the light versions (smart low poly, 20 000 triangles, details baked into the normal map).

All were described the same way: "Hand-built stop-motion film set miniature for a scary cartoon game: ... Bold silhouette, big chunky shapes, real natural materials, medium detail: every detail is large and hand-made, with calm empty areas in between. Muted colors: ... Menacing." Without: photorealistic, tiny details, clutter, ferns, ivy, flowers, cute fairy tale, glossy, plastic, plasticine, finger marks, text, letters, ground base, terrain. The angular ones also without: curvy, bulging.

| House | What it is | Width x depth x height | Triangles | Tripo model | Light version |
| --- | --- | --- | --- | --- | --- |
| Red House | crooked wooden tower | 7.82 x 5.27 x 15.55 m | 19257 | 01a2d0b7-9b75-71b0-9f32-e00237fff990 | 01a2d0d7-449a-781c-84f2-6cee1c307540 |
| Green House | stone hut under moss | 12 x 11.53 x 6.5 m | 18986 | 01a2d0b7-cf16-7ec9-8ae3-b7891de163aa | 01a2d0dc-df4c-7c1f-ae54-0787bce3db9a |
| Blue House | fishing hut on stilts | 6.96 x 6.21 x 7.84 m | 18919 | 01a2d0b8-01a7-7298-b1c1-ced87d006422 | 01a2d0dc-91da-70f3-af3d-4b7f496703e0 |
| Yellow House | bamboo tent house | 8.94 x 7.62 x 10.39 m | 21474 | 01a2d0b8-ccdb-799c-bf6c-00f2a1b97a62 | 01a2d0dd-0557-7e74-9be8-0da590efe2e6 |
| White House | clay hut with a grass roof | 9.64 x 7.34 x 7.53 m | 21160 | 01a2d0b8-25b6-766b-bbb7-45a43b81fc0f | 01a2d0dd-8122-76ae-a6fa-fe0afe8b7704 |
| Black House | hut on root legs, with eyes | 10.02 x 8.32 x 10.39 m | 17901 | 01a2d0b5-c874-740a-b4a5-c45d1f9ae607 | 01a2d0dd-1a31-71a7-990f-801a594482aa |
| Orange House | round barrel in a mound | 9.47 x 10.41 x 7.33 m | 18601 | 01a2d0b6-6ea4-77e3-8709-bd7a318c17db | 01a2d0dd-2e94-7ea7-b6c8-73d04351b31d |
| Purple House | three bird houses in a dead tree | 7.88 x 6.31 x 14.04 m | 18856 | 01a2d0b7-dda2-7497-9ca3-1473d051b077 | 01a2d0dd-aa02-764e-bf39-a884cb173ad3 |
| Pink House | small house on a tree stump | 10.17 x 8.97 x 10.98 m | 19148 | 01a2d0b7-fd3b-7e3f-8994-0df2fb8e44ee | 01a2d0dd-bd7f-7170-8a2c-d51063b121ad |
| Brown House | tree hand that holds a house | 7.09 x 5.33 x 11.07 m | 19808 | 01a2d0b5-8847-762b-a5c4-b78c8dc9b928 | 01a2d0dc-8ced-7120-a474-c9dbfcda2352 |
| Gray House | fallen stone head | 11.03 x 11.29 x 9.8 m | 20278 | 01a2d0bc-4aaf-7420-adae-776b1e462829 | 01a2d0dd-78b4-7088-8f6d-84301cbc4bc3 |
| Golden House | little temple | 9.64 x 8.05 x 9.77 m | 21049 | 01a2d0b8-3624-733c-9a11-1535ed0c74cd | 01a2d0de-3b23-7ac0-89e4-719a3f1cd6d4 |
| Turquoise House | upright half of a boat | 8.56 x 7.64 x 8.75 m | 18655 | 01a2d0b8-10b3-74ea-abba-5bf69ea32046 | 01a2d0dd-f69c-7a6a-810f-620766c50676 |
| Silver House | wreck of a mail plane | 12.87 x 12.87 x 11.74 m | 18374 | 01a2d0b8-3864-7c44-8ed8-b0f5252fce70 | 01a2d0de-565f-7ac1-8d30-d51d8cb6160c |
| Copper House | riveted copper hut | 6.5 x 6.17 x 8.24 m | 18767 | 01a2d0b8-05af-7031-bf93-6bcc01fd3cfc | 01a2d0dd-ee73-7976-ad58-35dcd3e176f4 |
| Olive House | jungle outpost under leaves | 10.11 x 6.03 x 8.98 m | 19935 | 01a2d0b8-4a4f-7278-a3d9-461749f681f8 | 01a2d0de-7226-7b82-ad4a-b426134328e7 |
| signpost-a | sign post with a lantern | 2.35 m high | 3975 | 01a2d17e-a62c-7dce-989e-65f00e7443de | 01a2d180-5c2a-7e0a-a120-c2756945b512 |
| signpost-b | sign post with a lantern | 2.45 m high | 4833 | 01a2d17e-d349-7cd6-9a6f-3fd6c0925818 | 01a2d180-7190-7ee6-9c4c-1097dd2075f7 |

## From Tripo to the game

1. Export the light versions from Tripo Studio as GLB, named `lp-<name>.glb` as in the tables of house_models.py.
2. `blender -b --factory-startup -P house_models.py -- <folder with the GLBs> <Assets/Game/Art/Environment/Houses>` (Blender 5.3, about 10 seconds for all). It turns and scales each house by its door, puts it on the ground, paints the light behind the windows and makes a simple shape to bump into. Measures go to houses.json.
3. In Unity: Delivery Game > World > Build houses. HouseSetup.cs makes the materials and prefabs, puts the sign post beside the door and fills HouseDesigns in the map settings.

To swap a house for another design, change its line in HOUSES and WINDOWS in house_models.py and repeat steps 2 and 3. Sixteen more designs (the other shape of every color) exist outside the repository.
