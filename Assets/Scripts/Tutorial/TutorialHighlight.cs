
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Marks an object that the tutorial can highlight.
///
/// The highlight is drawn on generated copies of the target renderers
/// (child objects named "__TutorialOutline"), so the object's own
/// materials, colliders and interactions are never modified.
/// An optional floating marker can be shown above small targets
/// (bolts, dirt spots) or targets without meshes (world-space UI).
///
/// The highlight itself is passive: TutorialManager decides when
/// it is turned on or off.
/// </summary>
[DisallowMultipleComponent]
public class TutorialHighlight : MonoBehaviour
{
    private const string OutlineObjectName = "__TutorialOutline";

    private const string DefaultMaterialResourcePath =
        "Materials/Tutorial/TutorialHighlight";

    private static readonly int IntensityId =
        Shader.PropertyToID("_Intensity");

    private static readonly int BaseFillId =
        Shader.PropertyToID("_BaseFill");

    private static Material defaultMaterial;

    // =========================================================
    // TARGET RENDERERS
    // =========================================================

    [Header("Outline")]
    [Tooltip(
        "Renderers to outline. If empty, every MeshRenderer on this " +
        "object and its children is used."
    )]
    [SerializeField] private Renderer[] targetRenderers =
        System.Array.Empty<Renderer>();

    [Tooltip("Disable to show only the floating marker.")]
    [SerializeField] private bool useOutline = true;

    [Tooltip("Optional override. Uses the shared tutorial material if empty.")]
    [SerializeField] private Material highlightMaterial;

    // =========================================================
    // MARKER
    // =========================================================

    [Header("Floating Marker")]
    [SerializeField] private bool showMarker;

    [Tooltip("Position the marker floats above. Defaults to this object.")]
    [SerializeField] private Transform markerAnchor;

    [Tooltip(
        "Gap between the top of the anchor's mesh and the marker, in " +
        "metres. Anchors without a mesh (UI, triggers, decals) measure " +
        "from their pivot instead."
    )]
    [SerializeField] private float markerHeight = 0.08f;

    [Tooltip("World-space size of the marker, in metres.")]
    [SerializeField, Min(0.005f)] private float markerSize = 0.055f;

    [SerializeField, Min(0f)] private float markerBobAmplitude = 0.015f;

    [SerializeField, Min(0f)] private float markerBobSpeed = 2.5f;

    [SerializeField] private float markerSpinSpeed = 90f;

    // =========================================================
    // FADING
    // =========================================================

    [Header("Fading")]
    [SerializeField, Min(0.01f)] private float fadeDuration = 0.3f;

    // =========================================================
    // RUNTIME INFORMATION
    // =========================================================

    [Header("Runtime Information (Play Mode)")]
    [SerializeField] private bool isHighlighted;

    [SerializeField] private float currentIntensity;

    private readonly List<Renderer> outlineRenderers =
        new List<Renderer>();

    private MaterialPropertyBlock propertyBlock;

    private GameObject markerObject;

    private Renderer markerRenderer;

    // Meshes under the marker anchor, used to float above their top.
    private Renderer[] anchorRenderers = System.Array.Empty<Renderer>();

    private Renderer focusRenderer;

    private bool visualsBuilt;

    private float markerPhase;

    public bool IsHighlighted => isHighlighted;

    /// <summary>
    /// Point used for the off-screen sound cue and view checks.
    /// </summary>
    public Vector3 FocusPoint
    {
        get
        {
            if (markerAnchor != null)
                return markerAnchor.position;

            // Centre of the first outlined renderer, if any.
            return focusRenderer != null
                ? focusRenderer.bounds.center
                : transform.position;
        }
    }

    // =========================================================
    // RUNTIME CONFIGURATION
    // =========================================================

    /// <summary>
    /// Configures a highlight added from code (dirt spots, bolts).
    /// Must be called before the highlight is first turned on.
    /// </summary>
    public void ConfigureRuntime(
        Renderer[] renderers,
        bool marker,
        Transform anchor,
        float height,
        float size)
    {
        if (visualsBuilt)
        {
            Debug.LogWarning(
                "[TutorialHighlight] ConfigureRuntime called after the " +
                "highlight was built. The new settings are ignored.",
                this
            );

            return;
        }

        targetRenderers = renderers ?? System.Array.Empty<Renderer>();
        useOutline = targetRenderers.Length > 0;
        showMarker = marker;
        markerAnchor = anchor;
        markerHeight = height;
        markerSize = size;
    }

    // =========================================================
    // PUBLIC API
    // =========================================================

    public void SetHighlighted(bool highlighted)
    {
        if (isHighlighted == highlighted)
            return;

        isHighlighted = highlighted;

        if (highlighted)
        {
            BuildVisualsIfNeeded();
            SetVisualsVisible(true);
        }
    }

    // =========================================================
    // UNITY CALLBACKS
    // =========================================================

    private void Awake()
    {
        propertyBlock = new MaterialPropertyBlock();

        markerPhase = Random.value * Mathf.PI * 2f;
    }

    private void OnDisable()
    {
        // If the object is disabled while highlighted (e.g. a dirt spot
        // that was cleaned), hide everything immediately.
        currentIntensity = 0f;

        if (visualsBuilt)
        {
            ApplyIntensity();
            SetVisualsVisible(false);
        }
    }

    private void OnEnable()
    {
        if (isHighlighted && visualsBuilt)
            SetVisualsVisible(true);
    }

    private void OnDestroy()
    {
        if (markerObject != null)
            Destroy(markerObject);

        foreach (Renderer outline in outlineRenderers)
        {
            if (outline != null)
                Destroy(outline.gameObject);
        }
    }

    private void LateUpdate()
    {
        if (!visualsBuilt)
            return;

        float target = isHighlighted ? 1f : 0f;

        if (!Mathf.Approximately(currentIntensity, target))
        {
            currentIntensity = Mathf.MoveTowards(
                currentIntensity,
                target,
                Time.deltaTime / fadeDuration
            );

            ApplyIntensity();

            if (!isHighlighted && currentIntensity <= 0f)
                SetVisualsVisible(false);
        }

        if (markerObject != null && markerObject.activeSelf)
            UpdateMarkerTransform();
    }

    // =========================================================
    // VISUAL CONSTRUCTION
    // =========================================================

    private void BuildVisualsIfNeeded()
    {
        if (visualsBuilt)
            return;

        visualsBuilt = true;

        Material material = ResolveMaterial();

        if (material == null)
        {
            Debug.LogError(
                "[TutorialHighlight] No highlight material available. " +
                $"Expected one at Resources/{DefaultMaterialResourcePath}.",
                this
            );

            return;
        }

        if (useOutline)
            BuildOutlines(material);

        if (showMarker)
            BuildMarker(material);

        ApplyIntensity();
    }

    private Material ResolveMaterial()
    {
        if (highlightMaterial != null)
            return highlightMaterial;

        if (defaultMaterial == null)
        {
            defaultMaterial = Resources.Load<Material>(
                DefaultMaterialResourcePath
            );
        }

        return defaultMaterial;
    }

    private void BuildOutlines(Material material)
    {
        IEnumerable<Renderer> sources = targetRenderers != null &&
                                        targetRenderers.Length > 0
            ? targetRenderers
            : GetComponentsInChildren<MeshRenderer>(true);

        foreach (Renderer source in sources)
        {
            if (source == null)
                continue;

            // Skip outlines generated by this or another highlight.
            if (source.gameObject.name == OutlineObjectName)
                continue;

            if (source is SkinnedMeshRenderer)
            {
                Debug.LogWarning(
                    $"[TutorialHighlight] Skinned renderer '{source.name}' " +
                    "is not supported. Use the marker instead.",
                    this
                );

                continue;
            }

            MeshFilter filter = source.GetComponent<MeshFilter>();

            if (filter == null || filter.sharedMesh == null)
                continue;

            if (source.isPartOfStaticBatch)
            {
                Debug.LogWarning(
                    $"[TutorialHighlight] '{source.name}' is static batched " +
                    "and cannot be outlined. Disable Batching Static on it " +
                    "or use the marker instead.",
                    this
                );

                continue;
            }

            outlineRenderers.Add(
                CreateOutlineCopy(source, filter.sharedMesh, material)
            );

            if (focusRenderer == null)
                focusRenderer = source;
        }

        if (outlineRenderers.Count == 0 && !showMarker)
        {
            Debug.LogWarning(
                $"[TutorialHighlight] '{name}' has nothing to outline " +
                "and no marker. It will not be visible.",
                this
            );
        }
    }

    private static Renderer CreateOutlineCopy(
        Renderer source,
        Mesh mesh,
        Material material)
    {
        GameObject outlineObject = new GameObject(OutlineObjectName);

        outlineObject.layer = source.gameObject.layer;

        Transform outlineTransform = outlineObject.transform;
        outlineTransform.SetParent(source.transform, false);
        outlineTransform.localPosition = Vector3.zero;
        outlineTransform.localRotation = Quaternion.identity;
        outlineTransform.localScale = Vector3.one;

        MeshFilter filter = outlineObject.AddComponent<MeshFilter>();
        filter.sharedMesh = mesh;

        MeshRenderer renderer = outlineObject.AddComponent<MeshRenderer>();

        // One material slot per submesh so every part is outlined.
        Material[] materials = new Material[Mathf.Max(1, mesh.subMeshCount)];

        for (int i = 0; i < materials.Length; i++)
            materials[i] = material;

        renderer.sharedMaterials = materials;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        renderer.motionVectorGenerationMode =
            MotionVectorGenerationMode.ForceNoMotion;
        renderer.renderingLayerMask = source.renderingLayerMask;
        renderer.enabled = false;

        return renderer;
    }

    private void BuildMarker(Material material)
    {
        markerObject = new GameObject($"__TutorialMarker ({name})");

        MeshFilter filter = markerObject.AddComponent<MeshFilter>();
        filter.sharedMesh = TutorialMarkerMesh.Get();

        MeshRenderer renderer = markerObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

        markerRenderer = renderer;

        CacheAnchorRenderers();

        markerObject.SetActive(false);
    }

    // =========================================================
    // VISUAL STATE
    // =========================================================

    private void SetVisualsVisible(bool visible)
    {
        foreach (Renderer outline in outlineRenderers)
        {
            if (outline != null)
                outline.enabled = visible;
        }

        if (markerObject != null)
        {
            markerObject.SetActive(visible);

            if (visible)
                UpdateMarkerTransform();
        }
    }

    private void ApplyIntensity()
    {
        if (propertyBlock == null)
            propertyBlock = new MaterialPropertyBlock();

        // Ease the fade so it feels softer than a linear ramp.
        float eased = Mathf.SmoothStep(0f, 1f, currentIntensity);

        foreach (Renderer outline in outlineRenderers)
        {
            if (outline == null)
                continue;

            outline.GetPropertyBlock(propertyBlock);
            propertyBlock.SetFloat(IntensityId, eased);
            outline.SetPropertyBlock(propertyBlock);
        }

        if (markerRenderer != null)
        {
            markerRenderer.GetPropertyBlock(propertyBlock);
            propertyBlock.SetFloat(IntensityId, eased);
            propertyBlock.SetFloat(BaseFillId, 1f);
            markerRenderer.SetPropertyBlock(propertyBlock);
        }
    }

    private void CacheAnchorRenderers()
    {
        Transform anchor = markerAnchor != null ? markerAnchor : transform;

        List<Renderer> meshes = new List<Renderer>();

        foreach (MeshRenderer candidate in
                 anchor.GetComponentsInChildren<MeshRenderer>(true))
        {
            // Ignore generated outlines and TextMeshPro text meshes.
            if (candidate.gameObject.name == OutlineObjectName ||
                candidate.GetComponent<TMPro.TMP_Text>() != null)
            {
                continue;
            }

            meshes.Add(candidate);
        }

        anchorRenderers = meshes.ToArray();
    }

    /// <summary>
    /// Point the marker floats above: the top centre of the anchor's
    /// meshes, or the anchor's pivot if it has none.
    /// </summary>
    private Vector3 GetMarkerBase(Transform anchor)
    {
        bool hasBounds = false;
        Bounds bounds = default;

        foreach (Renderer mesh in anchorRenderers)
        {
            if (mesh == null || !mesh.enabled ||
                !mesh.gameObject.activeInHierarchy)
            {
                continue;
            }

            if (hasBounds)
            {
                bounds.Encapsulate(mesh.bounds);
            }
            else
            {
                bounds = mesh.bounds;
                hasBounds = true;
            }
        }

        if (!hasBounds)
            return anchor.position;

        return new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
    }

    private void UpdateMarkerTransform()
    {
        Transform anchor = markerAnchor != null ? markerAnchor : transform;

        float bob = Mathf.Sin(
            Time.time * markerBobSpeed + markerPhase
        ) * markerBobAmplitude;

        Transform marker = markerObject.transform;

        // The marker's tip sits 0.9x its size below its pivot
        // (see TutorialMarkerMesh), so lift it by that much to keep
        // the gap between tip and object accurate.
        marker.position =
            GetMarkerBase(anchor) +
            Vector3.up * (markerHeight + markerSize * 0.9f + bob);

        marker.rotation = Quaternion.Euler(
            0f,
            Time.time * markerSpinSpeed + markerPhase * Mathf.Rad2Deg,
            0f
        );

        marker.localScale = Vector3.one * markerSize;
    }
}

/// <summary>
/// Builds (once) a small downward-pointing diamond used as the
/// floating tutorial marker. Unit size; scaled by TutorialHighlight.
/// </summary>
internal static class TutorialMarkerMesh
{
    private static Mesh mesh;

    public static Mesh Get()
    {
        if (mesh != null)
            return mesh;

        const int sides = 4;
        const float radius = 0.5f;
        const float topHeight = 0.35f;
        const float bottomDepth = -0.9f;

        Vector3 top = new Vector3(0f, topHeight, 0f);
        Vector3 bottom = new Vector3(0f, bottomDepth, 0f);

        Vector3[] ring = new Vector3[sides];

        for (int i = 0; i < sides; i++)
        {
            float angle = i * Mathf.PI * 2f / sides;
            ring[i] = new Vector3(
                Mathf.Cos(angle) * radius,
                0f,
                Mathf.Sin(angle) * radius
            );
        }

        // Flat-shaded: separate vertices per triangle.
        List<Vector3> vertices = new List<Vector3>();
        List<int> triangles = new List<int>();

        for (int i = 0; i < sides; i++)
        {
            Vector3 a = ring[i];
            Vector3 b = ring[(i + 1) % sides];

            AddTriangle(vertices, triangles, top, b, a);
            AddTriangle(vertices, triangles, bottom, a, b);
        }

        mesh = new Mesh
        {
            name = "TutorialMarker"
        };

        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        return mesh;
    }

    private static void AddTriangle(
        List<Vector3> vertices,
        List<int> triangles,
        Vector3 a,
        Vector3 b,
        Vector3 c)
    {
        int start = vertices.Count;

        vertices.Add(a);
        vertices.Add(b);
        vertices.Add(c);

        triangles.Add(start);
        triangles.Add(start + 1);
        triangles.Add(start + 2);
    }
}
