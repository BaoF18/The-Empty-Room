using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

namespace TER.Items
{
    /// <summary>
    /// Reusable HDRP-compatible rare-loot beacon VFX that can be attached to any world item pickup
    /// (tickets, keys, weapons, bombs, medkits). Renders a vertical light pillar, pulsing ground halo
    /// rings, rising sparkles, a warm point light, and optional gentle levitation, or spawns a custom
    /// VFX prefab override in upright world space regardless of the item's FBX scale or rotation.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ItemDropBeaconVfx : MonoBehaviour
    {
        [Header("Visual Style & Override")]
        [SerializeField] private bool enableDropVfx = true;

        [Tooltip("Optional custom VFX prefab (ParticleSystem or VFX Graph) spawned upright at this item instead of the built-in beacon.")]
        [SerializeField] private GameObject customVfxPrefabOverride;

        [Tooltip("World-space offset applied to the VFX rig or custom VFX prefab.")]
        [SerializeField] private Vector3 vfxWorldOffset = Vector3.zero;

        [Tooltip("Multiplier applied on top of a custom VFX prefab's authored scale.")]
        [SerializeField] private Vector3 customVfxScaleMultiplier = Vector3.one;

        [SerializeField] private Color primaryBeaconColor = new Color(1.0f, 0.82f, 0.22f, 1.0f);
        [SerializeField] private Color accentSparkleColor = new Color(1.0f, 0.94f, 0.58f, 1.0f);

        [Header("Light Pillar & Ground Halo")]
        [Min(0.5f)] [SerializeField] private float pillarHeight = 2.4f;
        [Min(0.05f)] [SerializeField] private float pillarBaseRadius = 0.24f;
        [Min(0.1f)] [SerializeField] private float innerRingRadius = 0.34f;
        [Min(0.2f)] [SerializeField] private float pulseRingMaxRadius = 0.88f;
        [Min(0.4f)] [SerializeField] private float pulseCycleSeconds = 1.85f;

        [Header("Item Levitation (Disable For Physics Rigidbodies)")]
        [SerializeField] private bool enableFloatingAnimation = true;
        [Min(0f)] [SerializeField] private float hoverBaseHeight = 0.26f;
        [Min(0f)] [SerializeField] private float hoverAmplitude = 0.065f;
        [Min(0.1f)] [SerializeField] private float hoverFrequency = 2.3f;
        [SerializeField] private float spinSpeedDegreesPerSecond = 55f;

        [Header("Glow Point Light (HDRP Intensity)")]
        [SerializeField] private bool enablePointLight = true;
        [Min(0f)] [SerializeField] private float baseLightIntensity = 120f;
        [Min(0f)] [SerializeField] private float lightPulseAmplitude = 45f;
        [Min(0.5f)] [SerializeField] private float lightRange = 4.5f;

        // Shared procedural geometry and per-color cached materials minimize draw calls and GPU memory.
        private static Mesh _sharedPillarMesh;
        private static Mesh _sharedRingMesh;
        private static Texture2D _sharedPillarGradientTexture;
        private static Texture2D _sharedSparkleTexture;
        private static readonly Dictionary<Color32, Material> PillarMaterialsByColor = new Dictionary<Color32, Material>();
        private static readonly Dictionary<Color32, Material> InnerRingMaterialsByColor = new Dictionary<Color32, Material>();
        private static readonly Dictionary<Color32, Material> PulseRingMaterialsByColor = new Dictionary<Color32, Material>();
        private static readonly Dictionary<Color32, Material> SparkleMaterialsByColor = new Dictionary<Color32, Material>();
        private static MethodInfo _hdrpValidateMaterialMethod;
        private static bool _hdrpValidatorLookedUp;

        private GameObject _fallbackCustomVfxPrefab;
        private GameObject _worldVfxRig;
        private Transform _pillarTransform;
        private Transform _innerRingTransform;
        private Transform _pulseRingTransform;
        private MeshRenderer _pulseRingRenderer;
        private MaterialPropertyBlock _pulseRingPropertyBlock;
        private ParticleSystem _sparkleParticles;
        private Light _beaconLight;

        private Vector3 _groundedAnchorPosition;
        private Quaternion _initialWorldRotation;
        private float _elapsedTime;
        private float _spinAngle;
        private bool _hasCapturedAnchor;

        private static readonly int BaseColorPropertyId = Shader.PropertyToID("_BaseColor");
        private static readonly int UnlitColorPropertyId = Shader.PropertyToID("_UnlitColor");
        private static readonly int ColorPropertyId = Shader.PropertyToID("_Color");
        private static readonly int EmissiveColorPropertyId = Shader.PropertyToID("_EmissiveColor");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticAssetCaches()
        {
            _sharedPillarMesh = null;
            _sharedRingMesh = null;
            _sharedPillarGradientTexture = null;
            _sharedSparkleTexture = null;
            PillarMaterialsByColor.Clear();
            InnerRingMaterialsByColor.Clear();
            PulseRingMaterialsByColor.Clear();
            SparkleMaterialsByColor.Clear();
            _hdrpValidateMaterialMethod = null;
            _hdrpValidatorLookedUp = false;
        }

        /// <summary>
        /// Assigns an optional system-level fallback custom VFX prefab (used only when this item's
        /// own <see cref="customVfxPrefabOverride"/> is unassigned). Rebuilds the active rig if needed.
        /// </summary>
        public void SetFallbackCustomVfxPrefab(GameObject fallbackPrefab)
        {
            if (_fallbackCustomVfxPrefab == fallbackPrefab)
                return;

            _fallbackCustomVfxPrefab = fallbackPrefab;

            if (customVfxPrefabOverride == null && _worldVfxRig != null)
            {
                RebuildWorldVfxRig();
            }
        }

        private void Awake()
        {
            _initialWorldRotation = transform.rotation;
            _pulseRingPropertyBlock = new MaterialPropertyBlock();
        }

        private void OnEnable()
        {
            if (!enableDropVfx)
                return;

            CaptureGroundedAnchorIfNeeded();
            EnsureWorldVfxRigBuilt();

            if (_worldVfxRig != null)
            {
                _worldVfxRig.transform.position = ResolveRigWorldPosition();
                _worldVfxRig.SetActive(true);
            }

            TriggerSpawnSparkleBurst();
        }

        private void OnDisable()
        {
            if (_worldVfxRig != null)
            {
                _worldVfxRig.SetActive(false);
            }
        }

        private void OnDestroy()
        {
            DestroyWorldVfxRig();
        }

        private void Update()
        {
            if (!enableDropVfx)
                return;

            float deltaTime = Time.deltaTime;
            _elapsedTime += deltaTime;

            if (enableFloatingAnimation)
            {
                AnimateFloatingItem(deltaTime);
            }
            else if (_worldVfxRig != null)
            {
                // Track moving or physics-settled items smoothly when levitation is disabled.
                _groundedAnchorPosition = transform.position;
                _worldVfxRig.transform.position = ResolveRigWorldPosition();
            }

            AnimateBeaconPillar(deltaTime);
            AnimateGroundHaloRings(deltaTime);
            AnimateBeaconLight();
        }

        private void CaptureGroundedAnchorIfNeeded()
        {
            if (_hasCapturedAnchor)
                return;

            _groundedAnchorPosition = transform.position;
            _hasCapturedAnchor = true;
        }

        private void AnimateFloatingItem(float deltaTime)
        {
            float bobOffset = Mathf.Sin(_elapsedTime * hoverFrequency) * hoverAmplitude;
            transform.position = _groundedAnchorPosition + Vector3.up * (hoverBaseHeight + bobOffset);

            _spinAngle = (_spinAngle + spinSpeedDegreesPerSecond * deltaTime) % 360f;
            transform.rotation = Quaternion.Euler(0f, _spinAngle, 0f) * _initialWorldRotation;
        }

        private void AnimateBeaconPillar(float deltaTime)
        {
            if (_pillarTransform == null)
                return;

            float heightBreath = 1f + Mathf.Sin(_elapsedTime * 2.6f) * 0.08f;
            float radialPulse = 1f + Mathf.Cos(_elapsedTime * 2.1f) * 0.06f;
            _pillarTransform.localScale = new Vector3(
                pillarBaseRadius * radialPulse,
                pillarHeight * heightBreath,
                pillarBaseRadius * radialPulse);
            _pillarTransform.Rotate(Vector3.up, 22f * deltaTime, Space.Self);
        }

        private void AnimateGroundHaloRings(float deltaTime)
        {
            if (_innerRingTransform != null)
            {
                _innerRingTransform.Rotate(Vector3.up, -40f * deltaTime, Space.Self);
                float subtleBreath = 1f + Mathf.Sin(_elapsedTime * 3.2f) * 0.05f;
                float radius = innerRingRadius * subtleBreath;
                _innerRingTransform.localScale = new Vector3(radius, 1f, radius);
            }

            if (_pulseRingTransform != null && _pulseRingRenderer != null)
            {
                float normalizedCycle = (_elapsedTime % pulseCycleSeconds) / pulseCycleSeconds;
                float easedExpansion = 1f - Mathf.Pow(1f - normalizedCycle, 2.2f);
                float currentRadius = Mathf.Lerp(innerRingRadius * 0.85f, pulseRingMaxRadius, easedExpansion);
                _pulseRingTransform.localScale = new Vector3(currentRadius, 1f, currentRadius);

                float alpha = Mathf.Sin(normalizedCycle * Mathf.PI) * 0.85f;
                Color pulseColor = new Color(
                    primaryBeaconColor.r,
                    primaryBeaconColor.g,
                    primaryBeaconColor.b,
                    alpha);

                _pulseRingRenderer.GetPropertyBlock(_pulseRingPropertyBlock);
                _pulseRingPropertyBlock.SetColor(UnlitColorPropertyId, pulseColor);
                _pulseRingPropertyBlock.SetColor(BaseColorPropertyId, pulseColor);
                _pulseRingPropertyBlock.SetColor(ColorPropertyId, pulseColor);
                _pulseRingPropertyBlock.SetColor(EmissiveColorPropertyId, pulseColor * (2.2f * alpha));
                _pulseRingRenderer.SetPropertyBlock(_pulseRingPropertyBlock);
            }
        }

        private void AnimateBeaconLight()
        {
            if (_beaconLight == null)
                return;

            float pulse = Mathf.Sin(_elapsedTime * 3.0f) * lightPulseAmplitude;
            _beaconLight.intensity = Mathf.Max(0f, baseLightIntensity + pulse);
        }

        private void TriggerSpawnSparkleBurst()
        {
            if (_sparkleParticles == null)
                return;

            _sparkleParticles.Play();
            _sparkleParticles.Emit(18);
        }

        private void RebuildWorldVfxRig()
        {
            bool wasActive = isActiveAndEnabled && enableDropVfx;
            DestroyWorldVfxRig();

            if (!wasActive)
                return;

            CaptureGroundedAnchorIfNeeded();
            EnsureWorldVfxRigBuilt();
            TriggerSpawnSparkleBurst();
        }

        private void DestroyWorldVfxRig()
        {
            if (_worldVfxRig != null)
            {
                Destroy(_worldVfxRig);
                _worldVfxRig = null;
            }

            _pillarTransform = null;
            _innerRingTransform = null;
            _pulseRingTransform = null;
            _pulseRingRenderer = null;
            _sparkleParticles = null;
            _beaconLight = null;
        }

        private void EnsureWorldVfxRigBuilt()
        {
            if (_worldVfxRig != null)
                return;

            GameObject resolvedCustomPrefab = ResolveCustomVfxPrefab();
            if (resolvedCustomPrefab != null)
            {
                BuildCustomVfxOverride(resolvedCustomPrefab);
                return;
            }

            EnsureSharedProceduralMeshesAndTextures();

            _worldVfxRig = new GameObject($"ItemDropBeaconVFX_{gameObject.name}");
            _worldVfxRig.transform.position = ResolveRigWorldPosition();
            _worldVfxRig.transform.rotation = Quaternion.identity;
            _worldVfxRig.transform.localScale = Vector3.one;

            BuildLightPillar(_worldVfxRig.transform);
            BuildGroundHaloRings(_worldVfxRig.transform);
            BuildSparkleParticles(_worldVfxRig.transform);
            BuildBeaconPointLight(_worldVfxRig.transform);
        }

        private GameObject ResolveCustomVfxPrefab()
        {
            return customVfxPrefabOverride != null ? customVfxPrefabOverride : _fallbackCustomVfxPrefab;
        }

        private void BuildCustomVfxOverride(GameObject customPrefab)
        {
            _worldVfxRig = Instantiate(
                customPrefab,
                ResolveRigWorldPosition(),
                Quaternion.identity);
            _worldVfxRig.name = $"ItemDropCustomVFX_{gameObject.name}";
            _worldVfxRig.transform.localScale = Vector3.Scale(customPrefab.transform.localScale, customVfxScaleMultiplier);
        }

        private Vector3 ResolveRigWorldPosition()
        {
            return _groundedAnchorPosition + vfxWorldOffset;
        }

        private void BuildLightPillar(Transform rigRoot)
        {
            GameObject pillarObj = new GameObject("BeaconLightPillar");
            pillarObj.transform.SetParent(rigRoot, false);
            pillarObj.transform.localPosition = new Vector3(0f, 0.02f, 0f);
            pillarObj.transform.localScale = new Vector3(pillarBaseRadius, pillarHeight, pillarBaseRadius);

            MeshFilter meshFilter = pillarObj.AddComponent<MeshFilter>();
            meshFilter.sharedMesh = _sharedPillarMesh;

            MeshRenderer renderer = pillarObj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = GetOrCreatePillarMaterial(primaryBeaconColor);
            DisableLightingOverhead(renderer);

            _pillarTransform = pillarObj.transform;
        }

        private void BuildGroundHaloRings(Transform rigRoot)
        {
            GameObject innerRingObj = new GameObject("InnerHaloRing");
            innerRingObj.transform.SetParent(rigRoot, false);
            innerRingObj.transform.localPosition = new Vector3(0f, 0.025f, 0f);
            innerRingObj.transform.localScale = new Vector3(innerRingRadius, 1f, innerRingRadius);

            MeshFilter innerFilter = innerRingObj.AddComponent<MeshFilter>();
            innerFilter.sharedMesh = _sharedRingMesh;

            MeshRenderer innerRenderer = innerRingObj.AddComponent<MeshRenderer>();
            innerRenderer.sharedMaterial = GetOrCreateInnerRingMaterial(primaryBeaconColor);
            DisableLightingOverhead(innerRenderer);
            _innerRingTransform = innerRingObj.transform;

            GameObject pulseRingObj = new GameObject("ExpandingPulseRing");
            pulseRingObj.transform.SetParent(rigRoot, false);
            pulseRingObj.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            pulseRingObj.transform.localScale = new Vector3(innerRingRadius, 1f, innerRingRadius);

            MeshFilter pulseFilter = pulseRingObj.AddComponent<MeshFilter>();
            pulseFilter.sharedMesh = _sharedRingMesh;

            _pulseRingRenderer = pulseRingObj.AddComponent<MeshRenderer>();
            _pulseRingRenderer.sharedMaterial = GetOrCreatePulseRingMaterial(primaryBeaconColor);
            DisableLightingOverhead(_pulseRingRenderer);
            _pulseRingTransform = pulseRingObj.transform;
        }

        private void BuildSparkleParticles(Transform rigRoot)
        {
            GameObject sparkleObj = new GameObject("RisingSparkles");
            sparkleObj.transform.SetParent(rigRoot, false);
            sparkleObj.transform.localPosition = new Vector3(0f, 0.12f, 0f);

            ParticleSystem particles = sparkleObj.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = particles.main;
            main.loop = true;
            main.playOnAwake = false;
            main.duration = 2.0f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 2.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.45f, 1.05f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.045f, 0.11f);
            main.startColor = new ParticleSystem.MinMaxGradient(primaryBeaconColor, accentSparkleColor);
            main.maxParticles = 32;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -0.08f;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.enabled = true;
            emission.rateOverTime = 12f;

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 14f;
            shape.radius = 0.24f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            ParticleSystem.VelocityOverLifetimeModule velocity = particles.velocityOverLifetime;
            velocity.enabled = true;
            velocity.orbitalY = new ParticleSystem.MinMaxCurve(0.9f);

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = particles.colorOverLifetime;
            colorOverLifetime.enabled = true;
            Gradient fadeGradient = new Gradient();
            fadeGradient.SetKeys(
                new[]
                {
                    new GradientColorKey(accentSparkleColor, 0f),
                    new GradientColorKey(primaryBeaconColor, 0.65f),
                    new GradientColorKey(primaryBeaconColor, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(1f, 0.2f),
                    new GradientAlphaKey(0.85f, 0.7f),
                    new GradientAlphaKey(0f, 1f)
                });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(fadeGradient);

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = particles.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve(
                new Keyframe(0f, 0.2f),
                new Keyframe(0.25f, 1f),
                new Keyframe(1f, 0f));
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            ParticleSystemRenderer psRenderer = sparkleObj.GetComponent<ParticleSystemRenderer>();
            psRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            psRenderer.sharedMaterial = GetOrCreateSparkleMaterial(accentSparkleColor);
            DisableLightingOverhead(psRenderer);

            _sparkleParticles = particles;
        }

        private void BuildBeaconPointLight(Transform rigRoot)
        {
            if (!enablePointLight)
                return;

            GameObject lightObj = new GameObject("BeaconGlowLight");
            lightObj.transform.SetParent(rigRoot, false);
            lightObj.transform.localPosition = new Vector3(0f, 0.48f, 0f);

            Light glowLight = lightObj.AddComponent<Light>();
            glowLight.type = LightType.Point;
            glowLight.color = primaryBeaconColor;
            glowLight.intensity = baseLightIntensity;
            glowLight.range = lightRange;
            glowLight.shadows = LightShadows.None;

            _beaconLight = glowLight;
        }

        private static void DisableLightingOverhead(Renderer renderer)
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        private static void EnsureSharedProceduralMeshesAndTextures()
        {
            if (_sharedPillarMesh == null)
            {
                _sharedPillarMesh = CreateTaperedBeaconCylinderMesh(segments: 20, topRadiusRatio: 0.42f);
            }

            if (_sharedRingMesh == null)
            {
                _sharedRingMesh = CreateFlatHaloRingMesh(segments: 32, innerRadiusRatio: 0.82f);
            }

            if (_sharedPillarGradientTexture == null)
            {
                _sharedPillarGradientTexture = CreateVerticalBeaconGradientTexture(height: 64);
            }

            if (_sharedSparkleTexture == null)
            {
                _sharedSparkleTexture = CreateSoftRadialGlowTexture(size: 64);
            }
        }

        private static Material GetOrCreatePillarMaterial(Color color)
        {
            Color32 key = color;
            if (PillarMaterialsByColor.TryGetValue(key, out Material cached) && cached != null)
                return cached;

            Material created = CreateHdrpAdditiveMaterial(
                "ItemBeaconPillar_Mat",
                _sharedPillarGradientTexture,
                new Color(color.r, color.g, color.b, 0.52f),
                emissiveMultiplier: 2.2f);
            PillarMaterialsByColor[key] = created;
            return created;
        }

        private static Material GetOrCreateInnerRingMaterial(Color color)
        {
            Color32 key = color;
            if (InnerRingMaterialsByColor.TryGetValue(key, out Material cached) && cached != null)
                return cached;

            Material created = CreateHdrpEmissiveOpaqueMaterial(
                "ItemBeaconInnerRing_Mat",
                color,
                emissiveMultiplier: 3.0f);
            InnerRingMaterialsByColor[key] = created;
            return created;
        }

        private static Material GetOrCreatePulseRingMaterial(Color color)
        {
            Color32 key = color;
            if (PulseRingMaterialsByColor.TryGetValue(key, out Material cached) && cached != null)
                return cached;

            Material created = CreateHdrpAdditiveMaterial(
                "ItemBeaconPulseRing_Mat",
                null,
                new Color(color.r, color.g, color.b, 0.75f),
                emissiveMultiplier: 2.4f);
            PulseRingMaterialsByColor[key] = created;
            return created;
        }

        private static Material GetOrCreateSparkleMaterial(Color color)
        {
            Color32 key = color;
            if (SparkleMaterialsByColor.TryGetValue(key, out Material cached) && cached != null)
                return cached;

            Material created = CreateHdrpAdditiveMaterial(
                "ItemBeaconSparkle_Mat",
                _sharedSparkleTexture,
                color,
                emissiveMultiplier: 3.2f);
            SparkleMaterialsByColor[key] = created;
            return created;
        }

        private static Mesh CreateTaperedBeaconCylinderMesh(int segments, float topRadiusRatio)
        {
            int vertCount = (segments + 1) * 2;
            Vector3[] vertices = new Vector3[vertCount];
            Vector2[] uvs = new Vector2[vertCount];
            int[] triangles = new int[segments * 6];

            for (int i = 0; i <= segments; i++)
            {
                float u = (float)i / segments;
                float angle = u * Mathf.PI * 2f;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);

                int bottomIndex = i * 2;
                int topIndex = bottomIndex + 1;

                vertices[bottomIndex] = new Vector3(cos, 0f, sin);
                vertices[topIndex] = new Vector3(cos * topRadiusRatio, 1f, sin * topRadiusRatio);

                uvs[bottomIndex] = new Vector2(u, 0f);
                uvs[topIndex] = new Vector2(u, 1f);
            }

            int tri = 0;
            for (int i = 0; i < segments; i++)
            {
                int b0 = i * 2;
                int t0 = b0 + 1;
                int b1 = b0 + 2;
                int t1 = b0 + 3;

                triangles[tri++] = b0;
                triangles[tri++] = t0;
                triangles[tri++] = b1;

                triangles[tri++] = b1;
                triangles[tri++] = t0;
                triangles[tri++] = t1;
            }

            Mesh mesh = new Mesh
            {
                name = "ProceduralItemBeaconPillar",
                hideFlags = HideFlags.DontSave
            };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh CreateFlatHaloRingMesh(int segments, float innerRadiusRatio)
        {
            int vertCount = (segments + 1) * 2;
            Vector3[] vertices = new Vector3[vertCount];
            Vector2[] uvs = new Vector2[vertCount];
            int[] triangles = new int[segments * 6];

            for (int i = 0; i <= segments; i++)
            {
                float u = (float)i / segments;
                float angle = u * Mathf.PI * 2f;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);

                int innerIndex = i * 2;
                int outerIndex = innerIndex + 1;

                vertices[innerIndex] = new Vector3(cos * innerRadiusRatio, 0f, sin * innerRadiusRatio);
                vertices[outerIndex] = new Vector3(cos, 0f, sin);

                uvs[innerIndex] = new Vector2(u, 0f);
                uvs[outerIndex] = new Vector2(u, 1f);
            }

            int tri = 0;
            for (int i = 0; i < segments; i++)
            {
                int i0 = i * 2;
                int o0 = i0 + 1;
                int i1 = i0 + 2;
                int o1 = i0 + 3;

                triangles[tri++] = i0;
                triangles[tri++] = o1;
                triangles[tri++] = o0;

                triangles[tri++] = i0;
                triangles[tri++] = i1;
                triangles[tri++] = o1;
            }

            Mesh mesh = new Mesh
            {
                name = "ProceduralItemHaloRing",
                hideFlags = HideFlags.DontSave
            };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Texture2D CreateVerticalBeaconGradientTexture(int height)
        {
            Texture2D tex = new Texture2D(1, height, TextureFormat.RGBA32, mipChain: false)
            {
                name = "ItemBeaconGradientTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };

            Color[] pixels = new Color[height];
            for (int y = 0; y < height; y++)
            {
                float t = (float)y / (height - 1);
                float fadeIn = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.12f));
                float fadeOut = Mathf.Pow(1f - t, 1.85f);
                pixels[y] = new Color(1f, 1f, 1f, fadeIn * fadeOut);
            }

            tex.SetPixels(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return tex;
        }

        private static Texture2D CreateSoftRadialGlowTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
            {
                name = "ItemSparkleGlowTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };

            Color[] pixels = new Color[size * size];
            float center = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - center) / center;
                    float dy = (y - center) / center;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01(1f - dist);
                    alpha = alpha * alpha * alpha;
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return tex;
        }

        private static Material CreateHdrpEmissiveOpaqueMaterial(
            string materialName,
            Color baseColor,
            float emissiveMultiplier)
        {
            Shader shader =
                Shader.Find("HDRP/Lit") ??
                Shader.Find("HDRP/Unlit") ??
                Shader.Find("Universal Render Pipeline/Unlit") ??
                Shader.Find("Unlit/Color");

            Material mat = new Material(shader)
            {
                name = materialName,
                hideFlags = HideFlags.DontSave
            };

            Color hdrEmissive = baseColor * emissiveMultiplier;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_UnlitColor")) mat.SetColor("_UnlitColor", baseColor);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
            if (mat.HasProperty("_DoubleSidedEnable")) mat.SetFloat("_DoubleSidedEnable", 1f);
            if (mat.HasProperty("_CullMode")) mat.SetFloat("_CullMode", 0f);
            if (mat.HasProperty("_EmissiveColorMode")) mat.SetFloat("_EmissiveColorMode", 1f);
            if (mat.HasProperty("_UseEmissiveIntensity")) mat.SetFloat("_UseEmissiveIntensity", 0f);
            if (mat.HasProperty("_EmissiveExposureWeight")) mat.SetFloat("_EmissiveExposureWeight", 0.9f);
            if (mat.HasProperty("_EmissiveColorLDR")) mat.SetColor("_EmissiveColorLDR", baseColor);
            if (mat.HasProperty("_EmissiveColor")) mat.SetColor("_EmissiveColor", hdrEmissive);

            TryValidateHdrpMaterial(mat);
            return mat;
        }

        private static Material CreateHdrpAdditiveMaterial(
            string materialName,
            Texture2D colorMap,
            Color tintColor,
            float emissiveMultiplier)
        {
            Shader shader =
                Shader.Find("HDRP/Unlit") ??
                Shader.Find("Universal Render Pipeline/Particles/Unlit") ??
                Shader.Find("Particles/Standard Unlit") ??
                Shader.Find("Sprites/Default");

            Material mat = new Material(shader)
            {
                name = materialName,
                hideFlags = HideFlags.DontSave
            };

            if (colorMap != null)
            {
                if (mat.HasProperty("_UnlitColorMap")) mat.SetTexture("_UnlitColorMap", colorMap);
                if (mat.HasProperty("_BaseColorMap")) mat.SetTexture("_BaseColorMap", colorMap);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", colorMap);
            }

            if (mat.HasProperty("_UnlitColor")) mat.SetColor("_UnlitColor", tintColor);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tintColor);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", tintColor);

            if (mat.HasProperty("_SurfaceType")) mat.SetFloat("_SurfaceType", 1f);
            if (mat.HasProperty("_BlendMode")) mat.SetFloat("_BlendMode", 1f);
            if (mat.HasProperty("_AlphaCutoffEnable")) mat.SetFloat("_AlphaCutoffEnable", 0f);
            if (mat.HasProperty("_TransparentZWrite")) mat.SetFloat("_TransparentZWrite", 0f);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            if (mat.HasProperty("_DoubleSidedEnable")) mat.SetFloat("_DoubleSidedEnable", 1f);
            if (mat.HasProperty("_CullMode")) mat.SetFloat("_CullMode", 0f);
            if (mat.HasProperty("_CullModeForward")) mat.SetFloat("_CullModeForward", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.One);
            if (mat.HasProperty("_AlphaSrcBlend")) mat.SetFloat("_AlphaSrcBlend", (float)BlendMode.One);
            if (mat.HasProperty("_AlphaDstBlend")) mat.SetFloat("_AlphaDstBlend", (float)BlendMode.One);

            if (mat.HasProperty("_EmissiveColorMode")) mat.SetFloat("_EmissiveColorMode", 1f);
            if (mat.HasProperty("_UseEmissiveIntensity")) mat.SetFloat("_UseEmissiveIntensity", 0f);
            if (mat.HasProperty("_EmissiveExposureWeight")) mat.SetFloat("_EmissiveExposureWeight", 0.9f);
            if (mat.HasProperty("_EmissiveColorLDR")) mat.SetColor("_EmissiveColorLDR", tintColor);
            if (mat.HasProperty("_EmissiveColor")) mat.SetColor("_EmissiveColor", tintColor * emissiveMultiplier);

            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.EnableKeyword("_BLENDMODE_ADD");
            mat.EnableKeyword("_DOUBLESIDED_ON");
            mat.renderQueue = (int)RenderQueue.Transparent;

            TryValidateHdrpMaterial(mat);
            return mat;
        }

        private static void TryValidateHdrpMaterial(Material material)
        {
            if (material == null)
                return;

            if (!_hdrpValidatorLookedUp)
            {
                _hdrpValidatorLookedUp = true;
                Type hdMaterialType = Type.GetType(
                    "UnityEngine.Rendering.HighDefinition.HDMaterial, Unity.RenderPipelines.HighDefinition.Runtime");
                if (hdMaterialType != null)
                {
                    _hdrpValidateMaterialMethod = hdMaterialType.GetMethod(
                        "ValidateMaterial",
                        BindingFlags.Public | BindingFlags.Static,
                        null,
                        new[] { typeof(Material) },
                        null);
                }
            }

            if (_hdrpValidateMaterialMethod != null)
            {
                try
                {
                    _hdrpValidateMaterialMethod.Invoke(null, new object[] { material });
                }
                catch
                {
                    // Safe fallback: manually assigned HDRP properties remain intact.
                }
            }
        }
    }
}
