using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[CustomEditor(typeof(ForestGenerator))]
public class ForestGeneratorEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var g = (ForestGenerator)target;
        EditorGUILayout.Space();
        if (GUILayout.Button("Generate")) g.Generate();
        if (GUILayout.Button("Generate (random seed)")) g.GenerateRandomSeed();
        if (GUILayout.Button("Restore Original Terrain")) g.RestoreOriginal();
        EditorGUILayout.Space();
        if (GUILayout.Button("Validate Current Map")) g.ValidateCurrent();
        if (GUILayout.Button("Validate Seeds (Console report)")) g.ValidateSeeds();
    }
}

public static class ForestTestSceneBuilder
{
    const string Dir = "Assets/ForestTest";
    const string ScenePath = Dir + "/ForestTest.unity";
    const string CabinPath = Dir + "/RememberedCabin.prefab";   // тут «пам'ять» про хату

    [MenuItem("Tools/Forest/Reset Lighting To Day")]
    static void ResetLightingToDay()
    {
        RenderSettings.fog = false;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Skybox;
        RenderSettings.ambientIntensity = 1f;
        GameObject moon = GameObject.Find("Moon");   // світло, створене Builder; інші світла не чіпаємо
        if (moon && moon.TryGetComponent(out Light l))
        {
            l.intensity = 1f;
            l.color = Color.white;
            l.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            EditorUtility.SetDirty(l);
        }
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
    }

    // ---------- Cabin memory ----------
    [MenuItem("Tools/Forest/Remember Selected Cabin")]
    static void RememberSelected()
    {
        GameObject go = Selection.activeGameObject;
        if (!go || !go.scene.IsValid() || ForestGenerator.IsPlaceholder(go.transform) || go.GetComponentInChildren<ForestGenerator>())
        {
            EditorUtility.DisplayDialog("Хата", "Виділіть у Hierarchy кореневий об'єкт вашої хати (не куб).", "OK");
            return;
        }
        if (!EditorUtility.DisplayDialog("Хата", $"Запам'ятати '{go.name}' як хату?", "Так", "Скасувати")) return;
        if (!SaveCabin(go)) return;

        var gen = Object.FindAnyObjectByType<ForestGenerator>();
        if (gen)
        {
            gen.SetCabin(go.transform);
            gen.cabinPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CabinPath);
            EditorUtility.SetDirty(gen);
        }
        // куб міг лишитися на сцені, якщо хату вже перетягнули в Cabin Transform вручну
        GameObject stray = GameObject.Find("Cabin");
        if (stray && stray != go && !go.transform.IsChildOf(stray.transform)
            && stray.GetComponentInChildren<MeshFilter>() && ForestGenerator.IsPlaceholder(stray.transform))
            ForestGenerator.HidePlaceholder(stray.transform);

        EditorSceneManager.MarkSceneDirty(go.scene);
        Debug.Log($"Хату '{go.name}' запам'ятовано: {CabinPath}. Натисніть Generate і збережіть сцену (Ctrl+S).");
    }

    /// Зберігає хату (з усіма змінами всередині) як префаб.
    static bool SaveCabin(GameObject go)
    {
        if (PrefabUtility.IsPartOfPrefabInstance(go) && !PrefabUtility.IsAnyPrefabInstanceRoot(go))
        {
            EditorUtility.DisplayDialog("Хата", $"'{go.name}' є частиною іншого префаба. Виділіть його кореневий об'єкт.", "OK");
            return false;
        }
        EnsureFolder();
        if (PrefabUtility.IsAnyPrefabInstanceRoot(go) && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go) == CabinPath)
        {
            PrefabUtility.ApplyPrefabInstance(go, InteractionMode.AutomatedAction);   // це вже запам'ятована хата: оновлюємо
            return true;
        }
        return PrefabUtility.SaveAsPrefabAsset(go, CabinPath) != null;
    }

    static void EnsureFolder()
    {
        if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets", "ForestTest");
    }

    static T LoadOrCreate<T>(string path, System.Func<T> create, out bool created) where T : Object
    {
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        created = !asset;
        if (created)
        {
            asset = create();
            AssetDatabase.CreateAsset(asset, path);
        }
        return asset;
    }

    // ---------- Test scene ----------
    [MenuItem("Tools/Forest/Create Test Scene")]
    static void Create()
    {
        if (System.IO.File.Exists(ScenePath))
        {
            int choice = EditorUtility.DisplayDialogComplex("Тестова сцена вже існує",
                "«Відкрити» зберігає налаштування і заново генерує карту.\n«Перестворити» замінить сцену: налаштування ForestGenerator і вручну додані об'єкти зникнуть (хата та TerrainData залишаться).",
                "Відкрити", "Скасувати", "Перестворити");
            if (choice == 1) return;
            if (choice == 0)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                EditorSceneManager.OpenScene(ScenePath);
                var opened = Object.FindAnyObjectByType<ForestGenerator>();
                if (opened) opened.Generate();
                else Debug.LogError("У сцені немає ForestGenerator — виберіть «Перестворити».");
                return;
            }
        }

        // якщо у відкритій сцені вже є справжня хата — запам'ятовуємо її перед закриттям
        var current = Object.FindAnyObjectByType<ForestGenerator>();
        if (current && current.cabinTransform && !ForestGenerator.IsPlaceholder(current.cabinTransform)
            && !SaveCabin(current.cabinTransform.gameObject)) return;

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        EnsureFolder();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // Існуючі ассети (з вашими текстурами) використовуються повторно, а не перезаписуються.
        var ground = LoadOrCreate(Dir + "/Ground.terrainlayer", () => new TerrainLayer(), out _);
        var path = LoadOrCreate(Dir + "/Path.terrainlayer", () => new TerrainLayer(), out _);
        var td = LoadOrCreate(Dir + "/TerrainData.asset", () =>
        {
            var d = new TerrainData();
            d.heightmapResolution = 513;
            d.alphamapResolution = 512;
            d.size = new Vector3(400f, 80f, 400f);
            return d;
        }, out bool newData);
        if (newData) td.terrainLayers = new[] { ground, path };
        AssetDatabase.SaveAssets();

        var tgo = Terrain.CreateTerrainGameObject(td);
        tgo.name = "Terrain";
        tgo.transform.position = new Vector3(-td.size.x * 0.5f, 0f, -td.size.z * 0.5f);

        // Хата: запам'ятований префаб, низ моделі на рівні Y = 8. Якщо ще не запам'ятана — терейн без хати.
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CabinPath);
        GameObject cabin = null;
        if (prefab)
        {
            cabin = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            cabin.name = "Cabin";
            PlaceAt(cabin, new Vector3(0f, 8f, 0f));
        }

        var root = new GameObject("ForestSystems");
        var gen = root.AddComponent<ForestGenerator>();
        gen.terrain = tgo.GetComponent<Terrain>();
        if (cabin) gen.cabinTransform = cabin.transform;
        gen.cabinPrefab = prefab;

        var bnd = root.AddComponent<MapBoundary>();
        bnd.terrain = gen.terrain;
        gen.boundary = bnd;

        var cam = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
        cam.tag = "MainCamera";
        cam.transform.position = new Vector3(0f, 28f, -50f);
        cam.transform.LookAt(new Vector3(0f, 10f, 0f));

        gen.Generate();
        EditorSceneManager.SaveScene(scene, ScenePath);
        Selection.activeGameObject = root;
    }

    /// Ставить центр моделі в (x, z), а її низ — на висоту y (незалежно від того, де pivot).
    static void PlaceAt(GameObject go, Vector3 target)
    {
        go.transform.position = target;
        Renderer[] rs = go.GetComponentsInChildren<MeshRenderer>();
        if (rs.Length == 0) return;
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        go.transform.position += target - new Vector3(b.center.x, b.min.y, b.center.z);
    }
}