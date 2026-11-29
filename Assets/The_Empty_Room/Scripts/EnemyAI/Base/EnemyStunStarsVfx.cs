using UnityEngine;
using UnityEngine.Rendering;

namespace TER.EnemyAI.Base
{
    /// <summary>
    /// Lightweight procedural 3D spinning stars halo displayed above a stunned enemy's head.
    /// Lives on its own child GameObject so it animates on both Server/Single-player and Clients
    /// (even when EnemyBase is disabled on network Clients) and incurs zero Update cost while inactive.
    /// </summary>
    public sealed class EnemyStunStarsVfx : MonoBehaviour
    {
        private static Mesh sharedStarMesh;
        private static Material sharedStarMaterial;

        private const int StarPoints = 5;
        private const float StarOuterRadius = 0.095f;
        private const float StarInnerRadius = 0.042f;
        private const float StarHalfDepth = 0.026f;

        private Transform ownerRoot;
        private Transform headBone;
        private float headOffset = 0.35f;
        private float fallbackHeight = 2.0f;
        private float orbitRadius = 0.38f;
        private float orbitSpeed = 200f;
        private float selfSpinSpeed = 260f;
        private float bobAmplitude = 0.035f;
        private float bobFrequency = 5.5f;
        private float haloTiltDegrees = 10f;

        private Transform[] starTransforms;
        private float[] starPhaseOffsets;
        private float orbitAngle;
        private float elapsedTime;
        private bool isInitialized;

        /// <summary>
        /// Initializes the orbiting stars hierarchy around the target enemy's head.
        /// </summary>
        public void Initialize(
            Transform owner,
            Transform trackedHeadBone,
            float headHeightOffset,
            float rootFallbackHeight,
            int starCount,
            float radius)
        {
            ownerRoot = owner;
            headBone = trackedHeadBone;
            headOffset = headHeightOffset;
            fallbackHeight = rootFallbackHeight;
            orbitRadius = Mathf.Max(0.15f, radius);

            if (isInitialized)
            {
                SnapToAnchor();
                return;
            }

            isInitialized = true;
            int count = Mathf.Clamp(starCount, 2, 8);

            EnsureSharedAssets();

            starTransforms = new Transform[count];
            starPhaseOffsets = new float[count];

            float angleStep = 360f / count;
            for (int i = 0; i < count; i++)
            {
                GameObject starObj = new GameObject($"StunStar_{i}");
                starObj.transform.SetParent(transform, false);

                MeshFilter mf = starObj.AddComponent<MeshFilter>();
                mf.sharedMesh = sharedStarMesh;

                MeshRenderer mr = starObj.AddComponent<MeshRenderer>();
                mr.sharedMaterial = sharedStarMaterial;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.lightProbeUsage = LightProbeUsage.Off;
                mr.reflectionProbeUsage = ReflectionProbeUsage.Off;

                starTransforms[i] = starObj.transform;
                starPhaseOffsets[i] = (i * Mathf.PI * 2f) / count;

                float rad = (i * angleStep) * Mathf.Deg2Rad;
                starObj.transform.localPosition = new Vector3(
                    Mathf.Cos(rad) * orbitRadius,
                    0f,
                    Mathf.Sin(rad) * orbitRadius);
            }

            SnapToAnchor();
        }

        /// <summary>
        /// Updates the tracked head bone reference if the Animator was initialized after creation.
        /// </summary>
        public void SetTrackedHeadBone(Transform trackedHeadBone)
        {
            if (trackedHeadBone != null)
            {
                headBone = trackedHeadBone;
            }
        }

        private void OnEnable()
        {
            elapsedTime = 0f;
            if (isInitialized)
            {
                SnapToAnchor();
            }
        }

        private void LateUpdate()
        {
            if (!isInitialized || ownerRoot == null) return;

            float dt = Time.deltaTime;
            elapsedTime += dt;
            orbitAngle = (orbitAngle + orbitSpeed * dt) % 360f;

            // Keep the halo upright in world space above the enemy's head even if the head bone tilts or nods.
            Vector3 anchorPos = GetAnchorWorldPosition();
            transform.position = anchorPos;

            float tiltX = Mathf.Sin(elapsedTime * 2.2f) * haloTiltDegrees;
            float tiltZ = Mathf.Cos(elapsedTime * 2.2f) * haloTiltDegrees;
            transform.rotation = Quaternion.Euler(tiltX, orbitAngle, tiltZ);

            if (starTransforms == null) return;

            int count = starTransforms.Length;
            float angleStepRad = (Mathf.PI * 2f) / count;
            float selfSpinY = elapsedTime * selfSpinSpeed;

            for (int i = 0; i < count; i++)
            {
                Transform star = starTransforms[i];
                if (star == null) continue;

                float rad = i * angleStepRad;
                float bobY = Mathf.Sin(elapsedTime * bobFrequency + starPhaseOffsets[i]) * bobAmplitude;

                star.localPosition = new Vector3(
                    Mathf.Cos(rad) * orbitRadius,
                    bobY,
                    Mathf.Sin(rad) * orbitRadius);

                star.localRotation = Quaternion.Euler(0f, selfSpinY + (i * 45f), 0f);
            }
        }

        private void SnapToAnchor()
        {
            if (ownerRoot == null) return;
            transform.position = GetAnchorWorldPosition();
            transform.rotation = Quaternion.Euler(0f, orbitAngle, 0f);
        }

        private Vector3 GetAnchorWorldPosition()
        {
            if (headBone != null)
            {
                return headBone.position + Vector3.up * headOffset;
            }

            return ownerRoot.position + Vector3.up * fallbackHeight;
        }

        private static void EnsureSharedAssets()
        {
            if (sharedStarMesh == null)
            {
                sharedStarMesh = CreateFacetedStarMesh(StarPoints, StarOuterRadius, StarInnerRadius, StarHalfDepth);
            }

            if (sharedStarMaterial == null)
            {
                sharedStarMaterial = CreateEmissiveGoldMaterial();
            }
        }

        /// <summary>
        /// Generates a crisp, flat-shaded 3D 5-pointed star mesh with both front and back beveled faces.
        /// </summary>
        private static Mesh CreateFacetedStarMesh(int points, float outerRadius, float innerRadius, float halfDepth)
        {
            int ringVertexCount = points * 2;
            Vector3[] ring = new Vector3[ringVertexCount];

            // Arrange vertices counter-clockwise in XY starting at 12 o'clock (+Y).
            for (int i = 0; i < ringVertexCount; i++)
            {
                float angleDeg = 90f + (i * (360f / ringVertexCount));
                float angleRad = angleDeg * Mathf.Deg2Rad;
                float r = (i % 2 == 0) ? outerRadius : innerRadius;
                ring[i] = new Vector3(Mathf.Cos(angleRad) * r, Mathf.Sin(angleRad) * r, 0f);
            }

            Vector3 frontApex = new Vector3(0f, 0f, halfDepth);
            Vector3 backApex = new Vector3(0f, 0f, -halfDepth);

            // Duplicate vertices per triangle so RecalculateNormals produces crisp faceted edges.
            int triCount = ringVertexCount * 2;
            Vector3[] vertices = new Vector3[triCount * 3];
            int[] triangles = new int[triCount * 3];

            int v = 0;
            for (int i = 0; i < ringVertexCount; i++)
            {
                int next = (i + 1) % ringVertexCount;

                // Front (+Z) facet
                vertices[v] = frontApex;
                vertices[v + 1] = ring[i];
                vertices[v + 2] = ring[next];
                triangles[v] = v;
                triangles[v + 1] = v + 1;
                triangles[v + 2] = v + 2;
                v += 3;

                // Back (-Z) facet
                vertices[v] = backApex;
                vertices[v + 1] = ring[next];
                vertices[v + 2] = ring[i];
                triangles[v] = v;
                triangles[v + 1] = v + 1;
                triangles[v + 2] = v + 2;
                v += 3;
            }

            Mesh mesh = new Mesh
            {
                name = "ProceduralStunStar3D",
                hideFlags = HideFlags.DontSave
            };
            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Creates a shared HDRP-compatible emissive golden-yellow material with automatic exposure weight
        /// so the stun stars remain bright and readable in both dark corridors and lit rooms.
        /// </summary>
        private static Material CreateEmissiveGoldMaterial()
        {
            Shader shader =
                Shader.Find("HDRP/Lit") ??
                Shader.Find("HDRP/Unlit") ??
                Shader.Find("Universal Render Pipeline/Unlit") ??
                Shader.Find("Unlit/Color") ??
                Shader.Find("Sprites/Default");

            Material mat = new Material(shader)
            {
                name = "ProceduralStunStarGold_Mat",
                hideFlags = HideFlags.DontSave
            };

            Color goldBase = new Color(1.0f, 0.84f, 0.14f, 1.0f);
            Color goldEmissiveHdr = new Color(1.0f, 0.78f, 0.10f, 1.0f) * 2.6f;

            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", goldBase);
            if (mat.HasProperty("_UnlitColor")) mat.SetColor("_UnlitColor", goldBase);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", goldBase);

            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.35f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.75f);

            if (mat.HasProperty("_EmissiveColorMode")) mat.SetFloat("_EmissiveColorMode", 1f);
            if (mat.HasProperty("_UseEmissiveIntensity")) mat.SetFloat("_UseEmissiveIntensity", 0f);
            if (mat.HasProperty("_EmissiveExposureWeight")) mat.SetFloat("_EmissiveExposureWeight", 0.9f);
            if (mat.HasProperty("_EmissiveColorLDR")) mat.SetColor("_EmissiveColorLDR", goldBase);
            if (mat.HasProperty("_EmissiveColor")) mat.SetColor("_EmissiveColor", goldEmissiveHdr);

            return mat;
        }
    }
}
