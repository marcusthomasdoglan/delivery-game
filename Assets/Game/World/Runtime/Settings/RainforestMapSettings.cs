using UnityEngine;

namespace DeliveryGame.World
{
    [CreateAssetMenu(menuName = "Delivery Game/World/Rainforest settings")]
    public sealed class RainforestMapSettings : ScriptableObject
    {
        public Vector2 MapSize = new Vector2(500, 500);
        public float TerrainHeight = 60;
        public int HeightmapResolution = 513;
        public float LowlandHeight = 12, HillAmplitude = 3, HillWavelength = 160;
        public int NoiseOctaves = 4;
        public float BoundaryBand = 25, BoundaryMargin = 10;
        public Vector2 BoundaryRise = new Vector2(12, 18);
        public float BoundaryWallHeight = 35, BoundaryWallThickness = 2;
        public float StartRadius = 18, StartWaterClearance = 15;
        public Vector2 StartEdgeDistance = new Vector2(60, 140);
        public float PlayerClearRadius = 4, SpawnSeparation = 10;
        public Vector2 VanFootprint = new Vector2(2, 4.5f);
        public float VanHeight = 2.3f, VanClearance = 3, ItemAreaSize = 4;
        [Range(4, 6)] public int HouseCount = 5;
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
        public float TrackWidth = 7, TrackShoulder = 2, RouteWidth = 6;
        public float MaxGrade = 12, TrackTargetGrade = 8, TrackCrossSlope = 5, RouteCrossSlope = 8;
        public Vector2 TrackLengthRange = new Vector2(900, 1400);
        public float TrackNearPadDistance = 30, TrackEndPadDistance = 20, DeadEndHouseDistance = 40;
        public float OverheadClearance = 3.5f, SurfaceStepLimit = .15f;
        public float BridgeModuleLength = 4, BridgeWidth = 6, BridgeRampDrop = .8f;
        public float FordLength = 8, FordOverallWidth = 10, FordDepth = .25f, MaxFordDepth = .3f;
        public float CameraHeight = 1.5f, GridCellSize = 4, SampleSpacing = 2;
        public int AttemptLimit = 50;
        public string[] HouseLabels = { "Casa Roja", "Casa Verde", "Casa Azul", "Casa Amarilla", "Casa Blanca", "Casa Negra", "Casa Naranja", "Casa Morada" };
        public GameObject[] Houses = new GameObject[0];
        public GameObject BridgeDeck, BridgeRamp, Ford, StartDepot;
        public Material Water, GroundMaterial, TrackMaterial, StructureMaterial, DoorMaterial;
        public Color GroundColor = new Color(.227f, .196f, .157f);
        public Color TrackColor = new Color(.43f, .36f, .28f);
        public Color WaterColor = new Color(.102f, .180f, .196f);
        [Tooltip("Optional ScriptableObject implementing IMapDressingStage. Components on the generator are also supported.")]
        public ScriptableObject DressingStage;
    }
}
