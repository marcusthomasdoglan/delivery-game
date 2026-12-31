using UnityEngine;

namespace DeliveryGame.World
{
    // The trunk of one tree model from its foot to the crown. Each ring is x, z and radius in metres.
    [System.Serializable]
    public sealed class TrunkShape
    {
        public int Slot;
        public float Height;
        public Vector3[] Rings;
    }
    // Where the roots of one model end, around its foot. Measured by Delivery Game > World > Measure tree roots.
    [System.Serializable]
    public sealed class RootShape
    {
        public int Slot;
        public Vector3[] Tips;
        // The model with roots that taper into the ground, and the coarse shape that players bump into. Y = -Lift is ground level.
        public Mesh Model, Body;
        // Stands on tall roots with room to walk under the trunk. Lift: how far its middle is raised for that.
        public bool Open;
        public float Lift;
    }
    [CreateAssetMenu(menuName = "Delivery Game/World/Rainforest settings")]
    public sealed class RainforestMapSettings : ScriptableObject
    {
        public Vector2 MapSize = new Vector2(800, 800);
        public float TerrainHeight = 60;
        public int HeightmapResolution = 513;
        public float LowlandHeight = 12, HillAmplitude = 7, HillWavelength = 110;
        public int NoiseOctaves = 4;
        public float BoundaryBand = 25, BoundaryMargin = 10;
        public Vector2 BoundaryRise = new Vector2(12, 18);
        public float BoundaryWallHeight = 35, BoundaryWallThickness = 2;
        public float StartRadius = 18, StartWaterClearance = 15;
        public Vector2 StartEdgeDistance = new Vector2(60, 140);
        public float PlayerClearRadius = 4, SpawnSeparation = 10;
        public Vector2 VanFootprint = new Vector2(2, 4.5f);
        public float VanHeight = 2.3f, VanClearance = 3, ItemAreaSize = 4;
        [Range(4, 6)] public int HouseCount = 6;
        public Vector2 HouseFootprint = new Vector2(8, 8);
        public float HouseHeight = 4, HousePadSize = 14, PadBlend = 4;
        public float HouseStartDistance = 70, HouseSpacing = 60, HouseBoundaryMargin = 20;
        public float HouseWaterClearance = 12, HouseMaxOriginalSlope = 10;
        public int MonsterCount = 12;
        public float MonsterStartDistance = 60, MonsterSpacing = 15, MonsterClearRadius = 1.5f;
        public Vector2 MonsterRouteDistance = new Vector2(4, 20);
        public Vector2 MainRiverWidth = new Vector2(12, 16), TributaryWidth = new Vector2(4, 8);
        public Vector2 MainDepth = new Vector2(1, 1.8f), TributaryDepth = new Vector2(.5f, 1);
        public int MaxTributaries = 2;
        public float WaterLevel = 9, BankWidth = 2;
        [Tooltip("Riverbanks: a nearly flat beach, then a slope up to the hills. Shallows are the sloping part of the riverbed.")]
        [Min(0)] public float BeachWidth = 3, BeachRise = .55f, Shallows = 3.5f;
        [Range(10, 28)] public float ValleySlope = 20;
        public float TrackWidth = 2.5f, TrackShoulder = 2, RouteWidth = 2.5f;
        public float MaxGrade = 28, TrackTargetGrade = 8, TrackCrossSlope = 20, RouteCrossSlope = 25;
        public Vector2 TrackLengthRange = new Vector2(480, 720);
        public float TrackNearPadDistance = 30, TrackEndPadDistance = 20, DeadEndHouseDistance = 40;
        public float OverheadClearance = 3.5f, SurfaceStepLimit = .15f;
        public float BridgeModuleLength = 4, BridgeWidth = 6, BridgeRampDrop = .8f;
        public float FordLength = 8, FordOverallWidth = 10, FordDepth = .25f, MaxFordDepth = .3f;
        public float CameraHeight = 1.45f, GridCellSize = 4, SampleSpacing = 2;
        public int AttemptLimit = 50;
        public string[] HouseLabels = { "Red House", "Green House", "Blue House", "Yellow House", "White House", "Black House", "Orange House", "Purple House" };
        public GameObject[] HobbitHousePrefabs = new GameObject[0];
        public GameObject[] TreehousePrefabs = new GameObject[0];
        public GameObject[] Houses = new GameObject[0];
        public GameObject BridgeDeck, BridgeRamp, Ford, StartDepot;
        [Tooltip("Keeps the URP terrain shader and its instancing variants in player builds. Shader.Find alone gets stripped.")]
        public Material TerrainMaterial;
        public Material Water, GroundMaterial, TrackMaterial, StructureMaterial, DoorMaterial;
        public Color GroundColor = new Color(.227f, .196f, .157f);
        public Color TrackColor = new Color(.43f, .36f, .28f);
        public Color WaterColor = new Color(20f/255, 40f/255, 44f/255);
        [Tooltip("Optional ScriptableObject implementing IMapDressingStage. Components on the generator are also supported.")]
        public ScriptableObject DressingStage;
        public GameObject PF_Env_CanopyTree_A, PF_Env_CanopyTree_B, PF_Env_Palm_A;
        public GameObject PF_Env_Broadleaf_A, PF_Env_Bush_A, PF_Env_Fern_A, PF_Env_Undergrowth_A;
        public GameObject PF_Env_Rock_L_A, PF_Env_Rock_L_B, PF_Env_Rock_S_A;
        public GameObject PF_Env_WaterPlant_A, PF_Env_FallenLog_A, PF_Env_Vine_A;
        public GameObject PF_Env_Tree_Fig_A, PF_Env_Tree_Understory_A;
        public GameObject PF_Env_Bush_B, PF_Env_Bush_C, PF_Env_Bush_D, PF_Env_Plant_Heliconia_A;
        public GameObject PF_Env_Rock_M_A, PF_Env_FallenLog_B, PF_Env_Vine_B, PF_Env_Stump_A, PF_Env_RootCluster_A;
        [Tooltip("One straight piece along +Z with its core on the axis. Bent into ropes when the map is built. Empty uses a built-in piece.")]
        public Mesh LianaPiece;
        public Material LianaMaterial;
        [Min(.1f)] public float LianaPieceLength = 2.1f;
        [Range(0,1)] public float LianaChance = .97f;
        [Min(4)] public float RiverLianaSpacing = 7;
        public float LianaDistance = 80;
        [Tooltip("Measured from the tree models by Set up liana model. Run it again after changing a tree.")]
        public TrunkShape[] TrunkShapes = new TrunkShape[0];
        [Tooltip("Filled in by Delivery Game > World > Measure tree roots.")]
        public RootShape[] RootShapes = new RootShape[0];
        [Tooltip("How thick the forest is: 1 is the first version, 1.2 has 20 % more trees, plants and ground cover.")]
        [Range(1,1.5f)] public float Vegetation = 1.2f;
        [Tooltip("No spot is further than about this from a plant, in metres. Smaller gives smaller gaps between the plants. 0 turns it off.")]
        [Min(0)] public float OpenGround = 3;
        [Tooltip("Plants keep this far from the old start point. The level ground around it is StartRadius.")]
        [Min(3)] public float ClearingRadius = 5;
        [Tooltip("The open circle around every house, measured from its middle. No trees and no bushes, so one can see it.")]
        [Range(0, 40)] public float HouseClearing = 24;
        [Tooltip("Patches of fallen leaves with wood sorrel, moss cushions and mushrooms. 0 leaves the floor green everywhere.")]
        [Range(0,1.5f)] public float Litter = 1;
        [Tooltip("How far leaves and plants move in the wind. 0 is a still forest. Bamboo never moves.")]
        [Range(0,2)] public float Wind = 1;
        [Tooltip("Moss on trunks, roots, stones and fallen logs.")]
        [Range(0,1)] public float Moss = .9f;
        [Tooltip("A huge fallen trunk to walk under on the way to each house, with mushrooms in the color of that house.")]
        public bool FallenGiants = true;
        [Min(.5f)] public float BankPlantSpacing = 1.6f;
        [Tooltip("ThicketPlants is the main density control. Each real plant is about 20k triangles.")]
        [Min(0)] public int ForestLogAttempts = 210, ThicketPlants = 8600;
        [Tooltip("Extra knee-high art plants scattered between the thickets, mostly in dark zones.")]
        [Min(0)] public int KneePlants = 6500;
        [Tooltip("Instanced carpet over the whole floor. Halving the spacing quadruples the instances.")]
        [Min(.35f)] public float CarpetSpacing = .48f;
        public float CarpetDistance = 68;
        [Tooltip("Order: grass, fern, leafy, clover. Empty slots are built at runtime.")]
        public Mesh[] GroundCoverMeshes = new Mesh[0];
        public Material[] GroundCoverMaterials = new Material[0];
        [Tooltip("Moss cushions, mushrooms and glowing mushrooms. Saved by the dressing setup.")]
        public Material[] FloorMaterials = new Material[0];
        [Tooltip("Multiplied into runtime copies of the environment materials. The art assets are never changed.")]
        public Color NightTint = new Color(.86f, .82f, 1);
        public TerrainLayer TL_RainforestLeafLitter, TL_RainforestDirtPath, TL_RainforestMud, TL_RiverbankMud, TL_Riverbed;
        public Color MoonLight = new Color32(150,180,225,255), DoorGlow = new Color32(208,154,69,255);
        public float WarehouseFog = .2f, FogBlendSeconds = 1;
        [Header("Picture")]
        [Tooltip("Mirroring, flowing water with foam. Off: the plain water material.")]
        public bool LivingRiver = true;
        [Tooltip("Color grading, glow and smooth edges, set for each time of day.")]
        public bool Grading = true;
        [Header("Color and life")]
        [Tooltip("Flower patches; 1 is about 160 of them.")]
        [Range(0, 2)] public float Flowers = 1;
        [Tooltip("Butterflies, fish and macaws.")]
        public bool Wildlife = true;
        [Header("Winding ways")]
        [Tooltip("About the distance between the places where ways meet, and half the width of a way, in metres.")]
        [Range(24, 60)] public float MazeStep = 33;
        public Vector2 WayHalfWidth = new Vector2(2.7f, 5.2f);
        [Tooltip("The ground between the ways. Higher than the eyes of a player, so one never sees far.")]
        [Range(0, 8)] public float HummockHeight = 4;
        [Tooltip("Share of the dead ends that get a second way out, of the other gaps between two ways that are open, and of the places by the river with a way down to it.")]
        [Range(0, 1)] public float OpenedDeadEnds = .75f, ExtraWays = .3f, WaysToWater = .45f;
        [Tooltip("Cracks and pits in the ground beside the ways. Each has a slope that leads out.")]
        [Range(0, 60)] public int Cracks = 20, Pits = 26;
        [Header("Biomes")]
        [Range(0, 3)] public int ZonesPerBiome = 2;
        public Vector2 ZoneRadius = new Vector2(78, 108);
        [Tooltip("What the sky and the air turn into in the middle of each biome, by day. At night they are darker still.")]
        public SkyLook Dark = new SkyLook { Top = new Color32(36,48,48,255), Horizon = new Color32(33,45,42,255), Ambient = new Color32(62,76,69,255), Sun = new Color32(120,140,120,255),
            SunIntensity = .09f, SunPitch = 57, FogDensity = .034f, Glow = .2f, Reflections = .1f, Mist = .5f, Fireflies = .7f, Shine = 1, Exposure = .1f, Contrast = 8, Bloom = .5f };
        public SkyLook Rain = new SkyLook { Top = new Color32(84,96,98,255), Horizon = new Color32(94,106,102,255), Ambient = new Color32(88,99,96,255), Sun = new Color32(170,184,182,255),
            SunIntensity = .32f, SunPitch = 57, FogDensity = .027f, Glow = .6f, Reflections = .7f, Mist = 1.1f, Shine = .4f, Contrast = 5, Saturation = -14, Bloom = .4f };
        public SkyLook Mist = new SkyLook { Top = new Color32(150,158,156,255), Horizon = new Color32(146,156,152,255), Ambient = new Color32(104,112,110,255), Sun = new Color32(214,214,200,255),
            SunIntensity = .4f, SunPitch = 57, FogDensity = .088f, Glow = .7f, Reflections = .6f, Mist = 1.3f, Shine = .3f, Saturation = -22, Bloom = .5f };
        [Header("Time of day")]
        public SkyLook Day = new SkyLook { Top = new Color32(106,160,195,255), Horizon = new Color32(158,184,172,255),
            Ambient = new Color32(118,134,125,255), Sun = new Color32(255,226,172,255), SunIntensity = 2.9f, SunPitch = 57,
            FogDensity = .016f, Mist = .35f, Rays = .75f, Life = 1, Shine = .1f, Exposure = .2f, Contrast = 9, Saturation = 16, Bloom = .5f, Split = .35f };
        public SkyLook Golden = new SkyLook { Top = new Color32(112,112,118,255), Horizon = new Color32(190,142,96,255),
            Ambient = new Color32(56,49,45,255), Sun = new Color32(255,168,92,255), SunIntensity = 1.3f, SunPitch = 17,
            FogDensity = .022f, Glow = .7f, Reflections = .7f, Mist = .6f, Life = .9f, Rays = .75f, Fireflies = .15f, Shine = .2f, Exposure = .25f, Contrast = 12, Saturation = 10, Bloom = .7f, Split = .5f };
        [Tooltip("Just before full night: a pale warm sky behind trees that are almost black.")]
        public SkyLook Dusk = new SkyLook { Top = new Color32(92,89,86,255), Horizon = new Color32(74,66,57,255),
            Ambient = new Color32(41,36,31,255), Sun = new Color32(168,138,116,255), SunIntensity = .14f, SunPitch = 8,
            FogDensity = .019f, Glow = .35f, Reflections = .3f, Moon = 1, Stars = .1f, Mist = .9f, Fireflies = 1, Life = .1f, Shine = .6f, Exposure = .1f, Contrast = 6, Saturation = 14, Bloom = .6f };
        public SkyLook Night = new SkyLook { Top = new Color32(7,9,15,255), Horizon = new Color32(5,6,9,255),
            Ambient = new Color32(8,9,13,255), Sun = new Color32(168,138,116,255), SunPitch = 4, MoonIntensity = .07f,
            FogDensity = .05f, Glow = .03f, Reflections = .05f, Moon = 1, Stars = 1, Mist = .7f, Fireflies = .3f, Shine = 1, Bloom = .45f };
        public SkyLook Dawn = new SkyLook { Top = new Color32(96,110,130,255), Horizon = new Color32(142,130,126,255),
            Ambient = new Color32(48,52,58,255), Sun = new Color32(255,190,150,255), SunIntensity = .55f, SunPitch = 11,
            FogDensity = .034f, Glow = .6f, Reflections = .5f, Moon = .2f, Mist = 1, Life = .5f, Rays = .5f, Shine = .4f, Exposure = .1f, Contrast = 8, Saturation = 8, Bloom = .5f, Split = .4f };
        public float TreeDistance = 150, PlantDistance = 70, CoverDistance = 50;
    }
}
