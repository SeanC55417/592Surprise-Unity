using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Hover outline for grabbable objects. Draws only a ring around the object's silhouette, never a fill,
/// so it reads correctly on transparent glassware and on objects with inner parts such as liquid.
///
/// How it works: the object's visible meshes are merged into one hidden proxy mesh with smoothed normals.
/// While outlined, the proxy is drawn twice with Custom/GrabbableOutlineURP: a mask pass writes the
/// silhouette into the stencil buffer, then an extruded pass colors only the pixels outside that mask.
/// </summary>
[DisallowMultipleComponent]
public class GrabbableOutline : MonoBehaviour
{
    [Tooltip("Optional. Must use the Custom/GrabbableOutlineURP shader. Defaults to Resources/GrabbableOutline.")]
    [SerializeField] private Material outlineMaterial;
    [SerializeField] private Color outlineColor = new Color(0f, 1f, 0f, 1f);
    [Tooltip("Outline thickness in screen pixels.")]
    [SerializeField, Range(0.5f, 16f)] private float outlinePixelWidth = 4f;
    [SerializeField] private string outlineMaterialResource = "GrabbableOutline";

    private const int MaskQueue = 3100;
    private const int FillQueue = 3110;

    private static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
    private static readonly int OutlineWidthId = Shader.PropertyToID("_OutlineWidth");
    private static readonly int ExtrudeId = Shader.PropertyToID("_Extrude");
    private static readonly int StencilCompId = Shader.PropertyToID("_StencilComp");
    private static readonly int StencilPassId = Shader.PropertyToID("_StencilPass");
    private static readonly int ZTestId = Shader.PropertyToID("_ZTest");
    private static readonly int ColorMaskId = Shader.PropertyToID("_ColorMask");

    private Material _maskMaterial;
    private Material _fillMaterial;
    private Material[] _proxyMaterials;
    private bool _outlined;
    private bool _proxyShown;
    private Color _currentColor;

    private GameObject _proxyObject;
    private MeshRenderer _proxyRenderer;
    private MeshFilter _proxyFilter;
    private Mesh _proxyMesh;
    private bool _explicitProxy;
    private readonly List<MeshFilter> _proxySources = new List<MeshFilter>();
    private readonly List<Mesh> _proxySourceMeshes = new List<Mesh>();
    private readonly List<Matrix4x4> _proxySourceMatrices = new List<Matrix4x4>();
    private readonly List<MeshFilter> _scratchSources = new List<MeshFilter>();

    // Fallback for objects whose meshes can't be merged (skinned or non-readable meshes).
    private readonly Dictionary<Renderer, Material[]> _originalMats = new Dictionary<Renderer, Material[]>();

    private void Awake()
    {
        CreateMaterials();
        _currentColor = outlineColor;

        var proxy = GetComponentInChildren<GrabbableOutlineProxy>(true);
        if (proxy != null && proxy.TryGetComponent(out MeshFilter mf) && proxy.TryGetComponent(out MeshRenderer mr) && mf.sharedMesh != null)
        {
            _explicitProxy = true;
            _proxyObject = proxy.gameObject;
            _proxyFilter = mf;
            _proxyRenderer = mr;
            _proxyMesh = CreateSmoothedCopy(mf.sharedMesh);
            if (_proxyMesh != null) _proxyFilter.sharedMesh = _proxyMesh;
            ConfigureProxyRenderer();
        }
    }

    public void SetOutlined(bool enabled)
    {
        if (_outlined == enabled) return;
        _outlined = enabled;
        if (_fillMaterial == null) return;

        if (enabled)
        {
            RefreshWidth();
            if (EnsureProxy())
            {
                _proxyShown = true;
                _proxyRenderer.enabled = true;
                return;
            }
            ApplyToRenderers(true);
        }
        else
        {
            _proxyShown = false;
            if (_proxyRenderer != null) _proxyRenderer.enabled = false;
            ApplyToRenderers(false);
        }
    }

    public void SetOutlineColor(Color color)
    {
        _currentColor = color;
        if (_fillMaterial != null) _fillMaterial.SetColor(OutlineColorId, color);
    }

    public Color GetOutlineColor() => _currentColor;

    public void RefreshWidth()
    {
        if (_fillMaterial != null) _fillMaterial.SetFloat(OutlineWidthId, outlinePixelWidth);
    }

    private void CreateMaterials()
    {
        Material template = outlineMaterial;
        if (template == null && !string.IsNullOrWhiteSpace(outlineMaterialResource))
            template = Resources.Load<Material>(outlineMaterialResource);

        if (template != null)
        {
            _fillMaterial = new Material(template);
        }
        else
        {
            var shader = Shader.Find("Custom/GrabbableOutlineURP");
            if (shader == null)
            {
                Debug.LogWarning($"[GrabbableOutline] Outline shader/material not found on {name}");
                return;
            }
            _fillMaterial = new Material(shader);
        }

        _fillMaterial.name = "GrabbableOutline (Fill)";
        _fillMaterial.SetColor(OutlineColorId, outlineColor);
        _fillMaterial.SetFloat(OutlineWidthId, outlinePixelWidth);
        _fillMaterial.SetFloat(ExtrudeId, 1f);
        _fillMaterial.SetFloat(StencilCompId, (float)CompareFunction.NotEqual);
        _fillMaterial.SetFloat(StencilPassId, (float)StencilOp.Keep);
        _fillMaterial.SetFloat(ZTestId, (float)CompareFunction.LessEqual);
        _fillMaterial.SetFloat(ColorMaskId, (float)ColorWriteMask.All);
        _fillMaterial.renderQueue = FillQueue;

        _maskMaterial = new Material(_fillMaterial) { name = "GrabbableOutline (Mask)" };
        _maskMaterial.SetFloat(ExtrudeId, 0f);
        _maskMaterial.SetFloat(StencilCompId, (float)CompareFunction.Always);
        _maskMaterial.SetFloat(StencilPassId, (float)StencilOp.Replace);
        _maskMaterial.SetFloat(ZTestId, (float)CompareFunction.Always);
        _maskMaterial.SetFloat(ColorMaskId, 0f);
        _maskMaterial.renderQueue = MaskQueue;

        _proxyMaterials = new[] { _maskMaterial, _fillMaterial };
    }

    /// <summary>
    /// Makes sure the merged proxy mesh matches the object's currently visible meshes.
    /// Returns false when nothing could be merged and the per-renderer fallback should be used.
    /// </summary>
    private bool EnsureProxy()
    {
        if (_explicitProxy) return _proxyMesh != null;

        CollectSources(_scratchSources);
        if (_scratchSources.Count == 0) return false;
        if (_proxyMesh != null && SourcesUnchanged(_scratchSources)) return true;

        var root = transform;
        var combines = new List<CombineInstance>(_scratchSources.Count);
        int totalVerts = 0;
        foreach (var mf in _scratchSources)
        {
            var mesh = mf.sharedMesh;
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                combines.Add(new CombineInstance
                {
                    mesh = mesh,
                    subMeshIndex = sub,
                    transform = root.worldToLocalMatrix * mf.transform.localToWorldMatrix
                });
            }
            totalVerts += mesh.vertexCount;
        }

        if (_proxyMesh == null) _proxyMesh = new Mesh { name = "__OutlineProxyMesh" };
        else _proxyMesh.Clear();
        _proxyMesh.indexFormat = totalVerts > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        _proxyMesh.CombineMeshes(combines.ToArray(), true, true);
        SmoothNormals(_proxyMesh);

        if (_proxyObject == null)
        {
            _proxyObject = new GameObject("__OutlineProxy");
            _proxyObject.layer = gameObject.layer;
            _proxyObject.transform.SetParent(transform, false);
            _proxyFilter = _proxyObject.AddComponent<MeshFilter>();
            _proxyRenderer = _proxyObject.AddComponent<MeshRenderer>();
            ConfigureProxyRenderer();
        }
        _proxyFilter.sharedMesh = _proxyMesh;

        _proxySources.Clear();
        _proxySourceMeshes.Clear();
        _proxySourceMatrices.Clear();
        foreach (var mf in _scratchSources)
        {
            _proxySources.Add(mf);
            _proxySourceMeshes.Add(mf.sharedMesh);
            _proxySourceMatrices.Add(root.worldToLocalMatrix * mf.transform.localToWorldMatrix);
        }
        return true;
    }

    private void CollectSources(List<MeshFilter> results)
    {
        results.Clear();
        foreach (var mf in GetComponentsInChildren<MeshFilter>(false))
        {
            if (_proxyObject != null && mf.gameObject == _proxyObject) continue;
            if (!CanCombine(mf.sharedMesh)) continue;
            if (!mf.TryGetComponent(out MeshRenderer mr) || !mr.enabled) continue;
            if (mf.GetComponent<TMP_Text>() != null) continue;
            results.Add(mf);
        }
    }

    // Players can only read meshes imported with Read/Write enabled; the editor can read all of them.
    private static bool CanCombine(Mesh mesh) => mesh != null && (Application.isEditor || mesh.isReadable);

    private bool SourcesUnchanged(List<MeshFilter> sources)
    {
        if (sources.Count != _proxySources.Count) return false;
        var toRoot = transform.worldToLocalMatrix;
        for (int i = 0; i < sources.Count; i++)
        {
            if (sources[i] != _proxySources[i]) return false;
            if (sources[i].sharedMesh != _proxySourceMeshes[i]) return false;
            if (toRoot * sources[i].transform.localToWorldMatrix != _proxySourceMatrices[i]) return false;
        }
        return true;
    }

    private void ConfigureProxyRenderer()
    {
        _proxyRenderer.sharedMaterials = _proxyMaterials;
        _proxyRenderer.shadowCastingMode = ShadowCastingMode.Off;
        _proxyRenderer.receiveShadows = false;
        _proxyRenderer.lightProbeUsage = LightProbeUsage.Off;
        _proxyRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        _proxyRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        _proxyRenderer.allowOcclusionWhenDynamic = false;
        _proxyRenderer.enabled = false;
    }

    private static Mesh CreateSmoothedCopy(Mesh source)
    {
        if (!CanCombine(source)) return null;
        var copy = Instantiate(source);
        copy.name = source.name + " (Outline)";
        // Merge submeshes so both outline materials cover the whole mesh.
        if (copy.subMeshCount > 1)
        {
            var tris = copy.triangles;
            copy.subMeshCount = 1;
            copy.triangles = tris;
        }
        SmoothNormals(copy);
        return copy;
    }

    /// <summary>
    /// Averages normals of vertices that share a position, so hard edges don't split open when extruded.
    /// </summary>
    private static void SmoothNormals(Mesh mesh)
    {
        var vertices = mesh.vertices;
        var normals = mesh.normals;
        if (normals == null || normals.Length != vertices.Length)
        {
            mesh.RecalculateNormals();
            normals = mesh.normals;
        }

        var sums = new Dictionary<Vector3, Vector3>(vertices.Length);
        for (int i = 0; i < vertices.Length; i++)
        {
            sums.TryGetValue(vertices[i], out var sum);
            sums[vertices[i]] = sum + normals[i];
        }

        for (int i = 0; i < vertices.Length; i++)
        {
            var n = sums[vertices[i]];
            normals[i] = n.sqrMagnitude > 1e-12f ? n.normalized : normals[i];
        }

        mesh.normals = normals;
    }

    private void ApplyToRenderers(bool enabled)
    {
        if (!enabled)
        {
            foreach (var kv in _originalMats)
                if (kv.Key != null) kv.Key.sharedMaterials = kv.Value;
            _originalMats.Clear();
            return;
        }

        foreach (var rend in GetComponentsInChildren<Renderer>(false))
        {
            if (rend == _proxyRenderer || !rend.enabled) continue;
            if (!(rend is MeshRenderer) && !(rend is SkinnedMeshRenderer)) continue;
            if (rend.GetComponent<TMP_Text>() != null) continue;

            var original = rend.sharedMaterials;
            _originalMats[rend] = original;
            var mats = new Material[original.Length + 2];
            original.CopyTo(mats, 0);
            mats[original.Length] = _maskMaterial;
            mats[original.Length + 1] = _fillMaterial;
            rend.sharedMaterials = mats;
        }
    }

    // Other scripts toggle every child renderer (equipping hides the object, then re-enables all of them
    // on drop), which would leave the proxy drawing after the outline was turned off.
    private void LateUpdate()
    {
        if (_proxyRenderer != null && _proxyRenderer.enabled != _proxyShown)
            _proxyRenderer.enabled = _proxyShown;
    }

    private void OnDisable()
    {
        SetOutlined(false);
    }

    private void OnDestroy()
    {
        if (_proxyMesh != null) Destroy(_proxyMesh);
        if (_fillMaterial != null) Destroy(_fillMaterial);
        if (_maskMaterial != null) Destroy(_maskMaterial);
    }
}
