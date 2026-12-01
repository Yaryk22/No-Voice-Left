using UnityEngine;

/// 4 невидимі BoxCollider-стіни по периметру терейну. Парент має мати scale (1,1,1).
[DisallowMultipleComponent]
public class MapBoundary : MonoBehaviour
{
    public Terrain terrain;
    public float inset = 2f;        // відступ стіни всередину від краю
    public float thickness = 2f;
    public float height = 100f;
    public bool showGizmo = false;
    const string RootName = "BoundaryWalls";

    [ContextMenu("Build")]
    public void Build()
    {
        if (!terrain || !terrain.terrainData) return;
        Clear();

        Transform root = new GameObject(RootName).transform;
        root.SetParent(transform, false);

        Vector3 o = terrain.transform.position, s = terrain.terrainData.size;
        float y = o.y + height * 0.5f, t = thickness;

        Wall(root, "West",  new Vector3(o.x + inset - t * 0.5f, y, o.z + s.z * 0.5f), new Vector3(t, height, s.z));
        Wall(root, "East",  new Vector3(o.x + s.x - inset + t * 0.5f, y, o.z + s.z * 0.5f), new Vector3(t, height, s.z));
        Wall(root, "South", new Vector3(o.x + s.x * 0.5f, y, o.z + inset - t * 0.5f), new Vector3(s.x, height, t));
        Wall(root, "North", new Vector3(o.x + s.x * 0.5f, y, o.z + s.z - inset + t * 0.5f), new Vector3(s.x, height, t));
    }

    [ContextMenu("Clear")]
    public void Clear()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform c = transform.GetChild(i);
            if (c.name != RootName) continue;
            if (Application.isPlaying) Destroy(c.gameObject);
            else DestroyImmediate(c.gameObject);
        }
    }

    static void Wall(Transform parent, string name, Vector3 center, Vector3 size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = center;
        go.AddComponent<BoxCollider>().size = size;
    }

    void OnDrawGizmos()
    {
        if (!showGizmo || !terrain || !terrain.terrainData) return;
        Vector3 o = terrain.transform.position, s = terrain.terrainData.size;
        Gizmos.color = Color.magenta;
        Gizmos.DrawWireCube(new Vector3(o.x + s.x * 0.5f, o.y + height * 0.5f, o.z + s.z * 0.5f),
                            new Vector3(s.x - 2f * inset, height, s.z - 2f * inset));
    }
}