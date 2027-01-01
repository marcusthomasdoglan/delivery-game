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
    // A house model, the ground it needs in metres, and where its doorstep ends: to the right and ahead of the middle.
    [System.Serializable]
    public struct HouseDesign
    {
        public GameObject Prefab;
        public float Ground;
        public Vector2 Door;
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
        [Range(4, 16)] public int HouseCount = 16;
        public Vector2 HouseFootprint = new Vector2(8, 8);
        public float HouseHeight = 4, HousePadSize = 14, PadBlend = 4;
        public float HouseStartDistance = 110, HouseSpacing = 90, HouseBoundaryMargin = 20;
        public float HouseWaterClearance = 12, HouseMaxOriginalSlope = 10;
        public int MonsterCount = 12;
        public float MonsterStartDistance = 60, MonsterSpacing = 15, MonsterClearRadius = 1.5f;
        public Vector2 MonsterRouteDistance = new Vector2(4, 20);
        [Tooltip("The main river changes its width along the way, between these two.")]
        public Vector2 MainRiverWidth = new Vector2(18, 42), TributaryWidth = new Vector2(4, 8);
        public Vector2 MainDepth = new Vector2(7.6f, 8.2f), TributaryDepth = new Vector2(.5f, 1);
        public int MaxTributaries = 2;
        public float WaterLevel = 9, BankWidth = 2;
        [Tooltip("Riverbanks: a nearly flat beach, then a slope up to the hills. Shallows are the sloping part of the riverbed.")]
        [Min(0)] public float BeachWidth = 3, BeachRise = .55f, Shallows = 3.2f;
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
        public string[] HouseLabels = { "Red House", "Green House", "Blue House", "Yellow House", "White House", "Black House", "Orange House", "Purple House",
            "Pink House", "Brown House", "Gray House", "Golden House", "Turquoise House", "Silver House", "Copper House", "Olive House" };
        [Tooltip("One house for each name above, in the same order. Filled in by Delivery Game > World > Build houses. Empty: the burrows below.")]
        public HouseDesign[] HouseDesigns = new HouseDesign[0];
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
        [Range(0,1)] public float LianaChance = .64f;
        [Min(4)] public float RiverLianaSpacing = 7;
        public float LianaDistance = 80;
        [Tooltip("Measured from the tree models by Set up liana model. Run it again after changing a tree.")]
        public TrunkShape[] TrunkShapes = new TrunkShape[0];
        [Tooltip("Filled in by Delivery Game > World > Measure tree roots.")]
        public RootShape[] RootShapes = new RootShape[0];
        [Tooltip("About how many metres lie between two fallen trees, logs, snags or rocks in the rivers. Above 90 there are hardly any.")]
        [Min(8)] public float DebrisSpacing = 19;
        [Tooltip("How thick the forest is: 1 is the first version, 1.2 has 20 % more trees, plants and ground cover.")]
        [Range(1,1.5f)] public float Vegetation = 1.2f;
        [Tooltip("How many of the bushes and big-leaved shrubs are kept. 1 is all of them. Everything else stays where it is.")]
        [Range(0,1)] public float Bushes = .67f;
        [Tooltip("How solid leaves still look right in front of a player deep in a bush. They fade with distance. 1 never lets anyone see through.")]
        [Range(0,1)] public float BushVeil = .4f;
        [Tooltip("No spot is further than about this from a plant, in metres. Smaller gives smaller gaps between the plants. 0 turns it off.")]
        [Min(0)] public float OpenGround = 3;
        [Tooltip("Plants keep this far from the old start point. The level ground around it is StartRadius.")]
        [Min(3)] public float ClearingRadius = 5;
        [Tooltip("The open circle around every house, measured from its middle. No trees and no bushes, so one can see it.")]
        [Range(0, 40)] public float HouseClearing = 17;
        [Tooltip("Patches of fallen leaves with wood sorrel, moss cushions and mushrooms. 0 leaves the floor green everywhere.")]
        [Range(0,1.5f)] public float Litter = 1;
        [Tooltip("How far leaves and plants move in the wind. 0 is a still forest. Bamboo never moves.")]
        [Range(0,2)] public float Wind = 1;
        [Tooltip("Moss on trunks, roots, stones and fallen logs.")]
        [Range(0,1)] public float Moss = .9f;
        [Tooltip("A huge fallen trunk to walk under on the way to each house, with mushrooms in the color of that house.")]
        public bool FallenGiants = true;
        [Header("Vines over the river")]
        [Tooltip("About one crossing for this many metres of river. 0 turns them off.")]
        [Min(0)] public float VineCrossingSpacing = 95;
        [Tooltip("How wide the river may be where a vine crosses it, and how high the decks stand above the water at least.")]
        [Min(10)] public float VineReach = 33;
        [Min(2)] public float VineDeckHeight = 3.7f;
        [Tooltip("The middle of the old bridge is missing. Without this it is whole again and everyone can simply walk over.")]
        public bool BrokenBridge = true;
        [Tooltip("The small lamp at every crossing.")]
        public GameObject VineLantern;
        public Color VineGlow = new Color(1,.62f,.28f);
        [Min(0)] public float VineGlowStrength = 2.4f;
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
        public SkyLook Dark = new SkyLook { Top = new Color(.1121f,.1428f,.1284f), Horizon = new Color(.1149f,.1451f,.1232f), Ambient = new Color(.5064f,.5564f,.5169f), Sun = new Color(1,.9453f,.8323f), Haze = new Color(.1897f,.206f,.1473f),
            SunIntensity = 1.2f, SunPitch = 34, FogDensity = .034f, Glow = .1f, Reflections = .3f, Mist = .6f, Rays = .4f, Fireflies = .7f, Shine = 1, Exposure = .55f, Contrast = 4, Saturation = -6, Bloom = .4f, Split = 1 };
        public SkyLook Rain = new SkyLook { Top = new Color(.5064f,.5371f,.5371f), Horizon = new Color(.5271f,.5469f,.522f), Ambient = new Color(.68f,.7152f,.7084f), Sun = new Color(.9309f,.9547f,.964f), Haze = new Color(.5838f,.5882f,.5469f),
            SunIntensity = .9f, SunPitch = 34, FogDensity = .027f, Glow = .12f, Reflections = .8f, Mist = 1, Shine = .4f, Exposure = .3f, Contrast = 5, Saturation = -14, Bloom = .3f, Split = .9f, Clouds = 1 };
        public SkyLook Mist = new SkyLook { Top = new Color(.6343f,.65f,.6343f), Horizon = new Color(.6343f,.65f,.6262f), Ambient = new Color(.7354f,.7611f,.7484f), Sun = new Color(1,.964f,.8962f), Haze = new Color(.7354f,.7152f,.65f),
            SunIntensity = 1.8f, SunPitch = 34, FogDensity = .08f, Glow = .15f, Reflections = .6f, Mist = 1.2f, Rays = .4f, Shine = .3f, Life = .2f, Exposure = .22f, Contrast = 3, Saturation = -12, Bloom = .35f, Split = .9f, Clouds = 1 };
        [Header("Time of day")]
        public SkyLook Day = new SkyLook { Top = new Color(.8323f,.8543f,.8543f), Horizon = new Color(.8434f,.8379f,.7611f), Ambient = new Color(.9777f,1.0443f,1.0529f), Sun = new Color(1,.9063f,.7484f), Haze = new Color(1.1068f,.9822f,.7977f),
            SunIntensity = 8.2f, SunPitch = 34, FogDensity = .0125f, Glow = .15f, Mist = .55f, Rays = .75f, Shine = .1f, Life = 1, Exposure = .32f, Contrast = 9, Saturation = -4, Bloom = .25f, Split = 1, Clouds = 1 };
        public SkyLook Golden = new SkyLook { Top = new Color(.8095f,.7354f,.6343f), Horizon = new Color(.6652f,.618f,.5657f), Ambient = new Color(.7977f,.7736f,.7736f), Sun = new Color(1,.7674f,.5064f), Haze = new Color(1.0864f,.8095f,.5371f),
            SunIntensity = 5.5f, SunPitch = 15, FogDensity = .015f, Glow = .15f, Reflections = .8f, Mist = .7f, Rays = 1, Fireflies = .15f, Shine = .2f, Life = .9f, Exposure = .2f, Contrast = 8, Bloom = .35f, Split = .9f, Clouds = .8f };
        [Tooltip("Just before full night: a pale warm sky behind trees that are almost black.")]
        public SkyLook Dusk = new SkyLook { Top = new Color(.3227f,.2671f,.2348f), Horizon = new Color(.2892f,.2601f,.2238f), Ambient = new Color(.2601f,.2401f,.2266f), Sun = new Color(1,.68f,.4614f), Haze = new Color(.5271f,.3656f,.2348f),
            SunIntensity = .35f, SunPitch = 8, FogDensity = .019f, Glow = .2f, Reflections = .3f, Moon = 1, Stars = .1f, Mist = .9f, Rays = .5f, Fireflies = 1, Shine = .6f, Life = .1f, Exposure = .55f, Bloom = .5f, Split = .6f, Clouds = .3f };
        public SkyLook Night = new SkyLook { Top = new Color(.0118f,.018f,.0338f), Horizon = new Color(.0085f,.0119f,.0213f), Ambient = new Color(.0657f,.08f,.1121f), Sun = new Color(.6588f,.5412f,.4549f), Haze = new Color(.018f,.0265f,.0444f),
            SunPitch = 4, MoonIntensity = .16f, FogDensity = .04f, Glow = .03f, Reflections = .05f, Moon = 1, Stars = 1, Mist = .7f, Fireflies = .3f, Shine = 1, Exposure = 1.6f, Bloom = .45f, Split = .5f };
        public SkyLook Dawn = new SkyLook { Top = new Color(.4366f,.4236f,.4366f), Horizon = new Color(.5564f,.5117f,.4956f), Ambient = new Color(.4845f,.4845f,.5169f), Sun = new Color(1,.7977f,.65f), Haze = new Color(.8808f,.7014f,.5657f),
            SunIntensity = 2.6f, SunPitch = 11, FogDensity = .024f, Glow = .2f, Reflections = .5f, Moon = .2f, Mist = 1, Rays = .9f, Shine = .4f, Life = .5f, Exposure = .3f, Contrast = 5, Saturation = -2, Bloom = .35f, Split = .8f, Clouds = .5f };
        public float TreeDistance = 150, PlantDistance = 70, CoverDistance = 50;
    }
}
