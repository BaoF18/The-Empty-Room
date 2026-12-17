using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace TER.Player.Character
{
    /// <summary>
    /// Hybrid character showcase renderer for CanvasChar and CanvasMain.
    /// Plays transparent WebM VideoClips when available on CharacterDefinition, and seamlessly falls back
    /// to an isolated offscreen 3D Studio Camera rendering visualPrefab with Standing Idle animation.
    /// Also generates cached headshot thumbnails for selector cards lacking manual sprites.
    /// </summary>
    public class CharSelectPreviewRenderer : MonoBehaviour
    {
        [Header("Primary Preview Target (CanvasChar)")]
        [SerializeField] private RawImage previewRawImage;
        [SerializeField] private VideoPlayer previewVideoPlayer;
        [SerializeField] private RenderTexture sharedVideoRenderTexture;

        [Header("3D Studio Fallback Settings")]
        [Tooltip("When true, uses CharacterDefinition.previewVideo if assigned and falls back to 3D visualPrefab otherwise. When false, always renders the live 3D visualPrefab.")]
        [SerializeField] private bool preferVideoPreview = true;
        [SerializeField] private RuntimeAnimatorController idleAnimatorController;
        [SerializeField] private Vector3 studioOrigin = new Vector3(0f, -120f, 0f);
        [SerializeField] private Vector2Int studioTextureSize = new Vector2Int(640, 720);
        [SerializeField] private float modelYawAngle = 180f;
        [SerializeField] private float cameraFieldOfView = 28f;
        [SerializeField] private float framingPadding = 1.18f;

        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int IsGroundedHash = Animator.StringToHash("IsGrounded");
        private static readonly int IsCrouchingHash = Animator.StringToHash("IsCrouching");

        private GameObject _studioRoot;
        private Transform _modelAnchor;
        private Camera _studioCamera;
        private GameObject _backdropQuad;
        private RenderTexture _studioRenderTexture;
        private Material _chromaKeyMaterial;
        private Material _backdropMaterial;
        private GameObject _activeModel;
        private string _activeModelId = string.Empty;
        private bool _renderingForExternalTarget;
        private readonly Dictionary<string, Texture2D> _cachedThumbnails = new Dictionary<string, Texture2D>(System.StringComparer.OrdinalIgnoreCase);

        public void ConfigureTarget(RawImage rawImage, VideoPlayer videoPlayer, RenderTexture videoRt = null)
        {
            if (rawImage != null) previewRawImage = rawImage;
            if (videoPlayer != null) previewVideoPlayer = videoPlayer;
            if (videoRt != null) sharedVideoRenderTexture = videoRt;
            else if (sharedVideoRenderTexture == null && previewVideoPlayer != null)
            {
                sharedVideoRenderTexture = previewVideoPlayer.targetTexture;
            }
        }

        /// <summary>
        /// Displays the requested character on the configured RawImage (video or live 3D visualPrefab).
        /// Always cleans up the previous 3D model before spawning a new one to prevent overlap or leaks.
        /// </summary>
        public void ShowCharacter(CharacterDefinition definition, Texture fallbackRemoteTexture = null)
        {
            _renderingForExternalTarget = false;
            if (previewRawImage == null)
            {
                return;
            }

            if (definition == null)
            {
                StopVideo();
                DisableStudioCamera();
                if (fallbackRemoteTexture != null)
                {
                    previewRawImage.material = null;
                    previewRawImage.texture = fallbackRemoteTexture;
                    previewRawImage.enabled = true;
                }
                return;
            }

            // 1. Prefer transparent WebM clip when configured and enabled.
            if (preferVideoPreview && definition.previewVideo != null && previewVideoPlayer != null)
            {
                DisableStudioCamera();
                ClearActiveModel();

                RenderTexture targetRt = sharedVideoRenderTexture != null
                    ? sharedVideoRenderTexture
                    : previewVideoPlayer.targetTexture;

                previewVideoPlayer.Stop();
                previewVideoPlayer.renderMode = VideoRenderMode.RenderTexture;
                previewVideoPlayer.targetTexture = targetRt;
                previewVideoPlayer.isLooping = true;
                previewVideoPlayer.clip = definition.previewVideo;
                previewVideoPlayer.Play();

                previewRawImage.material = null;
                previewRawImage.texture = targetRt;
                previewRawImage.enabled = true;
                return;
            }

            // 2. Fallback to live 3D visualPrefab inside the isolated offscreen Studio Stage.
            StopVideo();

            if (definition.visualPrefab != null)
            {
                EnsureStudioCreated();
                SpawnStudioModel(definition, forceRespawn: false);
                FrameCameraToActiveModel(headshotOnly: false);

                _studioCamera.targetTexture = _studioRenderTexture;
                _studioCamera.enabled = true;

                previewRawImage.material = _chromaKeyMaterial;
                previewRawImage.texture = _studioRenderTexture;
                previewRawImage.enabled = true;
                return;
            }

            // 3. Last-resort remote image fallback for store-only skins without local prefab yet.
            DisableStudioCamera();
            ClearActiveModel();
            if (fallbackRemoteTexture != null)
            {
                previewRawImage.material = null;
                previewRawImage.texture = fallbackRemoteTexture;
                previewRawImage.enabled = true;
            }
        }

        /// <summary>
        /// Renders a one-shot portrait snapshot of the character's 3D visualPrefab for vertical selector cards.
        /// Cached per characterId and disposed automatically on destroy.
        /// </summary>
        public Texture2D GetOrCapturePortrait(CharacterDefinition definition, int width = 160, int height = 220)
        {
            if (definition == null || definition.visualPrefab == null)
            {
                return null;
            }

            string key = string.IsNullOrWhiteSpace(definition.characterId) ? definition.name : definition.characterId.Trim();
            if (_cachedThumbnails.TryGetValue(key, out Texture2D cached) && cached != null)
            {
                return cached;
            }

            EnsureStudioCreated();

            // Preserve any currently displayed model so portrait capture never disrupts the active showcase.
            GameObject previousModel = _activeModel;
            string previousId = _activeModelId;
            bool wasStudioCameraEnabled = _studioCamera != null && _studioCamera.enabled;
            Vector3 previousCamPos = _studioCamera.transform.position;
            Quaternion previousCamRot = _studioCamera.transform.rotation;

            if (previousModel != null)
            {
                previousModel.SetActive(false);
            }

            _activeModel = null;
            _activeModelId = string.Empty;

            RenderTexture tempRt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            Texture2D portrait = null;

            try
            {
                SpawnStudioModel(definition, forceRespawn: true);
                FrameCameraToActiveModel(headshotOnly: true);

                _studioCamera.targetTexture = tempRt;
                _studioCamera.enabled = true;
                _studioCamera.Render();

                RenderTexture prevActive = RenderTexture.active;
                RenderTexture.active = tempRt;

                portrait = new Texture2D(width, height, TextureFormat.RGBA32, false);
                portrait.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                StripGreenChromaForCard(portrait);
                portrait.Apply(false, true);

                RenderTexture.active = prevActive;
                _cachedThumbnails[key] = portrait;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[CharSelectPreviewRenderer] Portrait capture failed for '{key}': {ex.Message}", this);
            }
            finally
            {
                if (_activeModel != null)
                {
                    Destroy(_activeModel);
                    _activeModel = null;
                }

                RenderTexture.ReleaseTemporary(tempRt);

                // Restore prior showcase state.
                _activeModel = previousModel;
                _activeModelId = previousId;
                if (_activeModel != null)
                {
                    _activeModel.SetActive(true);
                }

                if (_studioCamera != null)
                {
                    _studioCamera.targetTexture = _studioRenderTexture;
                    _studioCamera.transform.SetPositionAndRotation(previousCamPos, previousCamRot);
                    _studioCamera.enabled = wasStudioCameraEnabled;
                }
            }

            return portrait;
        }

        /// <summary>
        /// Stops video playback and disables the offscreen 3D studio camera when the canvas is hidden.
        /// </summary>
        public void SuspendPreview()
        {
            StopVideo();
            if (!_renderingForExternalTarget)
            {
                DisableStudioCamera();
            }
        }

        /// <summary>
        /// Updates an external RawImage + VideoPlayer (such as CanvasMain's CharacterPreview) so both screens
        /// stay in sync with the equipped character without fighting over RT_Kane.
        /// </summary>
        public void ApplyToExternalPreview(RawImage externalRawImage, VideoPlayer externalVideoPlayer, CharacterDefinition definition)
        {
            if (externalRawImage == null || definition == null)
            {
                return;
            }

            StopVideo();

            if (preferVideoPreview && definition.previewVideo != null && externalVideoPlayer != null)
            {
                _renderingForExternalTarget = false;
                DisableStudioCamera();

                RenderTexture targetRt = sharedVideoRenderTexture != null
                    ? sharedVideoRenderTexture
                    : externalVideoPlayer.targetTexture;

                externalVideoPlayer.Stop();
                externalVideoPlayer.renderMode = VideoRenderMode.RenderTexture;
                externalVideoPlayer.targetTexture = targetRt;
                externalVideoPlayer.isLooping = true;
                externalVideoPlayer.clip = definition.previewVideo;
                externalVideoPlayer.Play();

                externalRawImage.material = null;
                externalRawImage.texture = targetRt;
                return;
            }

            if (externalVideoPlayer != null && externalVideoPlayer.isPlaying)
            {
                externalVideoPlayer.Stop();
            }

            if (definition.visualPrefab != null)
            {
                _renderingForExternalTarget = true;
                EnsureStudioCreated();
                SpawnStudioModel(definition, forceRespawn: false);
                FrameCameraToActiveModel(headshotOnly: false);

                _studioCamera.targetTexture = _studioRenderTexture;
                _studioCamera.enabled = true;

                externalRawImage.material = _chromaKeyMaterial;
                externalRawImage.texture = _studioRenderTexture;
            }
        }

        private void OnDisable()
        {
            SuspendPreview();
        }

        private void OnDestroy()
        {
            ClearActiveModel();

            if (_studioRenderTexture != null)
            {
                _studioRenderTexture.Release();
                Destroy(_studioRenderTexture);
                _studioRenderTexture = null;
            }

            if (_chromaKeyMaterial != null)
            {
                Destroy(_chromaKeyMaterial);
                _chromaKeyMaterial = null;
            }

            if (_backdropMaterial != null)
            {
                Destroy(_backdropMaterial);
                _backdropMaterial = null;
            }

            foreach (KeyValuePair<string, Texture2D> pair in _cachedThumbnails)
            {
                if (pair.Value != null)
                {
                    Destroy(pair.Value);
                }
            }
            _cachedThumbnails.Clear();

            if (_studioRoot != null)
            {
                Destroy(_studioRoot);
                _studioRoot = null;
            }
        }

        private void StopVideo()
        {
            if (previewVideoPlayer != null && previewVideoPlayer.isPlaying)
            {
                previewVideoPlayer.Stop();
            }
        }

        private void DisableStudioCamera()
        {
            if (_studioCamera != null)
            {
                _studioCamera.enabled = false;
            }
        }

        private void ClearActiveModel()
        {
            if (_activeModel != null)
            {
                Destroy(_activeModel);
                _activeModel = null;
            }

            _activeModelId = string.Empty;
        }

        private void EnsureStudioCreated()
        {
            if (_studioRoot != null)
            {
                return;
            }

            _studioRoot = new GameObject("CharSelect_3DPreviewStudio");
            _studioRoot.transform.position = studioOrigin;

            GameObject anchorObj = new GameObject("ModelAnchor");
            anchorObj.transform.SetParent(_studioRoot.transform, false);
            anchorObj.transform.localPosition = Vector3.zero;
            anchorObj.transform.localRotation = Quaternion.Euler(0f, modelYawAngle, 0f);
            _modelAnchor = anchorObj.transform;

            // Offscreen camera rendering character + unlit chroma backdrop into RenderTexture.
            GameObject camObj = new GameObject("StudioCamera");
            camObj.transform.SetParent(_studioRoot.transform, false);
            _studioCamera = camObj.AddComponent<Camera>();
            _studioCamera.clearFlags = CameraClearFlags.SolidColor;
            _studioCamera.backgroundColor = new Color(0f, 1f, 0f, 0f);
            _studioCamera.fieldOfView = cameraFieldOfView;
            _studioCamera.nearClipPlane = 0.05f;
            _studioCamera.farClipPlane = 30f;
            _studioCamera.depth = -100f;
            _studioCamera.enabled = false;

            // Pure unlit chroma-green backdrop ensures clean cutout even when HDRP global sky/fog is active.
            _backdropQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            _backdropQuad.name = "ChromaBackdrop";
            _backdropQuad.transform.SetParent(camObj.transform, false);
            _backdropQuad.transform.localPosition = new Vector3(0f, 0f, 12f);
            _backdropQuad.transform.localRotation = Quaternion.identity;
            _backdropQuad.transform.localScale = new Vector3(16f, 16f, 1f);
            Collider quadCollider = _backdropQuad.GetComponent<Collider>();
            if (quadCollider != null) Destroy(quadCollider);

            Shader unlitShader = Shader.Find("HDRP/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default");
            if (unlitShader != null)
            {
                _backdropMaterial = new Material(unlitShader);
                _backdropMaterial.color = new Color(0f, 1f, 0f, 1f);
                if (_backdropMaterial.HasProperty("_UnlitColor"))
                {
                    _backdropMaterial.SetColor("_UnlitColor", new Color(0f, 1f, 0f, 1f));
                }

                Renderer quadRenderer = _backdropQuad.GetComponent<Renderer>();
                if (quadRenderer != null)
                {
                    quadRenderer.sharedMaterial = _backdropMaterial;
                    quadRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    quadRenderer.receiveShadows = false;
                }
            }

            // Local studio key + fill lights for crisp character readability regardless of scene light angle.
            CreateStudioLight("StudioKeyLight", new Vector3(1.8f, 2.4f, -2.5f), new Color(1f, 0.98f, 0.95f), 2.5f, 12f);
            CreateStudioLight("StudioFillLight", new Vector3(-2.0f, 1.4f, -1.8f), new Color(0.85f, 0.90f, 1f), 1.4f, 12f);

            int rtWidth = Mathf.Max(256, studioTextureSize.x);
            int rtHeight = Mathf.Max(256, studioTextureSize.y);
            _studioRenderTexture = new RenderTexture(rtWidth, rtHeight, 24, RenderTextureFormat.ARGB32)
            {
                name = "RT_CharSelect3DStudio",
                antiAliasing = 2
            };
            _studioRenderTexture.Create();

            Shader keyShader = Shader.Find("TER/UI/ChromaKeyRawImage");
            if (keyShader != null)
            {
                _chromaKeyMaterial = new Material(keyShader);
            }
        }

        private void CreateStudioLight(string lightName, Vector3 localPos, Color color, float intensity, float range)
        {
            GameObject lightObj = new GameObject(lightName);
            lightObj.transform.SetParent(_studioRoot.transform, false);
            lightObj.transform.localPosition = localPos;
            Light l = lightObj.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
        }

        private void SpawnStudioModel(CharacterDefinition definition, bool forceRespawn)
        {
            string targetId = string.IsNullOrWhiteSpace(definition.characterId) ? definition.name : definition.characterId.Trim();
            if (!forceRespawn && _activeModel != null && string.Equals(_activeModelId, targetId, System.StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            ClearActiveModel();

            GameObject instance = Instantiate(definition.visualPrefab, _modelAnchor);
            instance.name = $"Preview_{targetId}";
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            float scale = definition.visualScale > 0f ? definition.visualScale : 1f;
            instance.transform.localScale = definition.visualPrefab.transform.localScale * scale;

            // Strip any accidental cameras, audio listeners, or colliders from preview models.
            foreach (Camera cam in instance.GetComponentsInChildren<Camera>(true)) Destroy(cam);
            foreach (AudioListener listener in instance.GetComponentsInChildren<AudioListener>(true)) Destroy(listener);
            foreach (Collider col in instance.GetComponentsInChildren<Collider>(true)) col.enabled = false;

            // Bind Humanoid Idle Animator so the preview stands naturally instead of T-posing.
            Animator animator = instance.GetComponent<Animator>();
            if (animator == null)
            {
                animator = instance.AddComponent<Animator>();
            }

            foreach (Animator childAnim in instance.GetComponentsInChildren<Animator>(true))
            {
                if (childAnim != animator) childAnim.enabled = false;
            }

            if (definition.humanoidAvatar != null)
            {
                animator.avatar = definition.humanoidAvatar;
            }

            if (idleAnimatorController != null)
            {
                animator.runtimeAnimatorController = idleAnimatorController;
            }

            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.Rebind();
            TrySetAnimatorDefaults(animator);
            animator.Update(0.05f);

            _activeModel = instance;
            _activeModelId = targetId;
        }

        private static void TrySetAnimatorDefaults(Animator animator)
        {
            if (animator == null || animator.runtimeAnimatorController == null)
            {
                return;
            }

            AnimatorControllerParameter[] parameters = animator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                AnimatorControllerParameter p = parameters[i];
                if (p.nameHash == SpeedHash && p.type == AnimatorControllerParameterType.Float)
                    animator.SetFloat(SpeedHash, 0f);
                else if (p.nameHash == IsGroundedHash && p.type == AnimatorControllerParameterType.Bool)
                    animator.SetBool(IsGroundedHash, true);
                else if (p.nameHash == IsCrouchingHash && p.type == AnimatorControllerParameterType.Bool)
                    animator.SetBool(IsCrouchingHash, false);
            }
        }

        private void FrameCameraToActiveModel(bool headshotOnly)
        {
            if (_studioCamera == null || _activeModel == null)
            {
                return;
            }

            Renderer[] renderers = _activeModel.GetComponentsInChildren<Renderer>(true);
            Bounds bounds = new Bounds(_modelAnchor.position + Vector3.up * 0.9f, new Vector3(0.6f, 1.8f, 0.6f));
            bool hasBounds = false;

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null || !r.enabled) continue;
                if (!hasBounds)
                {
                    bounds = r.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(r.bounds);
                }
            }

            float targetHeight = headshotOnly ? bounds.size.y * 0.42f : bounds.size.y * framingPadding;
            float targetCenterY = headshotOnly ? bounds.max.y - bounds.size.y * 0.22f : bounds.center.y;
            Vector3 lookTarget = new Vector3(bounds.center.x, targetCenterY, bounds.center.z);

            float halfFovRad = _studioCamera.fieldOfView * 0.5f * Mathf.Deg2Rad;
            float distance = Mathf.Max(1.2f, (targetHeight * 0.5f) / Mathf.Tan(halfFovRad));

            _studioCamera.transform.position = lookTarget + new Vector3(0f, headshotOnly ? 0.02f : 0.05f, -distance);
            _studioCamera.transform.LookAt(lookTarget, Vector3.up);
        }

        private static void StripGreenChromaForCard(Texture2D texture)
        {
            Color32[] pixels = texture.GetPixels32();
            Color32 cardBg = new Color32(18, 18, 18, 255);

            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 p = pixels[i];
                int maxRB = p.r > p.b ? p.r : p.b;
                int greenDominance = p.g - maxRB;

                if (greenDominance > 36)
                {
                    pixels[i] = cardBg;
                }
                else if (greenDominance > 14)
                {
                    float t = (greenDominance - 14f) / 22f;
                    byte r = (byte)Mathf.Lerp(p.r, cardBg.r, t);
                    byte g = (byte)Mathf.Lerp(Mathf.Min(p.g, maxRB), cardBg.g, t);
                    byte b = (byte)Mathf.Lerp(p.b, cardBg.b, t);
                    pixels[i] = new Color32(r, g, b, 255);
                }
            }

            texture.SetPixels32(pixels);
        }
    }
}
