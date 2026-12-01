using System.Collections.Generic;
using System.Text;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

/// Детермінована генерація: seed -> рельєф, стежки, POI, текстури, дерева, трава, префаби.
/// Оригінальний TerrainData НІКОЛИ не змінюється: працюємо з копією (_Work.asset в Editor / Instantiate у білді).
/// Усі заспавнені об'єкти лежать у дочірньому контейнері "_GeneratedWorld".
[DisallowMultipleComponent]
public class ForestGenerator : MonoBehaviour
{
    public enum PoiType { Clearing, Pit, Lake, Hill }

    public enum CabinHeightMode
    {
        KeepCabinHeight_ReliefFollows,   // хата лишається де є, рельєф підлаштовується під її висоту (рекомендовано)
        SnapCabinToTerrain,              // хата зсувається по Y під природний рельєф
        KeepCabinHeight_FlattenYard      // хата лишається, двір вирівнюється (може дати яму/гору)
    }

    [System.Serializable]
    public class PrefabSpawn
    {
        public GameObject prefab;
        [Min(0)] public int count = 5;
        public float minSpacing = 8f;          // до інших заспавнених префабів (береться максимум з двох)
        public float maxSlope = 20f;
        public float pathClearance = 3f;       // від краю стежки
        public float cabinClearance = 6f;      // додатково до cabinClearRadius
        public float edgeMargin = 20f;
        public Vector2 scaleRange = Vector2.one;
        public bool alignToNormal;
        public float yOffset;
        public Vector2Int clusterSize = new Vector2Int(1, 1);   // скільки об'єктів у групі (мін, макс); count = кількість груп
        public float clusterRadius = 4f;
        public float memberSpacing = 1.5f;
    }

    [System.Serializable]
    public class Polyline
    {
        public List<Vector3> pts = new List<Vector3>();
        public bool closed;
        public float width;                       // 0 = pathWidth
        public bool joinStart, joinEnd;           // кінець приєднаний до іншої стежки
    }

    [System.Serializable]
    public class Poi
    {
        public PoiType type;
        public Vector3 pos;       // world; Y = земля (Lake: рівень води)
        public float radius;
        public float groundM;     // локальна висота опорної землі (м)
        public float depth;
        public float waterRadius;
    }

    const string ContainerName = "_GeneratedWorld";

    [Header("Refs")]
    public Terrain terrain;
    public Transform cabinTransform;          // pivot = рівень землі під хатою
    public MapBoundary boundary;              // optional
    [SerializeField] TerrainData originalData;

    [Header("Map size")]
    [Range(1f, 2.5f)] public float mapScale = 1.35f;     // у скільки разів карта більша за оригінальний TerrainData (X/Z)
    public bool centerMapOnCabin = true;                 // хата завжди в центрі карти
    [SerializeField, HideInInspector] Vector3 originalTerrainPos;
    [SerializeField, HideInInspector] bool hasOriginalPos;

    [Header("Seed")]
    public int seed = 12345;
    public bool generateOnStart = true;
    public bool randomSeedOnStart = false;
    public int maxRetries = 5;                // GenerateValidated: скільки наступних seed пробувати
    public int validateStartSeed = 1;         // для Validate Seeds
    public int validateCount = 20;
    public float maxPathSlope = 25f;          // макс. нахил стежки (градуси)

    [Header("Game")]
    public bool keepSeedForSave = true;       // «Нова гра» -> нова карта, «Продовжити» -> та сама
    const string SeedKey = "ForestSeed";

    [Header("Player spawn")]
    public Transform player;                  // гравець з Hierarchy (якщо порожньо — шукається у сцені)
    public GameObject playerPrefab;           // тільки якщо гравця у сцені немає
    public bool spawnPlayerNearCabin = true;  // на старті ставити гравця перед хатою
    public float spawnDistance = 5f;          // метрів від стіни хати
    public Transform playerSpawnPoint;        // optional: порожній об'єкт, де саме має з'явитися гравець

    [Header("Relief (meters)")]
    public float baseHeight = 8f;
    public float hillAmplitude = 16f;
    public float noiseScale = 140f;
    [Range(1, 6)] public int octaves = 5;
    [Range(0.1f, 0.9f)] public float persistence = 0.5f;
    public float lacunarity = 2f;
    [Range(0.5f, 3f)] public float reliefContrast = 1.6f;   // >1 = виразніші пагорби/низини
    public float ridgeAmplitude = 6f;         // гребені та яри (ridged noise)
    public float warpStrength = 25f;                         // domain warp: менш «шумовий» вигляд
    public float edgeWidth = 50f;
    public float edgeRise = 20f;

    [Header("Cabin")]
    public GameObject cabinPrefab;            // optional: якщо хати ще нема на сцені, генератор поставить цю (один раз)
    public CabinHeightMode cabinHeightMode = CabinHeightMode.KeepCabinHeight_ReliefFollows;
    public float cabinGroundOffset = 0f;      // + піднімає двір відносно найнижчої точки моделі хати
    public float cabinFlatRadius = 10f;       // рівний двір
    public float cabinBlendRadius = 22f;      // плавний перехід у рельєф
    public float cabinClearRadius = 14f;      // без дерев/трави/префабів

    [Header("Path")]
    public float loopRadius = 60f;            // радіус внутрішнього кільця (множиться на mapScale)
    [HideInInspector] public float loopJitter = 0.2f;                // не використовується (залишено для сумісності)
    [Range(6, 64)] public int loopControlPoints = 14;                // поворотних точок у внутрішньому кільці = половина (5..9)
    [Range(0f, 0.45f)] public float ringIrregularity = 0.3f;         // наскільки кільця «криві»
    [Range(0f, 1f)] public float roadWinding = 0.7f;                 // звивистість доріг
    [Range(0f, 4f)] public float roadMeander = 1.6f;                 // дрібні вигини, метри
    public float roadSlopeAvoidance = 3f;                            // дороги обходять круті схили
    public bool outerRing = true;
    [Range(0, 6)] public int ringConnectors = 3;                     // перемички між кільцями
    [Range(0, 20)] public int deadEndCount = 8;                      // тупикові стежки
    public Vector2 deadEndLength = new Vector2(35f, 80f);
    [Range(0.4f, 1f)] public float sideRoadWidth = 0.8f;             // ширина бічних доріг (частка pathWidth)
    [Range(0.4f, 1f)] public float trailWidth = 0.65f;               // ширина тупикових стежок
    public float pathWidth = 3f;
    public float pathBlend = 3f;
    public float pathSampleStep = 1f;         // має бути <= pathWidth
    public float pathSmoothLength = 20f;
    public int groundLayer = 0;
    public int pathLayer = 1;

    [Header("Path network")]
    public float cabinFrontYawOffset = 0f;    // поворот «переду» хати відносно transform.forward (0/90/180/270 — дивись зелену стрілку-Gizmo)
    public float pathStartPadding = 2f;       // відступ початку стежки від стіни хати
    public bool connectClearings = true;
    public bool connectLakes = true;
    public bool connectPits = true;
    [HideInInspector] public int extraTrailCount = 4;                // замінено на deadEndCount
    [HideInInspector] public Vector2 trailLength = new Vector2(30f, 70f);   // замінено на deadEndLength
    public float trailSeparation = 12f;       // мін. відстань між стежками
    public List<Transform> pathTargets = new List<Transform>();   // власні локації: стежка від мережі до кожної
    public float pathTargetStopDistance = 3f;

    [Header("Trees")]
    [HideInInspector] public float treeSpacing = 7f;                 // замінено на «дерев на 100 м²»
    [HideInInspector] public float treeDensity = 0.75f;              // замінено на «дерев на 100 м²»
    [Range(0.3f, 2f)] public float treeAmount = 1f;                  // загальна кількість дерев (1 = норма)
    [Header("Дерев на 100 м² (однаково для кожного seed)")]
    [Range(0f, 5f)] public float pathTrees = 2.5f;                   // біля стежок
    [Range(0f, 5f)] public float forestTrees = 1.9f;                 // середня відстань
    [Range(0f, 5f)] public float farTrees = 0.8f;                    // глушина, куди гравець майже не ходить
    [Range(0f, 5f)] public float edgeTrees = 1.1f;                   // смуга на краю карти (горизонт)
    [Range(0f, 5f)] public float cabinTrees = 2.3f;                  // навколо хати (не менше цього)
    public float cabinForestRadius = 45f;                            // зона навколо двору без галявин і POI
    [Range(0f, 1f)] public float meadowStrength = 0.3f;              // галявини вдалині від хати та стежок (0 = без)
    public float nearPathBand = 20f;                                 // ширина зони «біля стежок»
    public float farDistance = 65f;                                  // далі цього = farTrees
    public float pathTreeGap = 1.2f;                                 // мін. відстань дерева від краю стежки
    public float minTreeGap = 2.6f;                                  // мін. відстань між деревами
    public float treeClearance = 2f;                                 // відступ від хати та POI
    public float maxTreeSlope = 35f;
    public float treeNoiseScale = 60f;
    public float treeBiomeScale = 90f;                          // розмір зон різних порід / галявин
    [Range(0f, 0.5f)] public float meadowThreshold = 0.33f;     // більше = більше відкритих галявин (0 = без)

    [Header("Terrain prototypes (якщо заповнено — підміняють TerrainData у робочій копії)")]
    public GameObject[] treePrefabs;
    public GameObject[] detailPrefabs;        // трава/папороть/кущі (префаби з MeshRenderer на корені)
    public float detailMinSize = 0.8f;
    public float detailMaxSize = 1.5f;
    [HideInInspector] public float grassDrawDistance = 70f;        // замінено на grassDistance
    public int detailResolution = 512;        // кратне 16

    [Header("Ground paint (шар стежки використовується як «земля»)")]
    public bool dirtYard = true;
    public bool dirtPoiBanks = true;

    [Header("Terrain layers (підміняють шари TerrainData у робочій копії, якщо заповнено)")]
    public TerrainLayer[] terrainLayers;      // 0 = ground, 1 = path, далі довільні
    public int rockLayer = 2;                 // скеля на схилах (-1 = вимкнено)
    public int patchLayer = 3;                // плями моху/листя (-1 = вимкнено)
    public float rockSlope = 22f;
    [Range(0f, 1f)] public float patchAmount = 0.6f;
    public float patchNoiseScale = 18f;

    [Header("Grass")]
    public GameObject[] grassPrefabs;                 // трава; префаби з "Grass" у назві з інших списків теж садяться як трава
    [HideInInspector] public int grassAmount = 7;     // замінено на grassPerCell

    [Header("Performance (головне для FPS)")]
    [Range(0f, 10f)] public float grassPerCell = 2.5f;          // кущиків трави на ~1 м²
    [Range(15f, 80f)] public float grassDistance = 40f;         // далі цього трава не малюється
    public bool grassLowerLod = true;                           // брати легшу модель (LOD1), якщо вона є в префабі
    [Range(50f, 500f)] public float treeDrawDistance = 200f;    // далі цього дерева/кущі не малюються

    [Header("Other details")]
    [Range(0, 16)] public int detailDensity = 8;
    public float detailNoiseScale = 25f;

    [Header("Prefab props")]
    public List<PrefabSpawn> prefabSpawns = new List<PrefabSpawn>();

    [Header("Points of interest")]
    public float poiMargin = 10f;                         // мінімальний зазор між POI / стежкою / хатою
    public int clearingCount = 2;
    public Vector2 clearingRadius = new Vector2(14f, 20f);
    public List<GameObject> abandonedCabinPrefabs = new List<GameObject>();
    public int pitCount = 3;
    public Vector2 pitRadius = new Vector2(6f, 12f);
    public float pitDepth = 5f;
    public int hillCount = 2;                             // пагорби з вишкою/руїною на вершині
    public Vector2 hillRadius = new Vector2(16f, 26f);
    public float hillHeight = 9f;
    public bool connectHills = true;
    public List<GameObject> hillPrefabs = new List<GameObject>();
    public int lakeCount = 1;
    public Vector2 lakeRadius = new Vector2(18f, 28f);
    public float lakeDepth = 4f;
    [Range(0.2f, 0.9f)] public float lakeWaterFill = 0.5f;   // частка глибини, залита водою
    public Material waterMaterial;            // матеріал для плейсхолдера води
    public GameObject waterPrefab;                            // null = плоский циліндр-плейсхолдер
    public float waterPrefabUnitSize = 1f;                    // діаметр waterPrefab при scale 1

    [Header("Gizmos")]
    public bool gizmoCabinZones = true;
    public bool gizmoPaths = true;
    public bool gizmoPathWidth = false;
    public bool gizmoPois = true;
    public bool gizmoBounds = false;

    [SerializeField, HideInInspector] List<Polyline> paths = new List<Polyline>();   // [0] = внутрішнє кільце, [1] = стежка від хати, далі = решта
    [SerializeField, HideInInspector] List<Poi> pois = new List<Poi>();

    readonly StringBuilder notes = new StringBuilder();
    float heightShift;
    bool quiet;
    [SerializeField, HideInInspector] float lastCabinGroundY;   // світовий Y двору (для Gizmos/логу)
    static readonly Vector3[] NoPoints = new Vector3[0];
    [SerializeField, HideInInspector] bool hasHouse;            // чи знайдено справжню хату
    [SerializeField, HideInInspector] Vector3 cabinCenter;      // центр моделі хати
    [SerializeField, HideInInspector] float yardFlat, yardClear;   // радіуси з урахуванням розміру моделі

    // ---------- Public API для майбутніх систем ----------
    public IReadOnlyList<Vector3> LoopPoints => paths.Count > 0 ? (IReadOnlyList<Vector3>)paths[0].pts : NoPoints;
    public IReadOnlyList<Vector3> SpurPoints => paths.Count > 1 ? (IReadOnlyList<Vector3>)paths[1].pts : NoPoints;
    public IReadOnlyList<Poi> PointsOfInterest => pois;
    public Vector3 CabinPosition => hasHouse && cabinTransform ? cabinTransform.position : cabinCenter;

    public struct PathSample { public Vector3 position; public Vector3 tangent; }

    /// Рівномірні точки вздовж кільцевої стежки (патруль, фотопастки).
    public List<PathSample> SampleLoop(float spacing)
    {
        var res = new List<PathSample>();
        if (paths.Count == 0) return res;
        List<Vector3> pts = paths[0].pts;
        int n = pts.Count;
        if (n < 3) return res;
        float acc = spacing;
        for (int i = 0; i < n; i++)
        {
            Vector3 a = pts[i], b = pts[(i + 1) % n];
            if (acc >= spacing)
            {
                acc = 0f;
                res.Add(new PathSample { position = a, tangent = (b - pts[(i - 1 + n) % n]).normalized });
            }
            acc += Vector3.Distance(a, b);
        }
        return res;
    }

    /// Точка збоку від стежки, Y підігнано під рельєф.
    public Vector3 PointBesidePath(PathSample s, float offset)
    {
        Vector3 side = Vector3.Cross(Vector3.up, s.tangent).normalized;
        Vector3 p = s.position + side * offset;
        p.y = terrain.SampleHeight(p) + terrain.transform.position.y;
        return p;
    }

    public float DistanceToPath(Vector3 w)
    {
        float best = float.MaxValue;
        for (int k = 0; k < paths.Count; k++)
        {
            List<Vector3> pts = paths[k].pts;
            for (int i = 0; i < pts.Count; i++)
            {
                float dx = pts[i].x - w.x, dz = pts[i].z - w.z;
                float d = dx * dx + dz * dz;
                if (d < best) best = d;
            }
        }
        return Mathf.Sqrt(best);
    }

    float WidthOf(Polyline pl) => pl.width > 0f ? pl.width : pathWidth;

    /// Відстань до краю найближчої стежки (від'ємна = на стежці).
    public float PathEdgeDistance(Vector3 w)
    {
        float best = float.MaxValue;
        for (int k = 0; k < paths.Count; k++)
        {
            List<Vector3> pts = paths[k].pts;
            float hw = WidthOf(paths[k]) * 0.5f;
            for (int i = 0; i < pts.Count; i++)
            {
                float dx = pts[i].x - w.x, dz = pts[i].z - w.z;
                float d = dx * dx + dz * dz, lim = best + hw;
                if (lim > 0f && d < lim * lim) best = Mathf.Sqrt(d) - hw;
            }
        }
        return best;
    }

    public bool IsProtected(Vector3 w, float extra = 0f)
    {
        if (yardClear > 0f && Flat(w.x, w.z, cabinCenter) < yardClear + extra) return true;
        if (PathEdgeDistance(w) < extra) return true;
        return InsidePoi(w, extra);
    }

    bool InsidePoi(Vector3 w, float extra)
    {
        for (int i = 0; i < pois.Count; i++)
            if (Flat(w.x, w.z, pois[i].pos) < ProtectRadius(pois[i]) + extra) return true;
        return false;
    }

    static float ProtectRadius(Poi p) => p.type == PoiType.Pit ? p.radius * 0.8f : p.type == PoiType.Hill ? p.radius * 0.3f : p.radius;

        // ---------- Entry points ----------
    System.Collections.IEnumerator Start()
    {
        if (generateOnStart) GenerateOnPlay();
        yield return null;                      // інші Start() (скрипти гравця) вже відпрацювали
        PlacePlayer();
        yield return new WaitForFixedUpdate();
        PlacePlayer();                          // страховка: якщо скрипт гравця знову його зсунув
    }

    void GenerateOnPlay()
    {
        if (!keepSeedForSave) GenerateValidated();
        else if (PlayerPrefs.HasKey(SeedKey))
        {
            seed = PlayerPrefs.GetInt(SeedKey);
            Generate();
        }
        else
        {
            seed = Random.Range(1, int.MaxValue);
            GenerateValidated();
            PlayerPrefs.SetInt(SeedKey, seed);
            PlayerPrefs.Save();
        }
    }

    /// Викликати з меню при «Нова гра»: наступний запуск лісу створить нову карту.
    public static void NewMap()
    {
        PlayerPrefs.DeleteKey(SeedKey);
        PlayerPrefs.Save();
    }

    public static bool HasSavedMap => PlayerPrefs.HasKey(SeedKey);
    public static int SavedSeed => PlayerPrefs.GetInt(SeedKey, 0);

    // ---------- Player ----------
    void PlacePlayer()
    {
        if (!terrain || !terrain.terrainData) return;
        Transform body = FindPlayer();
        if (!body)
        {
            if (spawnPlayerNearCabin)
                Debug.LogError("ForestGenerator v10: гравця не знайдено. Перетягніть гравця з Hierarchy в поле Player або його префаб у поле Player Prefab.");
            return;
        }

        var cc = body.GetComponent<CharacterController>();
        if (cc) cc.enabled = false;               // інакше CharacterController поверне стару позицію
        Physics.SyncTransforms();

        Vector3 pos = body.position;
        Quaternion rot = body.rotation;
        if (spawnPlayerNearCabin && playerSpawnPoint)
        {
            pos = playerSpawnPoint.position;
            rot = Quaternion.Euler(0f, playerSpawnPoint.eulerAngles.y, 0f);
        }
        else if (spawnPlayerNearCabin) FindSpawnNearCabin(body, cc, out pos, out rot);

        float ground = GroundY(pos);
        if (pos.y < ground - 0.05f) pos.y = ground + 0.1f;
        body.SetPositionAndRotation(pos, rot);

        if (cc) cc.enabled = true;
        Physics.SyncTransforms();
        Debug.Log($"ForestGenerator v10: гравець '{body.name}' з'явився в ({pos.x:F1}; {pos.y:F1}; {pos.z:F1})");
    }

    float GroundY(Vector3 p) => terrain.SampleHeight(p) + terrain.transform.position.y;

    /// Повертає об'єкт гравця з CharacterController: з поля Player, зі сцени або створений із префаба.
    Transform FindPlayer()
    {
        if (player && !player.gameObject.scene.IsValid())      // у поле Player перетягнули префаб із Project
        {
            playerPrefab = player.gameObject;
            player = null;
        }
        Transform body = ControllerOf(player);

        if (!body)
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
                foreach (CharacterController c in root.GetComponentsInChildren<CharacterController>(true))
                    if (!body && (c.GetComponent("PlayerMovement") || c.CompareTag("Player"))) body = c.transform;

        if (!body && playerPrefab) body = ControllerOf(Instantiate(playerPrefab).transform);
        if (!body) return player;

        for (Transform t = body; t; t = t.parent)
            if (!t.gameObject.activeSelf)
            {
                t.gameObject.SetActive(true);
                Debug.LogWarning($"ForestGenerator: об'єкт '{t.name}' був вимкнений — увімкнено, щоб гравець з'явився.");
            }
        player = body;
        return body;
    }

    static Transform ControllerOf(Transform t)
    {
        if (!t) return null;
        CharacterController c = t.GetComponentInParent<CharacterController>(true);
        if (!c) c = t.GetComponentInChildren<CharacterController>(true);
        return c ? c.transform : null;
    }

    /// Перед фасадом хати; якщо там щось стоїть — трохи далі або збоку. Обличчям до хати.
    void FindSpawnNearCabin(Transform body, CharacterController cc, out Vector3 pos, out Quaternion rot)
    {
        bool house = CabinBounds(out Bounds b);
        Vector3 center = house ? b.center : cabinCenter;
        Vector3 front = CabinFront();
        float radius = cc ? Mathf.Max(0.3f, cc.radius) : 0.4f;
        float height = cc ? Mathf.Max(1.8f, cc.height) : 1.8f;

        float[] angles = { 0f, 30f, -30f, 60f, -60f, 100f, -100f, 140f, -140f, 180f };
        pos = Vector3.zero;
        bool found = false;
        for (int i = 0; i < angles.Length && !found; i++)
            for (int step = 0; step < 3 && !found; step++)
            {
                Vector3 p = SpawnCandidate(center, Quaternion.Euler(0f, angles[i], 0f) * front, house, b, spawnDistance + step * 2f);
                if (SpawnFree(p, body, radius, height)) { pos = p; found = true; }
            }
        if (!found) pos = SpawnCandidate(center, front, house, b, spawnDistance);

        Vector3 look = new Vector3(center.x - pos.x, 0f, center.z - pos.z);
        rot = look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look.normalized) : Quaternion.identity;
    }

    Vector3 SpawnCandidate(Vector3 center, Vector3 dir, bool house, Bounds b, float distance)
    {
        float wall = house ? Mathf.Abs(dir.x) * b.extents.x + Mathf.Abs(dir.z) * b.extents.z : 0f;
        Vector3 p = center + dir * (wall + distance);
        p.y = GroundY(p) + 0.1f;
        return p;
    }

    static bool SpawnFree(Vector3 p, Transform body, float radius, float height)
    {
        Vector3 bottom = p + Vector3.up * (radius + 0.15f), top = p + Vector3.up * (height - radius + 0.15f);
        foreach (Collider c in Physics.OverlapCapsule(bottom, top, radius, ~0, QueryTriggerInteraction.Ignore))
            if (!(c is TerrainCollider) && !c.transform.IsChildOf(body)) return false;
        return true;
    }

    System.Random Sub(int k) => new System.Random(unchecked(seed * 73856093 ^ (k + 1) * 19349663));

    [ContextMenu("Generate")]
    public void Generate()
    {
        if (!terrain) { Debug.LogError("ForestGenerator: призначте terrain"); return; }
        notes.Length = 0;
        TerrainData td = GetWorkData();          // спершу TerrainData: далі код на нього покладається
        hasHouse = ResolveCabin();
        if (!hasHouse)
            Debug.LogWarning("ForestGenerator v10: хату не знайдено — карту побудовано навколо центру. Перетягніть хату з Hierarchy в поле Cabin Transform і натисніть Generate ще раз.");
        HideBuilderCubes();

        ClearGenerated();
        CacheCabin();
        ApplyMapSize(td);

        Vector3 o = terrain.transform.position, size = td.size;
        System.Random r0 = Sub(0);
        var noiseOff = new Vector2(r0.Next(0, 10000), r0.Next(0, 10000));

        float cabinGroundM = ResolveCabinGround(o, size, noiseOff);
        o = terrain.transform.position;       // Y терейну міг змінитися під висоту хати
        lastCabinGroundY = o.y + cabinGroundM;
        BuildPois(Sub(2), o, size, noiseOff);
        BuildRoads(Sub(1), o, size, noiseOff);

        int R = td.heightmapResolution;
        float[,] H = BuildHeights(R, o, size, noiseOff, cabinGroundM);
        ApplyPathToHeights(H, R, o, size);
        td.SetHeights(0, 0, H);

        ApplyPrototypes(td);
        PaintTextures(td, o, size);
        int trees = PlaceTrees(td, Sub(3), o, size);
        PlaceDetails(td, Sub(4), o, size);

        Transform root = GetContainer();
        SpawnPoiObjects(Sub(5), root);
        int props = SpawnPrefabs(td, Sub(6), o, size, root);

        terrain.Flush();
        AssignData(td);                       // перебудова TerrainCollider
        var terrainCollider = terrain.GetComponent<TerrainCollider>();
        if (terrainCollider && terrainCollider.enabled)
        {
            terrainCollider.enabled = false;  // перемикання, щоб підхопилися колайдери нових дерев
            terrainCollider.enabled = true;
        }
        if (boundary) boundary.Build();

#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            EditorUtility.SetDirty(td);
            EditorUtility.SetDirty(this);
            EditorSceneManager.MarkSceneDirty(gameObject.scene);
        }
#endif
        if (!quiet) Debug.Log($"Forest v10: cabin='{(hasHouse ? cabinTransform.name : "немає")}' at ({cabinCenter.x:F0}; {cabinCenter.z:F0}) seed={seed} trees={trees} props={props} poi={pois.Count} paths={paths.Count} cabinGroundY={lastCabinGroundY:F2}{notes}");
    }

    [ContextMenu("Generate (random seed)")]
    public void GenerateRandomSeed()
    {
        seed = (int)(System.DateTime.Now.Ticks & 0x7FFFFFFF);
        Generate();
    }

    [ContextMenu("Restore Original Terrain")]
    public void RestoreOriginal()
    {
        ClearGenerated();
        if (boundary) boundary.Clear();
        paths.Clear();
        pois.Clear();
        if (terrain && hasOriginalPos) { terrain.transform.position = originalTerrainPos; hasOriginalPos = false; }
        if (!terrain || !originalData) return;
        AssignData(originalData);
        terrain.Flush();
    }

    [ContextMenu("Clear Generated Objects")]
    public void ClearGenerated()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform c = transform.GetChild(i);
            if (c.name != ContainerName) continue;
            c.name = "_destroyed";            // щоб Destroy у play mode не збігався з новим контейнером
            DestroyObj(c.gameObject);
        }
    }

    Transform GetContainer()
    {
        Transform t = transform.Find(ContainerName);
        if (t) return t;
        t = new GameObject(ContainerName).transform;
        t.SetParent(transform, false);
        return t;
    }

    static void DestroyObj(UnityEngine.Object obj)
    {
        if (!obj) return;
        if (Application.isPlaying) Destroy(obj);
        else DestroyImmediate(obj);
    }

    GameObject Spawn(GameObject prefab, Transform parent)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying && PrefabUtility.GetPrefabAssetType(prefab) != PrefabAssetType.NotAPrefab)
            return (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
#endif
        return Instantiate(prefab, parent);
    }

    // ---------- Working copy ----------
    TerrainData GetWorkData()
    {
        TerrainData cur = terrain.terrainData;
        if (!originalData) originalData = cur ? cur : FallbackData();
        if (cur && cur != originalData) return cur;  // уже робоча копія (якщо її видалено — створимо нову)

#if UNITY_EDITOR
        string p = AssetDatabase.GetAssetPath(originalData);
        if (!string.IsNullOrEmpty(p) && p.EndsWith(".asset"))
        {
            string wp = p.Substring(0, p.Length - 6) + "_Work.asset";
            AssetDatabase.SaveAssets();
            AssetDatabase.DeleteAsset(wp);
            if (AssetDatabase.CopyAsset(p, wp))
            {
                var w = AssetDatabase.LoadAssetAtPath<TerrainData>(wp);
                if (w != null)
                {
                    AssignData(w);
                    return w;
                }
            }
        }
#endif
        var clone = Instantiate(originalData);
        AssignData(clone);
        return clone;
    }

    /// Terrain лишився без даних (ассет видалено): беремо TerrainData з тестової папки або створюємо новий.
    TerrainData FallbackData()
    {
#if UNITY_EDITOR
        const string dir = "Assets/ForestTest", file = dir + "/TerrainData.asset";
        var saved = AssetDatabase.LoadAssetAtPath<TerrainData>(file);
        if (saved)
        {
            Debug.LogWarning($"ForestGenerator: у Terrain не було даних — взято {file}");
            return saved;
        }
#endif
        var d = new TerrainData();
        d.heightmapResolution = 513;             // роздільність задається ДО розміру
        d.alphamapResolution = 512;
        d.size = new Vector3(400f, 80f, 400f);
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder("Assets", "ForestTest");
            AssetDatabase.CreateAsset(d, AssetDatabase.GenerateUniqueAssetPath(file));
            var ground = AssetDatabase.LoadAssetAtPath<TerrainLayer>(dir + "/Ground.terrainlayer");
            var path = AssetDatabase.LoadAssetAtPath<TerrainLayer>(dir + "/Path.terrainlayer");
            if (ground && path) d.terrainLayers = new[] { ground, path };
        }
#endif
        Debug.LogWarning("ForestGenerator: у Terrain не було даних — створено новий TerrainData.");
        return d;
    }

    void AssignData(TerrainData d)
    {
        terrain.terrainData = d;
        var tc = terrain.GetComponent<TerrainCollider>();
        if (tc) tc.terrainData = d;
    }

    // ---------- Cabin ----------
    /// Заглушка = порожній об'єкт або єдиний примітивний куб (на самому об'єкті чи вкладений у нього).
    public static bool IsPlaceholder(Transform t)
    {
        if (t.GetComponentsInChildren<SkinnedMeshRenderer>().Length > 0) return false;
        MeshFilter[] mf = t.GetComponentsInChildren<MeshFilter>();
        if (mf.Length == 0) return true;
        return mf.Length == 1 && mf[0].sharedMesh && mf[0].sharedMesh.name == "Cube";
    }

    /// Призначає справжню хату; куб-заглушку вимикає (не видаляє).
    public void SetCabin(Transform real)
    {
        Transform old = cabinTransform;
        cabinTransform = real;
        if (old && old != real && !real.IsChildOf(old) && IsPlaceholder(old)) HidePlaceholder(old);
    }

    public static void HidePlaceholder(Transform old)
    {
        MeshFilter[] mf = old.GetComponentsInChildren<MeshFilter>();
        bool nothingElse = old.childCount == 0 ||
            (old.childCount == 1 && mf.Length == 1 && mf[0].transform == old.GetChild(0) && old.GetChild(0).childCount == 0);
        if (nothingElse) old.gameObject.SetActive(false);
        else if (mf.Length == 1)      // під заглушкою є ще щось: ховаємо тільки сам куб
        {
            var mr = mf[0].GetComponent<MeshRenderer>();
            if (mr) mr.enabled = false;
            var col = mf[0].GetComponent<Collider>();
            if (col) col.enabled = false;
        }
    }

    /// Шукає на сцені справжню хату: у назві є "cabin"/"хата" і щонайменше 2 меші.
    Transform FindCabinInScene()
    {
        Transform best = null;
        int bestScore = 1;
        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            foreach (Transform t in root.GetComponentsInChildren<Transform>())
            {
                if (t.IsChildOf(transform) || transform.IsChildOf(t)) continue;
                string n = t.name.ToLowerInvariant();
                if (!n.Contains("cabin") && !n.Contains("хата")) continue;
                int score = t.GetComponentsInChildren<MeshRenderer>().Length;
                if (score > bestScore) { bestScore = score; best = t; }
            }
        return best;
    }

    /// Вимикає куб, який створював старий Create Test Scene (впізнаємо за точними розмірами).
    void HideBuilderCubes()
    {
        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>())
            {
                Transform t = mf.transform;
                if (!mf.sharedMesh || mf.sharedMesh.name != "Cube" || !t.parent || t.parent.name != "Cabin") continue;
                if (Vector3.Distance(t.localScale, new Vector3(6f, 3.5f, 5f)) > 0.01f) continue;
                if (Vector3.Distance(t.localPosition, new Vector3(0f, 1.75f, 0f)) > 0.01f) continue;
                t.gameObject.SetActive(false);
                Debug.Log("ForestGenerator: старий куб-заглушку вимкнено.");
            }
    }

    /// Запам'ятовує хату в cabinTransform (зберігається разом зі сценою). Власних кубів не створює.
    bool ResolveCabin()
    {
        // у поле перетягнули префаб із вікна Project, а не об'єкт зі сцени
        if (cabinTransform && !cabinTransform.gameObject.scene.IsValid())
        {
            cabinPrefab = cabinTransform.gameObject;
            cabinTransform = null;
        }
        if (cabinTransform && !IsPlaceholder(cabinTransform)) return true;

        Transform found = FindCabinInScene();
        if (!found && cabinPrefab)
        {
            Vector3 at = cabinTransform ? cabinTransform.position
                       : terrain.transform.position + new Vector3(terrain.terrainData.size.x * 0.5f, baseHeight, terrain.terrainData.size.z * 0.5f);
            GameObject go = Spawn(cabinPrefab, null);       // поза _GeneratedWorld, тому не видаляється
            go.transform.position = at;
            found = go.transform;
        }
        if (found)
        {
            SetCabin(found);
            Debug.Log($"ForestGenerator: хату запам'ятовано -> '{found.name}'. Збережіть сцену (Ctrl+S).");
            return true;
        }
        return false;       // навколо куба або порожнього об'єкта карту не будуємо
    }

    bool CabinBounds(out Bounds b)
    {
        b = new Bounds();
        bool any = false;
        if (!cabinTransform || IsPlaceholder(cabinTransform)) return false;
        foreach (Renderer r in cabinTransform.GetComponentsInChildren<Renderer>())
        {
            if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;   // без партиклів тощо
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        return any;
    }

    void CacheCabin()
    {
        if (!hasHouse)       // без хати: місце під неї — центр початкової карти
        {
            Vector3 basePos = hasOriginalPos ? originalTerrainPos : terrain.transform.position;
            cabinCenter = basePos + new Vector3(originalData.size.x * 0.5f, baseHeight, originalData.size.z * 0.5f);
            yardFlat = cabinFlatRadius;
            yardClear = cabinClearRadius;
            return;
        }
        cabinCenter = cabinTransform.position;
        float foot = 0f;
        if (CabinBounds(out Bounds b))
        {
            cabinCenter = new Vector3(b.center.x, cabinTransform.position.y, b.center.z);
            foot = Mathf.Min(30f, Mathf.Max(b.extents.x, b.extents.z));
        }
        yardFlat = Mathf.Max(cabinFlatRadius, foot + 3f);
        yardClear = Mathf.Max(cabinClearRadius, foot + 4f);
    }

    // ---------- Map size ----------
    /// Розмір завжди рахується від оригінального TerrainData, тому повторна генерація не «роздуває» карту.
    void ApplyMapSize(TerrainData td)
    {
        if (!hasOriginalPos) { originalTerrainPos = terrain.transform.position; hasOriginalPos = true; }
        Vector3 os = originalData.size;
        var ns = new Vector3(os.x * mapScale, os.y, os.z * mapScale);
        td.size = ns;
        terrain.transform.position = centerMapOnCabin
            ? new Vector3(cabinCenter.x - ns.x * 0.5f, originalTerrainPos.y, cabinCenter.z - ns.z * 0.5f)
            : originalTerrainPos - new Vector3((ns.x - os.x) * 0.5f, 0f, (ns.z - os.z) * 0.5f);
    }

    // ---------- Relief ----------
    /// Висота рельєфу без хати/POI/стежок, метри від origin терейну.
    float RawHeight(float lx, float lz, Vector3 size, Vector2 off)
    {
        float ws = Mathf.Max(1f, noiseScale) * 0.7f;
        float wx = lx + (Mathf.PerlinNoise((lx + off.x + 500f) / ws, (lz + off.y) / ws) - 0.5f) * 2f * warpStrength;
        float wz = lz + (Mathf.PerlinNoise((lx + off.x) / ws, (lz + off.y + 500f) / ws) - 0.5f) * 2f * warpStrength;
        float f = Mathf.Clamp01((Fbm(wx, wz, off) - 0.5f) * reliefContrast + 0.5f);
        float e = 1f - Mathf.Clamp01(EdgeDist(lx, lz, size) / Mathf.Max(1f, edgeWidth));
        float ridge = 1f - Mathf.Clamp01(Mathf.Abs(Fbm(lx * 0.6f + 300f, lz * 0.6f + 300f, off) - 0.5f) * 3f * reliefContrast);
        return heightShift + baseHeight + f * hillAmplitude + ridge * ridgeAmplitude + e * e * (3f - 2f * e) * edgeRise;
    }

    float Fbm(float lx, float lz, Vector2 off)
    {
        float amp = 1f, freq = 1f, sum = 0f, norm = 0f, sc = Mathf.Max(1f, noiseScale);
        for (int i = 0; i < octaves; i++)
        {
            sum += Mathf.PerlinNoise((lx + off.x) / sc * freq, (lz + off.y) / sc * freq) * amp;
            norm += amp; amp *= persistence; freq *= lacunarity;
        }
        return sum / norm;
    }

    /// Середня «природна» висота в точці + 8 точок по колу.
    float AvgRaw(float wx, float wz, float ring, Vector3 o, Vector3 size, Vector2 off)
    {
        float lx = wx - o.x, lz = wz - o.z;
        float sum = RawHeight(lx, lz, size, off);
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI * 0.25f;
            sum += RawHeight(lx + Mathf.Cos(a) * ring, lz + Mathf.Sin(a) * ring, size, off);
        }
        return sum / 9f;
    }

    /// Найнижча точка моделі хати (pivot може бути де завгодно).
    float CabinBaseY()
    {
        return CabinBounds(out Bounds b) ? b.min.y : cabinTransform.position.y;
    }

    float ResolveCabinGround(Vector3 o, Vector3 size, Vector2 off)
    {
        heightShift = 0f;
        Vector3 c = cabinCenter;
        if (!hasHouse) return Mathf.Clamp(AvgRaw(c.x, c.z, yardFlat * 0.8f, o, size, off), 0f, size.y);
        float baseY = CabinBaseY() + cabinGroundOffset;
        float avg = AvgRaw(c.x, c.z, yardFlat * 0.8f, o, size, off);
        float g;
        if (cabinHeightMode == CabinHeightMode.SnapCabinToTerrain)
        {
            g = avg;
            float dy = o.y + g - baseY;
            cabinTransform.position += new Vector3(0f, dy, 0f);
            cabinCenter.y += dy;
        }
        else if (cabinHeightMode == CabinHeightMode.KeepCabinHeight_ReliefFollows)
        {
            // весь терейн зсувається по Y під хату: рельєф не обрізається знизу/зверху
            g = avg;
            terrain.transform.position = new Vector3(o.x, baseY - avg, o.z);
        }
        else g = baseY - o.y;
        return Mathf.Clamp(g, 0f, size.y);
    }

    float[,] BuildHeights(int R, Vector3 o, Vector3 size, Vector2 off, float cabinGroundM)
    {
        Vector3 c = cabinCenter;
        bool clamped = false;
        var H = new float[R, R];
        for (int z = 0; z < R; z++)
        for (int x = 0; x < R; x++)
        {
            float lx = x / (float)(R - 1) * size.x, lz = z / (float)(R - 1) * size.z;
            float wx = o.x + lx, wz = o.z + lz;

            float h = RawHeight(lx, lz, size, off);
            h = Mathf.Lerp(h, cabinGroundM, 1f - S(yardFlat, yardFlat + cabinBlendRadius, Flat(wx, wz, c)));

            for (int i = 0; i < pois.Count; i++)
            {
                Poi p = pois[i];
                float d = Flat(wx, wz, p.pos);
                if (d >= p.radius) continue;
                switch (p.type)
                {
                    case PoiType.Clearing:
                        h = Mathf.Lerp(h, p.groundM, 1f - S(p.radius * 0.55f, p.radius, d));
                        break;
                    case PoiType.Pit:
                        h -= p.depth * (1f - S(0f, p.radius, d));
                        break;
                    case PoiType.Lake:
                        h = Mathf.Lerp(h, p.groundM, 1f - S(p.radius * 0.6f, p.radius, d));
                        h -= p.depth * (1f - S(0f, p.radius * 0.8f, d));
                        break;
                    case PoiType.Hill:
                        h = Mathf.Lerp(h + p.depth * (1f - S(0f, p.radius, d)), p.groundM + p.depth, 1f - S(p.radius * 0.2f, p.radius * 0.5f, d));
                        break;
                }
            }
            if (h > size.y) clamped = true;
            H[z, x] = Mathf.Clamp01(h / size.y);
        }
        if (clamped) notes.Append(" | height > terrain.size.y (clamped)");
        return H;
    }

    // ---------- Roads ----------
    // Дороги прокладаються пошуком найдешевшого шляху по сітці: шум дає звивистість,
    // штраф за нахил змушує обходити пагорби, POI/хата/край — перешкоди.
    const float Cell = 4f;

    class RoadGrid
    {
        public int nx, nz;
        public Vector3 o;
        public float[] height, noise, pathDist;
        public bool[] blocked;
        public int[] poiAt;                       // індекс POI, що займає клітинку, або -1

        public Vector2 Pos(int i) => new Vector2(o.x + (i % nx + 0.5f) * Cell, o.z + (i / nx + 0.5f) * Cell);
        public int Index(Vector2 w)
            => Mathf.Clamp((int)((w.y - o.z) / Cell), 0, nz - 1) * nx + Mathf.Clamp((int)((w.x - o.x) / Cell), 0, nx - 1);
        public bool Free(int i, int ignorePoi) => !blocked[i] && (poiAt[i] < 0 || poiAt[i] == ignorePoi);
    }

    float RoadEdge => edgeWidth + pathWidth + pathBlend;

    RoadGrid MakeGrid(System.Random rng, Vector3 o, Vector3 size, Vector2 off)
    {
        var g = new RoadGrid { o = o, nx = Mathf.CeilToInt(size.x / Cell), nz = Mathf.CeilToInt(size.z / Cell) };
        int n = g.nx * g.nz;
        g.height = new float[n]; g.noise = new float[n]; g.pathDist = new float[n];
        g.blocked = new bool[n]; g.poiAt = new int[n];
        var no = new Vector2(rng.Next(0, 10000), rng.Next(0, 10000));
        for (int i = 0; i < n; i++)
        {
            Vector2 w = g.Pos(i);
            float lx = w.x - o.x, lz = w.y - o.z;
            g.height[i] = RawHeight(lx, lz, size, off);
            g.noise[i] = Mathf.PerlinNoise((lx + no.x) / 28f, (lz + no.y) / 28f);
            g.pathDist[i] = float.MaxValue;
            g.blocked[i] = EdgeDist(lx, lz, size) < RoadEdge || Flat(w.x, w.y, cabinCenter) < yardClear + 3f;
            g.poiAt[i] = -1;
            for (int k = 0; k < pois.Count; k++)
            {
                float block = pois[k].type == PoiType.Hill ? pois[k].radius : ProtectRadius(pois[k]);   // пагорб обходимо цілком
                if (Flat(w.x, w.y, pois[k].pos) < block + pathWidth + roadMeander + 1f) g.poiAt[i] = k;
            }
        }
        return g;
    }

    void BuildRoads(System.Random rng, Vector3 o, Vector3 size, Vector2 off)
    {
        paths.Clear();
        float avail = Mathf.Min(size.x, size.z) * 0.5f - RoadEdge - 4f;
        float rMin = yardClear + 18f;
        if (avail < rMin) { notes.Append(" | no room for path"); return; }
        RoadGrid g = MakeGrid(rng, o, size, off);

        // 1. внутрішнє кільце
        float rIn = Mathf.Clamp(loopRadius * mapScale, rMin, Mathf.Max(rMin, avail * (outerRing ? 0.55f : 0.85f)));
        if (!AddRing(g, rng, rIn, Mathf.Clamp(loopControlPoints / 2, 5, 9), pathWidth)) { notes.Append(" | no room for path"); return; }

        // 2. стежка від ПЕРЕДУ хати до кільця
        Vector2 front = CabinFrontPoint();
        Vector3 f = CabinFront();
        Vector2 exit = new Vector2(cabinCenter.x, cabinCenter.z) + new Vector2(f.x, f.z) * (yardClear + 7f);
        List<int> cells = FindRoute(g, g.Index(exit), -1, -1);
        if (cells != null)
        {
            List<Vector2> ctrl = Thin(g, cells);
            ctrl[0] = exit;
            ctrl.Insert(0, front);
            AddRoad(g, ctrl, pathWidth, false, true);
        }
        else notes.Append(" | cabin path unreachable");

        // 3. зовнішнє кільце + перемички
        float rOut = avail * 0.8f;
        if (outerRing && rOut - rIn > 30f)
        {
            int outerIndex = paths.Count;
            if (AddRing(g, rng, rOut, 9, pathWidth * sideRoadWidth))
            {
                float a0 = (float)rng.NextDouble() * Mathf.PI * 2f;
                for (int k = 0; k < ringConnectors; k++)
                {
                    float a = a0 + k * Mathf.PI * 2f / ringConnectors;
                    float twist = (rng.NextDouble() < 0.5 ? -1f : 1f) * 0.45f;     // навскіс, а не по радіусу
                    Vector2 from = PointAtAngle(paths[outerIndex], a + twist), to = PointAtAngle(paths[0], a);
                    List<int> route = FindRoute(g, g.Index(from), g.Index(to), -1);
                    if (route == null) continue;
                    List<Vector2> ctrl = Thin(g, route);
                    ctrl[0] = from;
                    ctrl[ctrl.Count - 1] = to;
                    AddRoad(g, ctrl, pathWidth * sideRoadWidth, true, true);
                }
            }
        }

        // 4. відгалуження до POI
        for (int i = 0; i < pois.Count; i++)
        {
            Poi p = pois[i];
            bool link = p.type == PoiType.Clearing ? connectClearings : p.type == PoiType.Lake ? connectLakes : p.type == PoiType.Hill ? connectHills : connectPits;
            if (!link) continue;
            float inset = p.type == PoiType.Clearing ? p.radius * 0.4f : ProtectRadius(p) * 0.95f;   // озеро/яма: до берега/краю
            if (!AddBranchTo(g, new Vector2(p.pos.x, p.pos.z), inset, pathWidth * sideRoadWidth, i)) notes.Append($" | {p.type} unreachable");
        }

        // 5. власні локації
        if (pathTargets != null)
            foreach (Transform t in pathTargets)
                if (t && !AddBranchTo(g, new Vector2(t.position.x, t.position.z), pathTargetStopDistance, pathWidth * sideRoadWidth, -1))
                    notes.Append($" | {t.name} unreachable");

        // 6. тупикові стежки в ліс
        for (int k = 0; k < deadEndCount; k++) AddDeadEnd(g, rng);
    }

    bool AddRing(RoadGrid g, System.Random rng, float radius, int count, float width)
    {
        var way = new List<int>();
        float a0 = (float)rng.NextDouble() * Mathf.PI * 2f, step = Mathf.PI * 2f / count;
        for (int i = 0; i < count; i++)
        {
            float a = a0 + (i + ((float)rng.NextDouble() - 0.5f) * 0.6f) * step;
            float k = 1f + ((float)rng.NextDouble() * 2f - 1f) * ringIrregularity;
            for (int tries = 0; tries < 12; tries++)       // якщо точка в перешкоді — пробуємо ближче/далі
            {
                float rr = radius * k + (tries % 2 == 0 ? 1f : -1f) * (tries / 2) * 6f;
                int c = g.Index(new Vector2(cabinCenter.x + Mathf.Cos(a) * rr, cabinCenter.z + Mathf.Sin(a) * rr));
                if (g.Free(c, -1)) { way.Add(c); break; }
            }
        }
        if (way.Count < 3) return false;

        var all = new List<int>();
        var saved = (float[])g.pathDist.Clone();
        int from = way[0];
        for (int i = 1; i <= way.Count; i++)
        {
            int to = way[i % way.Count];
            List<int> seg = FindRoute(g, from, to, -1);
            if (seg == null) continue;
            foreach (int c in seg)
            {
                int seen = all.LastIndexOf(c);
                if (seen >= 0 && all.Count - seen <= 25)
                {
                    all.RemoveRange(seen + 1, all.Count - seen - 1);         // прибираємо петлі-«апендикси»
                    continue;
                }
                if (i == way.Count && seen >= 0 && seen <= 25)
                {
                    all.RemoveRange(0, seen);                                // кільце замкнулось трохи раніше
                    break;
                }
                all.Add(c);
                Stamp(g, g.Pos(c));                                          // наступні відрізки не йдуть тим самим слідом
            }
            from = to;
        }
        g.pathDist = saved;
        if (all.Count < 12) return false;

        var ctrl = new List<Vector2>();
        for (int i = 0; i < all.Count - 1; i += 3) ctrl.Add(g.Pos(all[i]));
        for (int it = 0; it < 2; it++)                   // згладжуємо гострі «шипи» на поворотних точках
        {
            var src = ctrl.ToArray();
            int m = src.Length;
            for (int i = 0; i < m; i++) ctrl[i] = (src[(i - 1 + m) % m] + src[i] * 2f + src[(i + 1) % m]) * 0.25f;
        }
        Polyline pl = Smooth(ctrl, true, width);
        Register(g, pl);
        return true;
    }

    /// Стежка від точки (POI / ціль) до найближчої існуючої дороги.
    bool AddBranchTo(RoadGrid g, Vector2 target, float inset, float width, int poiIndex)
    {
        List<int> cells = FindRoute(g, g.Index(target), -1, poiIndex);
        if (cells == null) return false;
        List<Vector2> ctrl = Thin(g, cells);
        Vector2 join = ctrl[ctrl.Count - 1];
        bool hill = poiIndex >= 0 && pois[poiIndex].type == PoiType.Hill;
        float outer = hill ? pois[poiIndex].radius * 1.05f : inset + 4f;
        while (ctrl.Count > 1 && Vector2.Distance(ctrl[0], target) < outer) ctrl.RemoveAt(0);
        Vector2 dir = (ctrl[0] - target).normalized;
        if (hill) AddSpiral(ctrl, target, outer, inset);
        else if (Vector2.Distance(join, target) > inset) ctrl.Insert(0, target + dir * inset);
        if (ctrl.Count < 2) return true;          // дорога вже проходить поруч
        AddRoad(g, ctrl, width, false, true);
        return true;
    }

    /// Серпантин на пагорб: стежка обвиває схил, тому підйом пологий.
    static void AddSpiral(List<Vector2> ctrl, Vector2 center, float from, float to)
    {
        Vector2 d = ctrl[0] - center;
        float a = Mathf.Atan2(d.y, d.x);
        float start = Mathf.Min(from, d.magnitude);
        const int steps = 18;
        const float turns = 1.5f;
        for (int i = 1; i <= steps; i++)
        {
            float t = i / (float)steps;
            float ang = a + t * turns * Mathf.PI * 2f;
            float r = Mathf.Lerp(start, to, t);
            ctrl.Insert(0, center + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r);
        }
    }

    void AddDeadEnd(RoadGrid g, System.Random rng)
    {
        if (paths.Count == 0) return;
        for (int attempt = 0; attempt < 40; attempt++)
        {
            List<Vector3> src = paths[rng.Next(paths.Count)].pts;
            if (src.Count == 0) continue;
            Vector3 s = src[rng.Next(src.Count)];
            float a = (float)rng.NextDouble() * Mathf.PI * 2f;
            float len = Mathf.Lerp(deadEndLength.x, deadEndLength.y, (float)rng.NextDouble());
            int c = g.Index(new Vector2(s.x + Mathf.Cos(a) * len, s.z + Mathf.Sin(a) * len));
            if (!g.Free(c, -1) || g.pathDist[c] < Mathf.Max(trailSeparation, len * 0.5f)) continue;
            List<int> cells = FindRoute(g, c, -1, -1);
            if (cells == null) continue;
            float real = (cells.Count - 1) * Cell;
            if (real < deadEndLength.x * 0.6f || real > deadEndLength.y * 1.8f) continue;
            AddRoad(g, Thin(g, cells), pathWidth * trailWidth, false, true);
            return;
        }
    }

    /// Dijkstra. goal >= 0: до конкретної клітинки; goal < 0: до першої існуючої дороги.
    List<int> FindRoute(RoadGrid g, int start, int goal, int ignorePoi)
    {
        int n = g.nx * g.nz;
        var cost = new float[n];
        var prev = new int[n];
        for (int i = 0; i < n; i++) { cost[i] = float.MaxValue; prev[i] = -1; }
        var heap = new List<KeyValuePair<float, int>>();
        cost[start] = 0f;
        Push(heap, 0f, start);
        float sep = Mathf.Max(Cell * 2f, trailSeparation);

        while (heap.Count > 0)
        {
            KeyValuePair<float, int> top = Pop(heap);
            int c = top.Value;
            if (top.Key > cost[c]) continue;
            if (goal >= 0 ? c == goal : g.pathDist[c] <= Cell * 0.75f)
            {
                var res = new List<int>();
                for (int i = c; i >= 0; i = prev[i]) res.Add(i);
                res.Reverse();
                return res;
            }
            int cx = c % g.nx, cz = c / g.nx;
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int x = cx + dx, z = cz + dz;
                if ((dx == 0 && dz == 0) || x < 0 || z < 0 || x >= g.nx || z >= g.nz) continue;
                int j = z * g.nx + x;
                if (j != goal && !g.Free(j, ignorePoi)) continue;
                float len = (dx != 0 && dz != 0) ? Cell * 1.41421f : Cell;
                float slope = Mathf.Abs(g.height[j] - g.height[c]) / len / 0.25f;       // 1.0 ≈ 14°
                float w = 1f + roadWinding * 5f * S(0.35f, 0.65f, g.noise[j]) + roadSlopeAvoidance * slope * slope;
                float pd = g.pathDist[j];
                if (pd < sep) w += 3f * (1f - pd / sep);        // не тулитись паралельно до інших доріг
                float nc = cost[c] + len * w;
                if (nc >= cost[j]) continue;
                cost[j] = nc;
                prev[j] = c;
                Push(heap, nc, j);
            }
        }
        return null;
    }

    static void Push(List<KeyValuePair<float, int>> h, float key, int val)
    {
        h.Add(new KeyValuePair<float, int>(key, val));
        int i = h.Count - 1;
        while (i > 0)
        {
            int p = (i - 1) / 2;
            if (h[p].Key <= h[i].Key) break;
            var t = h[p]; h[p] = h[i]; h[i] = t; i = p;
        }
    }

    static KeyValuePair<float, int> Pop(List<KeyValuePair<float, int>> h)
    {
        var res = h[0];
        h[0] = h[h.Count - 1];
        h.RemoveAt(h.Count - 1);
        int i = 0;
        while (true)
        {
            int l = i * 2 + 1, r = l + 1, m = i;
            if (l < h.Count && h[l].Key < h[m].Key) m = l;
            if (r < h.Count && h[r].Key < h[m].Key) m = r;
            if (m == i) return res;
            var t = h[m]; h[m] = h[i]; h[i] = t; i = m;
        }
    }

    /// Кожна третя клітинка + кінці -> контрольні точки сплайна.
    static List<Vector2> Thin(RoadGrid g, List<int> cells)
    {
        var res = new List<Vector2>();
        for (int i = 0; i < cells.Count - 2; i += 3) res.Add(g.Pos(cells[i]));
        if (res.Count == 0) res.Add(g.Pos(cells[0]));
        res.Add(g.Pos(cells[cells.Count - 1]));
        return res;
    }

    void AddRoad(RoadGrid g, List<Vector2> ctrl, float width, bool joinStart, bool joinEnd)
    {
        // приєднані кінці притягуємо точно до існуючої дороги
        if (joinStart && TryNearestPathPoint(ctrl[0], out Vector2 a)) ctrl[0] = a;
        if (joinEnd && TryNearestPathPoint(ctrl[ctrl.Count - 1], out Vector2 b)) ctrl[ctrl.Count - 1] = b;
        Polyline pl = Smooth(ctrl, false, width);
        pl.joinStart = joinStart;
        pl.joinEnd = joinEnd;
        Register(g, pl);
    }

    /// Catmull-Rom + дрібні вигини (затухають біля кінців).
    Polyline Smooth(List<Vector2> cp, bool closed, float width)
    {
        int n = cp.Count;
        var raw = new List<Vector2>();
        int segs = closed ? n : n - 1;
        for (int i = 0; i < segs; i++)
        {
            Vector2 p0 = cp[closed ? (i - 1 + n) % n : Mathf.Max(0, i - 1)], p1 = cp[i];
            Vector2 p2 = cp[(i + 1) % n], p3 = cp[closed ? (i + 2) % n : Mathf.Min(n - 1, i + 2)];
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(p1, p2) / pathSampleStep));
            for (int s = 0; s < steps; s++) raw.Add(CatmullRom(p0, p1, p2, p3, s / (float)steps));
        }
        if (!closed) raw.Add(cp[n - 1]);

        var pl = new Polyline { closed = closed, width = Mathf.Max(1.5f, width) };
        int m = raw.Count;
        var along = new float[m];
        for (int i = 1; i < m; i++) along[i] = along[i - 1] + Vector2.Distance(raw[i - 1], raw[i]);
        for (int i = 0; i < m; i++)
        {
            Vector2 d = raw[Mathf.Min(m - 1, i + 1)] - raw[Mathf.Max(0, i - 1)];
            Vector2 side = new Vector2(-d.y, d.x).normalized;
            float taper = Mathf.Min(S(0f, 10f, along[i]), S(0f, 10f, along[m - 1] - along[i]));
            float wave = (Mathf.PerlinNoise(along[i] / 11f + cp[0].x * 0.37f, cp[0].y * 0.53f) - 0.5f) * 2f * roadMeander;
            Vector2 q = raw[i] + side * (wave * taper);
            pl.pts.Add(new Vector3(q.x, 0f, q.y));
        }
        return pl;
    }

    void Register(RoadGrid g, Polyline pl)
    {
        paths.Add(pl);
        for (int i = 0; i < pl.pts.Count; i += 2) Stamp(g, new Vector2(pl.pts[i].x, pl.pts[i].z));
    }

    void Stamp(RoadGrid g, Vector2 w)
    {
        int reach = Mathf.CeilToInt(Mathf.Max(40f, trailSeparation) / Cell);
        int c = g.Index(w), cx = c % g.nx, cz = c / g.nx;
        for (int z = Mathf.Max(0, cz - reach); z <= Mathf.Min(g.nz - 1, cz + reach); z++)
        for (int x = Mathf.Max(0, cx - reach); x <= Mathf.Min(g.nx - 1, cx + reach); x++)
        {
            int j = z * g.nx + x;
            float d = Vector2.Distance(g.Pos(j), w);
            if (d < g.pathDist[j]) g.pathDist[j] = d;
        }
    }

    /// Точка кільця, найближча за кутом (відносно хати).
    Vector2 PointAtAngle(Polyline pl, float angle)
    {
        var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        Vector2 best = Vector2.zero;
        float bd = -2f;
        foreach (Vector3 p in pl.pts)
        {
            float d = Vector2.Dot(new Vector2(p.x - cabinCenter.x, p.z - cabinCenter.z).normalized, dir);
            if (d > bd) { bd = d; best = new Vector2(p.x, p.z); }
        }
        return best;
    }

    static Vector2 CatmullRom(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
    {
        float t2 = t * t, t3 = t2 * t;
        return 0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
    }

    /// Дороги накладаються по черзі: кожна наступна бачить уже вирівняні попередні, тому стики без сходинок.
    void ApplyPathToHeights(float[,] H, int R, Vector3 o, Vector3 size)
    {
        var dist = new float[R, R];
        var hMap = new float[R, R];
        for (int z = 0; z < R; z++)
        for (int x = 0; x < R; x++) dist[z, x] = float.MaxValue;
        var touched = new List<int>();
        float sx = size.x / (R - 1), sz = size.z / (R - 1);

        foreach (Polyline pl in paths)
        {
            SetPathY(pl, H, R, o, size);
            float hw = WidthOf(pl) * 0.5f, radius = hw + pathBlend;
            touched.Clear();
            foreach (Vector3 p in pl.pts)
            {
                float lx = p.x - o.x, lz = p.z - o.z;
                int x0 = Mathf.Max(0, Mathf.FloorToInt((lx - radius) / sx)), x1 = Mathf.Min(R - 1, Mathf.CeilToInt((lx + radius) / sx));
                int z0 = Mathf.Max(0, Mathf.FloorToInt((lz - radius) / sz)), z1 = Mathf.Min(R - 1, Mathf.CeilToInt((lz + radius) / sz));
                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x * sx - lx, dz = z * sz - lz;
                    float d = Mathf.Sqrt(dx * dx + dz * dz);
                    if (d >= dist[z, x]) continue;
                    if (dist[z, x] == float.MaxValue) touched.Add(z * R + x);
                    dist[z, x] = d;
                    hMap[z, x] = (p.y - o.y) / size.y;
                }
            }
            foreach (int i in touched)
            {
                int z = i / R, x = i % R;
                float w = 1f - S(hw, radius, dist[z, x]);
                if (w > 0f) H[z, x] = Mathf.Lerp(H[z, x], hMap[z, x], w);
                dist[z, x] = float.MaxValue;
            }
        }
    }

    void SetPathY(Polyline pl, float[,] H, int R, Vector3 o, Vector3 size)
    {
        List<Vector3> pts = pl.pts;
        int n = pts.Count;
        if (n == 0) return;
        var hs = new float[n];
        for (int i = 0; i < n; i++) hs[i] = SampleH(H, R, pts[i].x - o.x, pts[i].z - o.z, size);
        int k = Mathf.Max(1, Mathf.RoundToInt(pathSmoothLength / Mathf.Max(0.1f, pathSampleStep)));
        var sm = new float[n];
        for (int i = 0; i < n; i++)
        {
            float sum = 0f;
            for (int j = -k; j <= k; j++)
            {
                int idx = pl.closed ? ((i + j) % n + n) % n : Mathf.Clamp(i + j, 0, n - 1);
                sum += hs[idx];
            }
            sm[i] = sum / (2 * k + 1);
        }
        // приєднаний кінець плавно підводиться до висоти дороги, з якою стикується
        float d0 = pl.joinStart ? hs[0] - sm[0] : 0f, d1 = pl.joinEnd ? hs[n - 1] - sm[n - 1] : 0f;
        for (int i = 0; i < n; i++)
        {
            float h = sm[i] + d0 * (1f - S(0f, k, i)) + d1 * (1f - S(0f, k, n - 1 - i));
            pts[i] = new Vector3(pts[i].x, o.y + h * size.y, pts[i].z);
        }
    }

    static float SampleH(float[,] H, int R, float lx, float lz, Vector3 size)
    {
        float fx = Mathf.Clamp(lx / size.x * (R - 1), 0f, R - 1.001f);
        float fz = Mathf.Clamp(lz / size.z * (R - 1), 0f, R - 1.001f);
        int x0 = (int)fx, z0 = (int)fz;
        float tx = fx - x0, tz = fz - z0;
        float a = Mathf.Lerp(H[z0, x0], H[z0, x0 + 1], tx);
        float b = Mathf.Lerp(H[z0 + 1, x0], H[z0 + 1, x0 + 1], tx);
        return Mathf.Lerp(a, b, tz);
    }

    /// Поле відстаней до КРАЮ стежок (від'ємне = на стежці), лише в межах reach від краю.
    void Rasterize(int res, Vector3 o, Vector3 size, float reach, float[,] edge)
    {
        for (int z = 0; z < res; z++)
        for (int x = 0; x < res; x++) edge[z, x] = float.MaxValue;

        float sx = size.x / res, sz = size.z / res;
        foreach (Polyline pl in paths)
        {
            float hw = WidthOf(pl) * 0.5f, radius = hw + reach;
            foreach (Vector3 p in pl.pts)
            {
                float lx = p.x - o.x, lz = p.z - o.z;
                int x0 = Mathf.Max(0, Mathf.FloorToInt((lx - radius) / sx - 0.5f));
                int x1 = Mathf.Min(res - 1, Mathf.CeilToInt((lx + radius) / sx - 0.5f));
                int z0 = Mathf.Max(0, Mathf.FloorToInt((lz - radius) / sz - 0.5f));
                int z1 = Mathf.Min(res - 1, Mathf.CeilToInt((lz + radius) / sz - 0.5f));
                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = (x + 0.5f) * sx - lx, dz = (z + 0.5f) * sz - lz;
                    float d = Mathf.Sqrt(dx * dx + dz * dz) - hw;
                    if (d < edge[z, x]) edge[z, x] = d;
                }
            }
        }
    }

    // ---------- POI ----------
    void BuildPois(System.Random rng, Vector3 o, Vector3 size, Vector2 off)
    {
        pois.Clear();
        for (int i = 0; i < clearingCount; i++) TryAddPoi(PoiType.Clearing, rng, o, size, off);
        for (int i = 0; i < lakeCount; i++) TryAddPoi(PoiType.Lake, rng, o, size, off);
        for (int i = 0; i < hillCount; i++) TryAddPoi(PoiType.Hill, rng, o, size, off);
        for (int i = 0; i < pitCount; i++) TryAddPoi(PoiType.Pit, rng, o, size, off);
    }

    void TryAddPoi(PoiType type, System.Random rng, Vector3 o, Vector3 size, Vector2 off)
    {
        Vector2 rr = type == PoiType.Clearing ? clearingRadius : type == PoiType.Lake ? lakeRadius : type == PoiType.Hill ? hillRadius : pitRadius;
        Vector3 c = cabinCenter;
        for (int attempt = 0; attempt < 120; attempt++)
        {
            float r = Mathf.Lerp(rr.x, rr.y, (float)rng.NextDouble());
            float m = edgeWidth + r + poiMargin;
            if (size.x < 2f * m || size.z < 2f * m) break;
            float lx = Mathf.Lerp(m, size.x - m, (float)rng.NextDouble());
            float lz = Mathf.Lerp(m, size.z - m, (float)rng.NextDouble());
            var w = new Vector3(o.x + lx, 0f, o.z + lz);

            if (Flat(w.x, w.z, c) < yardClear + Mathf.Max(cabinForestRadius, cabinBlendRadius + poiMargin) + r) continue;   // біля хати — тільки ліс
            bool free = true;
            for (int i = 0; i < pois.Count && free; i++)
                free = Flat(w.x, w.z, pois[i].pos) >= r + pois[i].radius + poiMargin + 14f;   // місце для доріг між ними
            if (!free) continue;

            float ground = AvgRaw(w.x, w.z, r * 0.4f, o, size, off);
            var poi = new Poi { type = type, pos = new Vector3(w.x, o.y + ground, w.z), radius = r, groundM = ground };
            if (type == PoiType.Pit)
                poi.depth = Mathf.Clamp(pitDepth, 0f, Mathf.Max(0f, ground - 0.5f));
            if (type == PoiType.Hill)
            {
                poi.depth = hillHeight;
                poi.pos.y = o.y + ground + hillHeight;      // вершина
            }
            if (type == PoiType.Lake)
            {
                float fill = Mathf.Clamp(lakeWaterFill, 0.2f, 0.9f);
                poi.depth = Mathf.Clamp(lakeDepth, 0.5f, Mathf.Max(0.5f, ground - 0.5f));
                float y = 1f - fill;                                   // S(t) = y -> t (обернений smoothstep)
                poi.waterRadius = r * 0.8f * (0.5f - Mathf.Sin(Mathf.Asin(1f - 2f * y) / 3f));
                poi.pos.y = o.y + ground - poi.depth * fill;
            }
            pois.Add(poi);
            return;
        }
        notes.Append($" | no room for {type}");
    }

    bool TryNearestPathPoint(Vector2 from, out Vector2 to)
    {
        to = from;
        float best = float.MaxValue;
        foreach (Polyline pl in paths)
            foreach (Vector3 p in pl.pts)
            {
                float d = (new Vector2(p.x, p.z) - from).sqrMagnitude;
                if (d < best) { best = d; to = new Vector2(p.x, p.z); }
            }
        return best != float.MaxValue;
    }

    Vector3 CabinFront()
    {
        Vector3 f = Quaternion.Euler(0f, cabinFrontYawOffset, 0f) * (hasHouse && cabinTransform ? cabinTransform.forward : Vector3.forward);
        f.y = 0f;
        return f.sqrMagnitude < 1e-4f ? Vector3.forward : f.normalized;
    }

    /// Точка перед фасадом хати: центр моделі + напрямок «переду» на половину габариту + відступ.
    Vector2 CabinFrontPoint()
    {
        Vector3 f = CabinFront();
        Vector3 center = cabinCenter;
        float ext = 4f;
        if (hasHouse && CabinBounds(out Bounds b))
        {
            center = b.center;
            ext = Mathf.Abs(f.x) * b.extents.x + Mathf.Abs(f.z) * b.extents.z;
        }
        return new Vector2(center.x + f.x * (ext + pathStartPadding), center.z + f.z * (ext + pathStartPadding));
    }

    void SpawnPoiObjects(System.Random rng, Transform root)
    {
        foreach (Poi p in pois)
        {
            if (p.type == PoiType.Clearing)
            {
                if (abandonedCabinPrefabs == null) continue;
                var list = abandonedCabinPrefabs.FindAll(x => x != null);
                if (list.Count == 0) continue;
                GameObject go = Spawn(list[rng.Next(list.Count)], root);
                go.transform.SetPositionAndRotation(p.pos, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f));
            }
            else if (p.type == PoiType.Lake) SpawnWater(p, root);
            else if (p.type == PoiType.Hill)
            {
                if (hillPrefabs == null) continue;
                var hl = hillPrefabs.FindAll(x => x != null);
                if (hl.Count == 0) continue;
                GameObject hg = Spawn(hl[rng.Next(hl.Count)], root);
                hg.transform.SetPositionAndRotation(p.pos, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f));
            }
        }
    }

    void SpawnWater(Poi p, Transform root)
    {
        float d = p.waterRadius * 2f * 1.08f;       // трохи більше: край ховається під берегом
        GameObject go;
        if (waterPrefab)
        {
            go = Spawn(waterPrefab, root);
            float k = d / Mathf.Max(0.01f, waterPrefabUnitSize);
            go.transform.localScale = Vector3.Scale(go.transform.localScale, new Vector3(k, 1f, k));
        }
        else
        {
            go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.transform.SetParent(root, false);
            DestroyObj(go.GetComponent<Collider>());
            go.transform.localScale = new Vector3(d, 0.02f, d);
            if (waterMaterial) go.GetComponent<Renderer>().sharedMaterial = waterMaterial;
        }
        go.name = "Water";
        go.transform.position = p.pos;
    }

    // ---------- Prefab props ----------
    int SpawnPrefabs(TerrainData td, System.Random rng, Vector3 o, Vector3 size, Transform root)
    {
        var placed = new List<Vector3>();    // x = worldX, y = worldZ, z = spacing
        int total = 0;
        if (prefabSpawns == null) return 0;

        foreach (PrefabSpawn s in prefabSpawns)
        {
            if (s == null || !s.prefab) continue;
            int groups = 0;
            for (int attempt = 0; attempt < s.count * 30 && groups < s.count; attempt++)
            {
                float m = Mathf.Max(1f, s.edgeMargin);
                var a = new Vector2(Mathf.Lerp(m, size.x - m, (float)rng.NextDouble()), Mathf.Lerp(m, size.z - m, (float)rng.NextDouble()));
                if (!TryPlaceProp(td, rng, s, o, size, root, a, s.minSpacing, true, placed)) continue;
                groups++;
                total++;

                int lo = Mathf.Max(1, s.clusterSize.x), hi = Mathf.Max(lo, s.clusterSize.y);
                int members = rng.Next(lo, hi + 1) - 1;
                for (int k = 0, tries = 0; k < members && tries < members * 10; tries++)
                {
                    float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
                    float rr = Mathf.Sqrt((float)rng.NextDouble()) * s.clusterRadius;
                    Vector2 q = a + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * rr;
                    if (TryPlaceProp(td, rng, s, o, size, root, q, s.memberSpacing, false, placed)) { k++; total++; }
                }
            }
        }
        return total;
    }

    bool TryPlaceProp(TerrainData td, System.Random rng, PrefabSpawn s, Vector3 o, Vector3 size, Transform root,
                      Vector2 l, float spacing, bool anchor, List<Vector3> placed)
    {
        float yaw = (float)rng.NextDouble() * 360f, sc = (float)rng.NextDouble();
        float m = Mathf.Max(1f, s.edgeMargin);
        if (l.x < m || l.y < m || l.x > size.x - m || l.y > size.z - m) return false;

        var w = new Vector3(o.x + l.x, 0f, o.z + l.y);
        if (Flat(w.x, w.z, cabinCenter) < yardClear + s.cabinClearance) return false;
        if (PathEdgeDistance(w) < s.pathClearance) return false;
        if (InsidePoi(w, 0f)) return false;

        float u = l.x / size.x, v = l.y / size.z;
        if (td.GetSteepness(u, v) > s.maxSlope) return false;

        for (int i = 0; i < placed.Count; i++)
        {
            float dx = placed[i].x - w.x, dz = placed[i].y - w.z;
            float md = anchor ? Mathf.Max(placed[i].z, spacing) : spacing;   // між групами — minSpacing, всередині групи — memberSpacing
            if (dx * dx + dz * dz < md * md) return false;
        }

        w.y = o.y + td.GetInterpolatedHeight(u, v) + s.yOffset;
        Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
        if (s.alignToNormal) rot = Quaternion.FromToRotation(Vector3.up, td.GetInterpolatedNormal(u, v)) * rot;

        GameObject go = Spawn(s.prefab, root);
        go.transform.SetPositionAndRotation(w, rot);
        go.transform.localScale *= Mathf.Lerp(s.scaleRange.x, s.scaleRange.y, sc);
        placed.Add(new Vector3(w.x, w.z, spacing));
        return true;
    }

    // ---------- Prototypes ----------
    static bool IsGrass(GameObject g)
    {
        if (!g) return false;
        string n = g.name.ToLowerInvariant();
        return n.Contains("grass") || n.Contains("трав");
    }

    readonly HashSet<GameObject> grassMeshes = new HashSet<GameObject>();
    int grassAsTrees;                       // скільки префабів трави лежало серед дерев

    void ApplyPrototypes(TerrainData td)
    {
        if (terrainLayers != null && terrainLayers.Length > 0)
        {
            var ls = new List<TerrainLayer>();
            foreach (TerrainLayer l in terrainLayers) if (l) ls.Add(l);
            if (ls.Count > 0) td.terrainLayers = ls.ToArray();
        }

        // сортуємо префаби: трава -> шар деталей, решта — як і раніше
        var grass = new List<GameObject>();
        var trees = new List<GameObject>();
        var other = new List<GameObject>();
        grassAsTrees = 0;
        if (grassPrefabs != null)
            foreach (GameObject g in grassPrefabs) if (g && !grass.Contains(g)) grass.Add(g);

        bool ownTrees = false;
        if (treePrefabs != null)
            foreach (GameObject g in treePrefabs)
            {
                if (!g) continue;
                ownTrees = true;
                if (!IsGrass(g) && !grass.Contains(g)) { trees.Add(g); continue; }
                grassAsTrees++;
                if (!grass.Contains(g)) grass.Add(g);
            }
        if (!ownTrees)
            foreach (TreePrototype t in td.treePrototypes)
                if (t != null && IsGrass(t.prefab))
                {
                    grassAsTrees++;
                    if (!grass.Contains(t.prefab)) grass.Add(t.prefab);
                }

        if (detailPrefabs != null)
            foreach (GameObject g in detailPrefabs)
            {
                if (!g) continue;
                if (IsGrass(g)) { if (!grass.Contains(g)) grass.Add(g); }
                else if (!grass.Contains(g)) other.Add(g);
            }

        // прототипи дерев міняємо тільки коли список змінився (інакше Unity щоразу повторює попередження)
        if (ownTrees && !SameTrees(td.treePrototypes, trees))
        {
            td.SetTreeInstances(new TreeInstance[0], false);
            var tp = new TreePrototype[trees.Count];
            for (int i = 0; i < tp.Length; i++) tp[i] = new TreePrototype { prefab = trees[i] };
            td.treePrototypes = tp;
        }

        // у Coverage Mode (типовий для Unity 6) ті самі числа дають майже порожню траву
        td.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);
        int res = Mathf.Max(16, detailResolution / 16 * 16);
        if (td.detailResolution != res) td.SetDetailResolution(res, 16);

        grassMeshes.Clear();
        var dp = new List<DetailPrototype>();
        foreach (GameObject g in grass) AddDetail(dp, g, true);
        foreach (GameObject g in other) AddDetail(dp, g, false);
        if (dp.Count > 0) td.detailPrototypes = dp.ToArray();

        terrain.drawTreesAndFoliage = true;
        terrain.detailObjectDensity = 1f;
        ApplyDistances();
    }

    void ApplyDistances()
    {
        if (!terrain) return;
        terrain.detailObjectDistance = grassDistance;
        terrain.treeDistance = treeDrawDistance;
    }

    void OnValidate() => ApplyDistances();      // повзунки дальності діють одразу, без Generate

    static long Triangles(Mesh m)
    {
        if (!m) return 0;
        long n = 0;
        for (int i = 0; i < m.subMeshCount; i++) n += m.GetIndexCount(i) / 3;
        return n;
    }

    static bool SameTrees(TreePrototype[] have, List<GameObject> want)
    {
        if (have.Length != want.Count) return false;
        for (int i = 0; i < have.Length; i++)
            if (have[i] == null || have[i].prefab != want[i]) return false;
        return true;
    }

    void AddDetail(List<DetailPrototype> list, GameObject prefab, bool isGrass)
    {
        // деталі потрібен меш на самому об'єкті; у префабів з LODGroup беремо перший дочірній
        GameObject mesh = prefab;
        var lodGroup = prefab.GetComponent<LODGroup>();
        if (lodGroup)
        {
            LOD[] lods = lodGroup.GetLODs();
            int wanted = isGrass && grassLowerLod ? Mathf.Min(1, lods.Length - 1) : 0;
            bool picked = false;
            for (int i = wanted; i >= 0 && !picked; i--)
                foreach (Renderer r in lods[i].renderers)
                    if (r && r.GetComponent<MeshFilter>()) { mesh = r.gameObject; picked = true; break; }
        }
        if (!mesh.GetComponent<MeshFilter>())
        {
            MeshFilter child = prefab.GetComponentInChildren<MeshFilter>();
            if (child) mesh = child.gameObject;
        }
        var mr = mesh.GetComponent<MeshRenderer>();
        Material mat = mr ? mr.sharedMaterial : null;
        if (mat && !mat.enableInstancing)
        {
            mat.enableInstancing = true;
#if UNITY_EDITOR
            EditorUtility.SetDirty(mat);
#endif
            Debug.Log($"ForestGenerator: увімкнено GPU Instancing у матеріалі '{mat.name}' (потрібно для трави).");
        }

        var d = new DetailPrototype
        {
            prototype = mesh,
            usePrototypeMesh = true,
            renderMode = DetailRenderMode.VertexLit,
            useInstancing = true,
            minWidth = detailMinSize, maxWidth = detailMaxSize,
            minHeight = detailMinSize, maxHeight = detailMaxSize,
            noiseSpread = 0.3f,
            healthyColor = Color.white,
            dryColor = Color.white
        };
        if (!d.Validate(out string error))
        {
            d.useInstancing = false;
            if (!d.Validate(out error))
            {
                Debug.LogWarning($"ForestGenerator: '{prefab.name}' не підходить як трава/деталь: {error}", prefab);
                return;
            }
        }
        list.Add(d);
        if (isGrass) grassMeshes.Add(mesh);
    }

    /// Додаткова «земля»: двір хати, галявини, береги озер, дно ям. Край рваний через Perlin.
    float DirtWeight(float wx, float wz, Vector3 c)
    {
        float n = Mathf.PerlinNoise((wx + 1000f) * 0.15f, (wz + 1000f) * 0.15f) - 0.5f;
        float w = 0f;
        if (dirtYard)
            w = Mathf.Max(w, 1f - S(yardFlat * 0.6f, yardFlat * 1.5f, Flat(wx, wz, c) + n * yardFlat * 0.8f));
        if (dirtPoiBanks)
            for (int i = 0; i < pois.Count; i++)
            {
                Poi p = pois[i];
                float d = Flat(wx, wz, p.pos) + n * p.radius * 0.4f;
                switch (p.type)
                {
                    case PoiType.Clearing: w = Mathf.Max(w, 1f - S(p.radius * 0.4f, p.radius * 0.9f, d)); break;
                    case PoiType.Lake: w = Mathf.Max(w, 1f - S(p.waterRadius, p.waterRadius + p.radius * 0.35f, d)); break;
                    case PoiType.Pit: w = Mathf.Max(w, 1f - S(p.radius * 0.1f, p.radius * 0.7f, d)); break;
                }
            }
        return w;
    }

    // ---------- Textures ----------
    void PaintTextures(TerrainData td, Vector3 o, Vector3 size)
    {
        int A = td.alphamapResolution, L = td.alphamapLayers;
        if (L <= Mathf.Max(groundLayer, pathLayer))
        {
            notes.Append(" | textures skipped (need 2+ TerrainLayers)");
            return;
        }
        var dist = new float[A, A];
        Rasterize(A, o, size, 2.5f, dist);
        Vector3 cab = cabinCenter;
        bool useRock = rockLayer >= 0 && rockLayer < L && rockLayer != groundLayer && rockLayer != pathLayer;
        bool usePatch = patchLayer >= 0 && patchLayer < L && patchLayer != groundLayer && patchLayer != pathLayer && patchLayer != rockLayer;
        var map = new float[A, A, L];
        for (int z = 0; z < A; z++)
        for (int x = 0; x < A; x++)
        {
            float wx = o.x + (x + 0.5f) / A * size.x, wz = o.z + (z + 0.5f) / A * size.z;
            float ragged = (Mathf.PerlinNoise(wx * 0.45f + 500f, wz * 0.45f + 500f) - 0.5f) * 1.4f;   // нерівний край
            float pw = 1f - S(-0.5f, 1.1f, dist[z, x] + ragged);
            pw = Mathf.Max(pw, DirtWeight(wx, wz, cab));
            float rem = 1f - pw, rock = 0f, patch = 0f;
            if (useRock) rock = S(rockSlope - 6f, rockSlope + 6f, td.GetSteepness((x + 0.5f) / A, (z + 0.5f) / A));
            if (usePatch)
                patch = patchAmount * (1f - rock) * S(0.45f, 0.65f,
                    Mathf.PerlinNoise((wx + 1000f) / Mathf.Max(1f, patchNoiseScale), (wz + 1000f) / Mathf.Max(1f, patchNoiseScale)));
            map[z, x, groundLayer] = rem * (1f - rock - patch);
            map[z, x, pathLayer] = pw;
            if (useRock) map[z, x, rockLayer] = rem * rock;
            if (usePatch) map[z, x, patchLayer] = rem * patch;
        }
        td.SetAlphamaps(0, 0, map);
    }

    // ---------- Trees ----------
    int PlaceTrees(TerrainData td, System.Random rng, Vector3 o, Vector3 size)
    {
        TreePrototype[] protos = td.treePrototypes;
        var valid = new List<int>();
        for (int i = 0; i < protos.Length; i++)
            if (protos[i] != null && protos[i].prefab != null && !IsGrass(protos[i].prefab)) valid.Add(i);

        if (valid.Count == 0)
        {
            td.SetTreeInstances(new TreeInstance[0], true);
            notes.Append(" | trees skipped (no TreePrototypes)");
            return 0;
        }

        var noCollider = new List<string>();
        foreach (int i in valid)
            if (!protos[i].prefab.GetComponent<Collider>()) noCollider.Add(protos[i].prefab.name);
        if (noCollider.Count > 0) notes.Append(" | без колайдера (гравець пройде крізь): " + string.Join(", ", noCollider));

        // траву прибрано з дерев — кількість кущів/дерев лишається такою, як була
        float share = valid.Count / (float)(valid.Count + grassAsTrees);

        var toff = new Vector2(rng.Next(0, 10000), rng.Next(0, 10000));
        var list = new List<TreeInstance>();
        float gap = Mathf.Max(0.5f, minTreeGap);
        var taken = new Dictionary<int, List<Vector2>>();          // сітка для перевірки відстані між деревами
        float[] field = PathField(o, size, out int fn, out float fc);

        // відстань до краю стежки: далеко — з сітки, поблизу — точно
        System.Func<float, float, float> pathDist = (lx, lz) =>
        {
            float d = field[Mathf.Clamp((int)(lz / fc), 0, fn - 1) * fn + Mathf.Clamp((int)(lx / fc), 0, fn - 1)];
            return d < 8f ? PathEdgeDistance(new Vector3(o.x + lx, 0f, o.z + lz)) : d;
        };

        // чи може тут стояти дерево (без урахування сусідніх дерев)
        System.Func<float, float, bool> allowed = (lx, lz) =>
        {
            if (lx < 1f || lz < 1f || lx > size.x - 1f || lz > size.z - 1f) return false;
            var w = new Vector3(o.x + lx, 0f, o.z + lz);
            if (Flat(w.x, w.z, cabinCenter) < yardClear + treeClearance || InsidePoi(w, treeClearance)) return false;
            if (pathDist(lx, lz) < pathTreeGap) return false;
            return td.GetSteepness(lx / size.x, lz / size.z) <= maxTreeSlope;
        };

        System.Func<float, float, bool> crowded = (lx, lz) =>
        {
            int gx = (int)(lx / gap), gz = (int)(lz / gap);
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
                if (taken.TryGetValue((gz + dz) * 100000 + gx + dx, out List<Vector2> near))
                    foreach (Vector2 q in near)
                        if ((q - new Vector2(lx, lz)).sqrMagnitude < gap * gap) return true;
            return false;
        };

        System.Action<float, float> add = (lx, lz) =>
        {
            float sc = (float)rng.NextDouble();
            float rot = (float)rng.NextDouble() * Mathf.PI * 2f;
            int pick = rng.Next(valid.Count);
            if (rng.NextDouble() > 0.2)     // 80%: порода залежить від зони (плями різних видів)
            {
                float bz = Mathf.PerlinNoise((lx + toff.x) / Mathf.Max(1f, treeBiomeScale), (lz + toff.y + 500f) / Mathf.Max(1f, treeBiomeScale));
                pick = Mathf.Min(valid.Count - 1, (int)(Mathf.Clamp01((bz - 0.5f) * 2.2f + 0.5f) * valid.Count));
            }
            int key = (int)(lz / gap) * 100000 + (int)(lx / gap);
            if (!taken.TryGetValue(key, out List<Vector2> cell)) taken[key] = cell = new List<Vector2>();
            cell.Add(new Vector2(lx, lz));

            float ws = Mathf.Lerp(0.8f, 1.2f, sc);
            list.Add(new TreeInstance
            {
                position = new Vector3(lx / size.x, 0f, lz / size.z),
                prototypeIndex = valid[pick],
                widthScale = ws,
                heightScale = ws,
                rotation = rot,
                color = Color.white,
                lightmapColor = Color.white
            });
        };

        // Рівномірна розстановка: кожна клітинка отримує «частку дерева», а залишок передається сусідам
        // (error diffusion). Тому випадкових згустків і дірок не виникає.
        const float sp = 3.5f;
        int nx = Mathf.FloorToInt(size.x / sp), nz = Mathf.FloorToInt(size.z / sp);
        var carry = new float[nz + 1, nx + 2];
        for (int iz = 0; iz < nz; iz++)
        for (int ix = 0; ix < nx; ix++)
        {
            // кілька спроб знайти в клітинці вільне місце
            float lx = 0f, lz = 0f;
            bool found = false;
            for (int t = 0; t < 6 && !found; t++)
            {
                lx = (ix + (float)rng.NextDouble()) * sp;
                lz = (iz + (float)rng.NextDouble()) * sp;
                found = allowed(lx, lz) && !crowded(lx, lz);
            }
            float threshold = 0.5f + ((float)rng.NextDouble() - 0.5f) * 0.5f;
            if (!found) continue;

            float want = Mathf.Clamp01(TreeTarget(lx, lz, pathDist(lx, lz), o, size, toff) * treeAmount * share * sp * sp / 100f);
            float v = want + carry[iz, ix + 1];
            bool place = v >= threshold;
            if (place) add(lx, lz);
            float rest = v - (place ? 1f : 0f);
            carry[iz, ix + 2] += rest * 7f / 16f;
            carry[iz + 1, ix] += rest * 3f / 16f;
            carry[iz + 1, ix + 1] += rest * 5f / 16f;
            carry[iz + 1, ix + 2] += rest * 1f / 16f;
        }
        td.SetTreeInstances(list.ToArray(), true);   // true = snap Y до heightmap
        return list.Count;
    }

    /// Бажана кількість дерев на 100 м² у точці.
    float TreeTarget(float lx, float lz, float pathD, Vector3 o, Vector3 size, Vector2 toff)
    {
        float mid = nearPathBand + 15f;
        float n = Mathf.Lerp(pathTrees, forestTrees, S(nearPathBand, mid, pathD));
        n = Mathf.Lerp(n, farTrees, S(mid, Mathf.Max(mid + 1f, farDistance), pathD));

        float e = 1f - S(edgeWidth * 0.3f, edgeWidth * 0.7f, EdgeDist(lx, lz, size));
        n = Mathf.Lerp(n, Mathf.Max(n, edgeTrees), e);

        float ring = yardClear + cabinForestRadius;
        float home = 1f - S(ring, ring + 15f, Flat(o.x + lx, o.z + lz, cabinCenter));   // 1 = біля хати

        float md = Mathf.PerlinNoise((lx + toff.y) / Mathf.Max(1f, treeBiomeScale * 1.5f), (lz + toff.x + 900f) / Mathf.Max(1f, treeBiomeScale * 1.5f));
        float open = 1f - S(meadowThreshold - 0.04f, meadowThreshold + 0.04f, md);            // 1 = галявина
        n *= 1f - meadowStrength * open * S(4f, nearPathBand, pathD) * (1f - home);

        return Mathf.Lerp(n, Mathf.Max(n, cabinTrees), home);
    }

    /// Груба сітка відстаней до краю стежок на всю карту (двопрохідний distance transform).
    float[] PathField(Vector3 o, Vector3 size, out int n, out float cell)
    {
        cell = 2f;
        n = Mathf.CeilToInt(Mathf.Max(size.x, size.z) / cell);
        var f = new float[n * n];
        for (int i = 0; i < f.Length; i++) f[i] = 100000f;
        foreach (Polyline pl in paths)
        {
            float hw = WidthOf(pl) * 0.5f;
            foreach (Vector3 p in pl.pts)
            {
                int i = Mathf.Clamp((int)((p.z - o.z) / cell), 0, n - 1) * n + Mathf.Clamp((int)((p.x - o.x) / cell), 0, n - 1);
                f[i] = Mathf.Min(f[i], -hw);
            }
        }
        float a = cell, b = cell * 1.41421f;
        for (int pass = 0; pass < 2; pass++)
        {
            int s = pass == 0 ? 1 : -1;
            for (int zz = 0; zz < n; zz++)
            for (int xx = 0; xx < n; xx++)
            {
                int z = pass == 0 ? zz : n - 1 - zz, x = pass == 0 ? xx : n - 1 - xx;
                int i = z * n + x, px = x - s, pz = z - s, qx = x + s;
                if (px >= 0 && px < n) f[i] = Mathf.Min(f[i], f[z * n + px] + a);
                if (pz < 0 || pz >= n) continue;
                f[i] = Mathf.Min(f[i], f[pz * n + x] + a);
                if (px >= 0 && px < n) f[i] = Mathf.Min(f[i], f[pz * n + px] + b);
                if (qx >= 0 && qx < n) f[i] = Mathf.Min(f[i], f[pz * n + qx] + b);
            }
        }
        return f;
    }

    // ---------- Details ----------
    void PlaceDetails(TerrainData td, System.Random rng, Vector3 o, Vector3 size)
    {
        DetailPrototype[] dp = td.detailPrototypes;
        var grass = new List<int>();
        var other = new List<int>();
        for (int i = 0; i < dp.Length; i++)
        {
            if (dp[i] == null || (!dp[i].prototype && !dp[i].prototypeTexture)) continue;
            GameObject g = dp[i].prototype;
            if (g && (grassMeshes.Contains(g) || IsGrass(g))) grass.Add(i);
            else if (!g && dp[i].prototypeTexture) grass.Add(i);         // текстурна трава
            else other.Add(i);
        }
        if (grass.Count == 0) notes.Append(" | трави нема: додайте префаби в Grass Prefabs");
        if (grass.Count == 0 && other.Count == 0) return;

        int D = td.detailResolution;
        var edge = new float[D, D];
        Rasterize(D, o, size, 2f, edge);
        Vector3 c = cabinCenter;
        float ns = Mathf.Max(1f, detailNoiseScale);
        Bounds house = new Bounds();
        bool useHouse = hasHouse && CabinBounds(out house);
        // без трави під самою хатою; обмеження 12 м — щоб випадковий далекий меш у префабі не «викосив» пів карти
        float hx = Mathf.Min(12f, house.extents.x) + 0.8f, hz = Mathf.Min(12f, house.extents.z) + 0.8f;

        var maps = new int[dp.Length][,];
        var offs = new Vector2[dp.Length];
        for (int l = 0; l < dp.Length; l++)
        {
            offs[l] = new Vector2(rng.Next(0, 10000), rng.Next(0, 10000));
            maps[l] = new int[D, D];
        }
        var weight = new float[grass.Count];

        for (int z = 0; z < D; z++)
        for (int x = 0; x < D; x++)
        {
            float lx = (x + 0.5f) / D * size.x, lz = (z + 0.5f) / D * size.z;
            float ed = edge[z, x];
            if (ed < 0.35f) continue;                                        // стежки чисті
            float wx = o.x + lx, wz = o.z + lz;
            if (useHouse && Mathf.Abs(wx - house.center.x) < hx && Mathf.Abs(wz - house.center.z) < hz) continue;

            float f = Mathf.Lerp(0.4f, 1f, S(0.35f, 1.6f, ed));
            if (Flat(wx, wz, c) < yardClear) f *= 0.7f;                      // у дворі трохи рідше
            bool water = false;
            for (int i = 0; i < pois.Count; i++)
            {
                Poi p = pois[i];
                float d = Flat(wx, wz, p.pos);
                if (p.type == PoiType.Lake && d < p.waterRadius + 0.8f) water = true;
                else if (p.type == PoiType.Pit && d < p.radius * 0.7f) f *= 0.5f;
            }
            if (water) continue;

            // трава: майже всюди однаково густо, а види перемішані плямами
            if (grass.Count > 0)
            {
                float sum = 0f;
                for (int k = 0; k < grass.Count; k++)
                {
                    Vector2 off = offs[grass[k]];
                    float n = Mathf.PerlinNoise((lx + off.x) / ns, (lz + off.y) / ns);
                    weight[k] = 0.1f + n * n * n;
                    sum += weight[k];
                }
                float total = grassPerCell * f * Mathf.Lerp(0.85f, 1.15f, Mathf.PerlinNoise(wx * 0.07f + 300f, wz * 0.07f + 300f));
                float rest = (float)rng.NextDouble();                        // спільне заокруглення: сума по клітинці точна
                for (int k = 0; k < grass.Count; k++)
                {
                    rest += total * weight[k] / sum;
                    int count = (int)rest;
                    rest -= count;
                    maps[grass[k]][z, x] = Mathf.Min(16, count);
                }
            }

            // інші деталі (папороть, кущики): рідкими групами
            if (Flat(wx, wz, c) < yardClear || InsidePoi(new Vector3(wx, 0f, wz), 0f)) continue;
            foreach (int l in other)
            {
                float n = Mathf.PerlinNoise((lx + offs[l].x) / ns, (lz + offs[l].y) / ns);
                if (n > 0.4f && rng.NextDouble() < Mathf.InverseLerp(0.4f, 0.8f, n) * detailDensity * 0.01f) maps[l][z, x] = 1;
            }
        }
        for (int l = 0; l < dp.Length; l++) td.SetDetailLayer(0, 0, l, maps[l]);
        ReportGrassCost(dp, grass, maps, D, size);
    }

    /// Оцінка навантаження: скільки кущиків і трикутників трави є в радіусі промальовки.
    void ReportGrassCost(DetailPrototype[] dp, List<int> grass, int[][,] maps, int D, Vector3 size)
    {
        double all = 0, tris = 0;
        var names = new StringBuilder();
        foreach (int l in grass)
        {
            long count = 0;
            foreach (int v in maps[l]) count += v;
            MeshFilter mf = dp[l].prototype ? dp[l].prototype.GetComponent<MeshFilter>() : null;
            long t = mf ? Triangles(mf.sharedMesh) : 2;
            all += count;
            tris += (double)count * t;
            if (mf) names.Append($" {mf.name}={t}");
        }
        double part = System.Math.Min(1.0, System.Math.PI * grassDistance * grassDistance / (size.x * size.z));
        notes.Append($" | трава в радіусі {grassDistance:F0} м: ~{all * part / 1000:F0} тис. кущиків, ~{tris * part / 1e6:F1} млн трикутників (трикутників на кущик:{names})");
    }

    // ---------- Validation ----------
    /// Порожній рядок = карта ок. Перевіряє поточний згенерований стан.
    public string Validate()
    {
        if (!terrain || !terrain.terrainData) return " | no terrain data";
        var sb = new StringBuilder();
        string n = notes.ToString();
        if (n.Contains("no room") || n.Contains("squeezed") || n.Contains("clamped")) sb.Append(n);

        TerrainData td = terrain.terrainData;
        Vector3 o = terrain.transform.position, size = td.size;

        // 1. нахил стежок (на відрізках ~4 м)
        float worst = 0f;
        foreach (Polyline pl in paths)
            for (int i = 0; i + 4 < pl.pts.Count; i += 2)
            {
                Vector3 a = pl.pts[i], b = pl.pts[i + 4];
                float h = Mathf.Sqrt((a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z));
                if (h > 0.1f) worst = Mathf.Max(worst, Mathf.Atan2(Mathf.Abs(a.y - b.y), h) * Mathf.Rad2Deg);
            }
        if (worst > maxPathSlope) sb.Append($" | path slope {worst:F0}deg");

        // 2. дерева не в захищених зонах
        int bad = 0;
        foreach (TreeInstance t in td.treeInstances)
            if (IsProtected(new Vector3(o.x + t.position.x * size.x, 0f, o.z + t.position.z * size.z), 0f)) bad++;
        if (bad > 0) sb.Append($" | trees in protected zones: {bad}");

        // 3. хата стоїть на землі
        Vector3 c = cabinCenter;
        float gy = o.y + td.GetInterpolatedHeight((c.x - o.x) / size.x, (c.z - o.z) / size.z);
        float dy = hasHouse ? CabinBaseY() - gy : 0f;
        if (Mathf.Abs(dy) > 1.5f) sb.Append($" | cabin {(dy > 0 ? "floats" : "buried")} {Mathf.Abs(dy):F1}m");

        // 4. дно озера нижче води
        foreach (Poi p in pois)
        {
            if (p.type != PoiType.Lake) continue;
            float bed = o.y + td.GetInterpolatedHeight((p.pos.x - o.x) / size.x, (p.pos.z - o.z) / size.z);
            if (bed > p.pos.y - 0.2f) sb.Append(" | lake bed above water");
        }
        return sb.ToString();
    }

    [ContextMenu("Validate Current Map")]
    public void ValidateCurrent()
    {
        string r = Validate();
        Debug.Log(r.Length == 0 ? $"Seed {seed}: OK" : $"Seed {seed}:{r}");
    }

    /// Прогін послідовності seed-ів: у Console список поганих + причини.
    [ContextMenu("Validate Seeds")]
    public void ValidateSeeds()
    {
        int saved = seed, fails = 0;
        var report = new StringBuilder();
        quiet = true;
        for (int i = 0; i < validateCount; i++)
        {
            seed = validateStartSeed + i;
#if UNITY_EDITOR
            if (EditorUtility.DisplayCancelableProgressBar("Validate seeds", "seed " + seed, i / (float)validateCount)) break;
#endif
            Generate();
            string r = Validate();
            if (r.Length > 0) { fails++; report.AppendLine($"seed {seed}:{r}"); }
        }
#if UNITY_EDITOR
        EditorUtility.ClearProgressBar();
#endif
        seed = saved;
        Generate();
        quiet = false;
        Debug.Log($"Seed validation {validateStartSeed}..{validateStartSeed + validateCount - 1}: {fails} bad\n{report}");
    }

    /// Для гри: генерує, перевіряє, при проблемах бере наступний seed (детерміновано — однаково на всіх клієнтах).
    public void GenerateValidated()
    {
        if (randomSeedOnStart) seed = Random.Range(1, int.MaxValue);
        for (int i = 0; i < Mathf.Max(1, maxRetries); i++)
        {
            Generate();
            string r = Validate();
            if (r.Length == 0) return;
            Debug.LogWarning($"Seed {seed} rejected:{r}");
            if (i < Mathf.Max(1, maxRetries) - 1) seed++;
        }
    }

    // ---------- Helpers ----------
    static float S(float a, float b, float v)
    {
        float t = Mathf.Clamp01((v - a) / (b - a));
        return t * t * (3f - 2f * t);
    }

    static float Flat(float x, float z, Vector3 c)
    {
        float dx = x - c.x, dz = z - c.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    static float EdgeDist(float lx, float lz, Vector3 size)
        => Mathf.Min(Mathf.Min(lx, size.x - lx), Mathf.Min(lz, size.z - lz));

    // ---------- Gizmos ----------
    void OnDrawGizmos()
    {
        if (!terrain || !terrain.terrainData) return;
        Vector3 o = terrain.transform.position, s = terrain.terrainData.size;

        if (gizmoCabinZones && hasHouse && cabinTransform)
        {
            Vector3 c = yardClear > 0f ? cabinCenter : cabinTransform.position;
            if (lastCabinGroundY != 0f) c.y = lastCabinGroundY;   // кола на рівні двору, а не pivot
            float flat = yardFlat > 0f ? yardFlat : cabinFlatRadius;
            Circle(c, flat, Color.green);
            Circle(c, flat + cabinBlendRadius, new Color(0f, 0.6f, 0f));
            Circle(c, yardClear > 0f ? yardClear : cabinClearRadius, Color.red);
            Vector3 front = CabinFront();
            Vector2 fp = CabinFrontPoint();
            var fa = new Vector3(fp.x, c.y + 0.5f, fp.y);
            Gizmos.color = Color.magenta;                          // початок стежки = «перед» хати
            Gizmos.DrawWireSphere(fa, 0.7f);
            Gizmos.DrawLine(fa, fa + front * 6f);
        }

        if (gizmoPaths)
        {
            Gizmos.color = Color.yellow;
            foreach (Polyline pl in paths) Poly(pl.pts, pl.closed);
        }

        if (gizmoPathWidth)
        {
            Gizmos.color = new Color(1f, 0.85f, 0f, 0.5f);
            foreach (Polyline pl in paths)
                for (int i = 0; i < pl.pts.Count; i += 6) Gizmos.DrawWireSphere(pl.pts[i], WidthOf(pl) * 0.5f);
        }

        if (gizmoPois)
        {
            foreach (Poi p in pois)
            {
                Color col = p.type == PoiType.Clearing ? Color.white : p.type == PoiType.Lake ? new Color(0.2f, 0.5f, 1f) : p.type == PoiType.Hill ? new Color(0.8f, 0.4f, 1f) : new Color(1f, 0.5f, 0f);
                Circle(p.pos, ProtectRadius(p), col);
                if (p.type == PoiType.Clearing) Circle(p.pos, p.radius * 0.55f, new Color(1f, 1f, 1f, 0.5f));
                if (p.type == PoiType.Lake) Circle(p.pos, p.waterRadius, Color.cyan);
#if UNITY_EDITOR
                Handles.Label(p.pos + Vector3.up * 3f, p.type.ToString());
#endif
            }
        }

        if (gizmoBounds)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireCube(o + s * 0.5f, s);
            Gizmos.color = new Color(0f, 0.6f, 1f, 0.6f);
            Gizmos.DrawWireCube(o + s * 0.5f, new Vector3(s.x - 2f * edgeWidth, s.y, s.z - 2f * edgeWidth));
        }
    }

    static void Poly(List<Vector3> p, bool closed)
    {
        for (int i = 1; i < p.Count; i++) Gizmos.DrawLine(p[i - 1], p[i]);
        if (closed && p.Count > 2) Gizmos.DrawLine(p[p.Count - 1], p[0]);
    }

    static void Circle(Vector3 c, float r, Color col)
    {
        Gizmos.color = col;
        Vector3 prev = c + new Vector3(r, 0f, 0f);
        for (int i = 1; i <= 48; i++)
        {
            float a = i / 48f * Mathf.PI * 2f;
            Vector3 p = c + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            Gizmos.DrawLine(prev, p);
            prev = p;
        }
    }
}