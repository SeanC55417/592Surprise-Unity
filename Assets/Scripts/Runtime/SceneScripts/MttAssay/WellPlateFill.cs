using System;
using UnityEngine;

/// <summary>
/// Draws liquid in the 96 wells of a 96WellPlate model. Added at runtime by MttMachineProcess;
/// add it to a plate by hand only to change the options below.
/// </summary>
public class WellPlateFill : MonoBehaviour
{
    public const int Rows = 8, Columns = 12;

    [Tooltip("Puts column 1 at the other end of the plate.")]
    public bool flipColumns;
    [Tooltip("Puts row A on the other side of the plate.")]
    public bool flipRows;
    [Tooltip("Optional. Left empty, a URP Lit material is made at runtime. Its base map is replaced with the well colors.")]
    public Material liquidMaterial;

    // Measured from 96WellPlate.fbx (LOD0, model units): the plate is 29.994 long, wells sit on a 2-unit grid
    // centred on the plate with radius 0.75, and run from the top deck (y 1.77) down to a rounded floor (y -1.03).
    const float ModelLength = 29.994f, Pitch = 2f, WellRadius = 0.73f, TopY = 1.77f, FloorY = -1.03f;
    const int Segments = 20;

    private Transform _liquid;
    private Mesh _mesh;
    private int[] _triangles;
    private int _shownColumns = -1;
    private Texture2D _colors;
    private float _scale, _topY;

    /// <summary>Fills every well. level is the fraction of the well's depth, 0 = floor, 1 = brim.</summary>
    public void Fill(Func<int, int, Color> wellColor, float level)
    {
        SetColors(wellColor);
        SetLevel(level);
        ShowColumns(Columns);
    }

    /// <summary>Shows liquid in columns 1 to count only.</summary>
    public void ShowColumns(int count)
    {
        if (!Build()) return;
        count = Mathf.Clamp(count, 0, Columns);
        if (count == _shownColumns) return;
        _shownColumns = count;
        // Triangles are stored column by column, so the first columns are a prefix of the list.
        _mesh.SetTriangles(_triangles, 0, count * Rows * Segments * 3, 0, false);
        _liquid.gameObject.SetActive(count > 0);
    }

    /// <summary>Recolors the wells, keeping the level. row 0 is A, column 0 is column 1.</summary>
    public void SetColors(Func<int, int, Color> wellColor)
    {
        if (!Build()) return;
        for (int row = 0; row < Rows; row++)
            for (int column = 0; column < Columns; column++)
                _colors.SetPixel(column, row, wellColor(row, column));
        _colors.Apply(false);
    }

    public void SetLevel(float level)
    {
        if (!Build()) return;
        float modelY = Mathf.Lerp(FloorY, TopY, Mathf.Clamp01(level));
        _liquid.localPosition = new Vector3(0, _topY + (modelY - TopY) * _scale, 0);
    }

    private bool Build()
    {
        if (_liquid) return true;
        MeshFilter plateMesh = null;
        foreach (var filter in GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh == null) continue;
            if (plateMesh == null || filter.name.Contains("LOD0")) plateMesh = filter;
        }
        if (plateMesh == null)
        {
            Debug.LogWarning($"WellPlateFill: {name} has no mesh to fill.", this);
            return false;
        }

        // Columns run along the plate's longer side, rows along the shorter one.
        Bounds bounds = plateMesh.sharedMesh.bounds;
        bool alongZ = bounds.size.z >= bounds.size.x;
        _scale = (alongZ ? bounds.size.z : bounds.size.x) / ModelLength;
        _topY = bounds.max.y;

        _colors = new Texture2D(Columns, Rows, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            name = name + " well colors"
        };

        var go = new GameObject("Well liquid");
        go.layer = plateMesh.gameObject.layer;
        go.SetActive(false);
        _liquid = go.transform;
        _liquid.SetParent(plateMesh.transform, false);
        _mesh = BuildMesh(bounds.center, alongZ);
        go.AddComponent<MeshFilter>().sharedMesh = _mesh;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.sharedMaterial = BuildMaterial();
        return true;
    }

    private Mesh BuildMesh(Vector3 center, bool alongZ)
    {
        int perWell = Segments + 1;
        var vertices = new Vector3[Rows * Columns * perWell];
        var normals = new Vector3[vertices.Length];
        var uvs = new Vector2[vertices.Length];
        var triangles = new int[Rows * Columns * Segments * 3];
        float radius = WellRadius * _scale;
        int v = 0, t = 0;
        for (int column = 0; column < Columns; column++)
        {
            for (int row = 0; row < Rows; row++)
            {
                float along = ((flipColumns ? Columns - 1 - column : column) - (Columns - 1) / 2f) * Pitch * _scale;
                float across = ((flipRows ? Rows - 1 - row : row) - (Rows - 1) / 2f) * Pitch * _scale;
                var wellCenter = alongZ
                    ? new Vector3(center.x + across, 0, center.z + along)
                    : new Vector3(center.x + along, 0, center.z + across);
                // Every vertex of a well samples that well's texel.
                var uv = new Vector2((column + 0.5f) / Columns, (row + 0.5f) / Rows);
                int first = v;
                vertices[v] = wellCenter;
                for (int s = 0; s < Segments; s++)
                {
                    float angle = s * Mathf.PI * 2 / Segments;
                    vertices[v + 1 + s] = wellCenter + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius;
                    triangles[t++] = first;
                    triangles[t++] = first + 1 + (s + 1) % Segments;
                    triangles[t++] = first + 1 + s;
                }
                for (int i = 0; i < perWell; i++)
                {
                    normals[v + i] = Vector3.up;
                    uvs[v + i] = uv;
                }
                v += perWell;
            }
        }
        _triangles = triangles;
        return new Mesh
        {
            name = "Well liquid",
            vertices = vertices,
            normals = normals,
            uv = uvs,
            triangles = triangles
        };
    }

    private Material BuildMaterial()
    {
        Material material;
        if (liquidMaterial) material = new Material(liquidMaterial);
        else
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            material = new Material(shader);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.7f);
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", 0.7f);
        }
        material.name = "Well liquid";
        material.color = Color.white;
        material.mainTexture = _colors;
        return material;
    }

    private void OnDestroy()
    {
        if (_mesh) Destroy(_mesh);
        if (_liquid) Destroy(_liquid.GetComponent<MeshRenderer>().sharedMaterial);
        if (_colors) Destroy(_colors);
    }
}
