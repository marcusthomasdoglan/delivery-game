# GP-09: gnomes, Bellringer and Hedgegrin

All three are in `Assets/Game/Scenes/RainforestCoop.unity`, next to the bamboo stalker (GP-08).

- **Gnome squad** (`GnomeSquad.cs`): eight gnomes at the edge of the start clearing. The lobby camera looks at them, so
  the lobby shows rainforest seed 1 until a session starts and the host picks a map.
- **Bellringer** (`BellringerPatrol.cs`): a giant that walks up and down the first trail. Its place comes from the shared
  session clock, so nothing extra goes over the network.
- **Hedgegrin** (`HedgegrinAmbush.cs`, on `RunSession`): a bush beside the trail that jumps out within 4 m and chases.
  The host moves it. It does not hurt anyone yet, and leaves alone players who are seated, held or caught.
- `Delivery Game > Set up rainforest co-op scene` adds all of them. Art sources are in `ArtSource/Monsters`.
- `Tools/Run-Playtest.ps1 -Mode forestcoop` checks that host and client both have them, also after New Run.
