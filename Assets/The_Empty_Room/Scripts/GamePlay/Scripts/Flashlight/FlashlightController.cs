using TER.Interaction;
using TER.Items;
using TER.Player.Input;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TER.Flashlight
{
    public class FlashlightController : MonoBehaviour
    {
        public const string DefaultItemId = "flashlight";

        private static FlashlightController _local;
        public static FlashlightController Local
        {
            get
            {
                if (_local != null && !_local.isRemote && _local.gameObject.activeInHierarchy)
                    return _local;

                var all = FindObjectsByType<FlashlightController>(FindObjectsSortMode.None);
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] != null && all[i].IsLocalOwner() && all[i].gameObject.activeInHierarchy)
                    {
                        _local = all[i];
                        return _local;
                    }
                }
                return _local;
            }
            private set => _local = value;
        }

        public bool IsLocalOwner()
        {
            if (isRemote) return false;
            var netObj = GetComponent<Unity.Netcode.NetworkObject>();
            if (netObj != null && Unity.Netcode.NetworkManager.Singleton != null && Unity.Netcode.NetworkManager.Singleton.IsListening)
            {
                return netObj.IsOwner;
            }
            return true;
        }

        [Header("Beam")]
        [SerializeField] private Light spotLight;
        [SerializeField] private Transform beamOrigin;
        [SerializeField] private float range = 18f;
        [SerializeField] private float spotAngle = 35f;
        [SerializeField] private float intensity = 4.5f;

        [Header("Item")]
        [Tooltip("Phải chọn đúng item trên hotbar mới bật được. Trống = DefaultItemId.")]
        [SerializeField] private string requiredItemId = DefaultItemId;
        [SerializeField] private bool mustHoldItem = true;

        [Header("Battery")]
        [SerializeField] private float maxCharge = 100f;
        [SerializeField] private float drainPerSecond = 8f;
        [SerializeField] private float minChargeToTurnOn = 4f;

        [Header("HUD")]
        [SerializeField] private GameObject hudRoot;
        [SerializeField] private Slider chargeSlider;
        [SerializeField] private TMP_Text tmpCharge;
        [SerializeField] private Text uiCharge;
        [SerializeField] private bool createDefaultHud = true;
        [Header("Audio SFX")]
        [SerializeField] private AudioSource sfxSource;
        [SerializeField] private AudioClip clickClip;

        private PlayerInputReader inputReader;
        private TER.TDKHOA.Items.Inventory hotbar;
        private bool isOn;
        private float charge;
        private bool isRemote;

        public bool IsOn => isOn && HasCharge && IsAllowedToShine;
        public bool IsBeamActiveForServer => isRemote ? isOn : IsOn;
        public bool HasCharge => charge > 0.01f;
        public float Charge => charge;
        public float MaxCharge => maxCharge;
        public float ChargeNormalized => maxCharge <= 0.01f ? 0f : Mathf.Clamp01(charge / maxCharge);
        public float Range => range;
        public float SpotAngle => spotAngle;
        public Transform Origin => beamOrigin != null ? beamOrigin : transform;

        public bool IsAllowedToShine
        {
            get
            {
                if (!mustHoldItem)
                    return true;

                string itemId = string.IsNullOrWhiteSpace(requiredItemId)
                    ? DefaultItemId
                    : requiredItemId;

                if (hotbar == null)
                {
                    Inventory bag = GetComponent<Inventory>();
                    return bag != null && bag.HasId(itemId);
                }

                ItemDefinition selected = hotbar.SelectedItem;
                return selected != null && selected.Id == itemId;
            }
        }

        private void Awake()
        {
            inputReader = GetComponent<PlayerInputReader>();
            hotbar = GetComponent<TER.TDKHOA.Items.Inventory>();
            charge = maxCharge;
            EnsureBeam();
            ApplyLightSettings();
            SetBeamEnabled(false);

            if (!HasHud() && createDefaultHud)
                CreateDefaultHud();

            RefreshHud();
        }
        /*
        private void OnEnable()
        {
            Local = this;

            if (inputReader != null)
                inputReader.OnFlashlightTogglePressed += Toggle;
        }*/

        private void OnEnable()
        {
            if (IsLocalOwner()) _local = this;
            if (inputReader != null) inputReader.OnFlashlightTogglePressed += Toggle;
        }

        private void OnDisable()
        {
            if (_local == this)
                _local = null;

            if (inputReader != null)
                inputReader.OnFlashlightTogglePressed -= Toggle;
        }

        private void Update()
        {
            if (isRemote) return;

            if (isOn && (!IsAllowedToShine || !HasCharge))
                SetOn(false);

            if (isOn)
            {
                charge = Mathf.Max(0f, charge - drainPerSecond * Time.deltaTime);
                if (charge <= 0.01f)
                    SetOn(false);
            }

            RefreshHud();
        }

        public void Toggle()
        {
            if (isOn)
            {
                SetOn(false);
                return;
            }

            if (!IsAllowedToShine || charge < minChargeToTurnOn)
                return;

            SetOn(true);
        }

        public void SetOn(bool on)
        {
            isOn = on && HasCharge && IsAllowedToShine;
            SetBeamEnabled(isOn);
            if (sfxSource != null && clickClip != null) sfxSource.PlayOneShot(clickClip);
        }

        public bool AddCharge(float amount)
        {
            if (amount <= 0f)
                return false;

            float before = charge;
            charge = Mathf.Min(maxCharge, charge + amount);
            RefreshHud();
            return charge > before;
        }

        public void FillCharge()
        {
            charge = maxCharge;
            RefreshHud();
        }

        /// <summary>
        /// Sets the flashlight battery charge directly (used by save/load restoration).
        /// </summary>
        public void SetCharge(float value)
        {
            charge = Mathf.Clamp(value, 0f, maxCharge);
            if (charge <= 0.01f && isOn)
            {
                SetOn(false);
            }

            RefreshHud();
        }

        public bool IsIlluminating(Vector3 worldPoint, Transform targetRoot, LayerMask occluders)
        {
            if (!IsOn || beamOrigin == null)
                return false;

            Vector3 origin = beamOrigin.position + beamOrigin.forward * 0.2f;
            Vector3 toPoint = worldPoint - origin;
            float distance = toPoint.magnitude;
            if (distance < 0.05f || distance > range)
                return false;

            float angle = Vector3.Angle(beamOrigin.forward, toPoint);
            if (angle > spotAngle * 0.5f)
                return false;

            Vector3 direction = toPoint / distance;
            if (!Physics.Raycast(
                origin,
                direction,
                out RaycastHit hit,
                distance + 0.15f,
                occluders,
                QueryTriggerInteraction.Ignore))
            {
                return true;
            }

            if (targetRoot != null &&
                (hit.transform == targetRoot || hit.transform.IsChildOf(targetRoot)))
            {
                return true;
            }

            return (hit.point - worldPoint).sqrMagnitude <= 0.35f * 0.35f;
        }

        private void EnsureBeam()
        {
            if (beamOrigin == null)
            {
                Camera camera = GetComponentInChildren<Camera>();
                beamOrigin = camera != null ? camera.transform : transform;
            }

            if (spotLight != null)
                return;

            Transform parent = beamOrigin != null ? beamOrigin : transform;
            GameObject go = new GameObject("FlashlightBeam");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            spotLight = go.AddComponent<Light>();
            spotLight.type = LightType.Spot;
        }

        private void ApplyLightSettings()
        {
            if (spotLight == null)
                return;

            spotLight.type = LightType.Spot;
            spotLight.range = range;
            spotLight.spotAngle = spotAngle;
            spotLight.intensity = intensity;
        }

        private void SetBeamEnabled(bool enabled)
        {
            if (spotLight != null)
                spotLight.enabled = enabled;
        }

        private bool HasHud()
        {
            return chargeSlider != null || tmpCharge != null || uiCharge != null;
        }

        private void RefreshHud()
        {
            bool show = IsAllowedToShine || isOn;
            if (hudRoot != null)
                hudRoot.SetActive(show);

            if (chargeSlider != null)
                chargeSlider.value = ChargeNormalized;

            string label = $"Pin {Mathf.RoundToInt(ChargeNormalized * 100f)}%";
            if (tmpCharge != null)
                tmpCharge.text = label;
            if (uiCharge != null)
                uiCharge.text = label;
        }

        private void CreateDefaultHud()
        {
            Canvas canvas = OverlayCanvas.Create("FlashlightHudCanvas", 40);
            canvas.transform.SetParent(transform, false);
            hudRoot = canvas.gameObject;

            uiCharge = OverlayCanvas.CreateText(
                canvas.transform,
                "Charge",
                20,
                TextAnchor.LowerRight);
            uiCharge.color = new Color(0.95f, 0.9f, 0.55f);
            RectTransform rect = uiCharge.rectTransform;
            rect.anchorMin = new Vector2(0.62f, 0.04f);
            rect.anchorMax = new Vector2(0.98f, 0.1f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        public void SetRemoteMode(bool remote)
        {
            isRemote = remote;
            if (isRemote)
            {
                if (_local == this) _local = null;
                if (hudRoot != null) hudRoot.SetActive(false);
            }
            else
            {
                _local = this;
            }
        }

        public void SetRemoteFlashlight(bool on)
        {
            isRemote = true;
            if (isOn == on) return;
            isOn = on;
            SetBeamEnabled(isOn);
            if (sfxSource != null && clickClip != null) sfxSource.PlayOneShot(clickClip);
        }
    }
}
