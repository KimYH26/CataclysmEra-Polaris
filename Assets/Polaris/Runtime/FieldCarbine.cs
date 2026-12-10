using UnityEngine;

namespace Polaris
{
    [RequireComponent(typeof(AudioSource))]
    public sealed class FieldCarbine : MonoBehaviour
    {
        [Header("Field trial tuning")]
        [SerializeField, Min(1)] int capacity = 8;
        [SerializeField, Min(0)] int issuedReserve = 24;
        [SerializeField, Min(0f)] float carbineMassKg = 1.2f;
        [SerializeField, Min(0f)] float roundMassKg = 0.025f;
        [SerializeField, Min(0.05f)] float reloadSeconds = 1.4f;
        [SerializeField, Min(0.01f)] float shotInterval = 0.16f;
        [SerializeField, Min(1f)] float reach = 60f;
        [SerializeField, Min(1)] int shotDamage = 20;
        [SerializeField, Range(20f, 75f)] float aimFov = 48f;

        [Header("Presentation")]
        [SerializeField] Transform model;
        [SerializeField] Transform flash;
        [SerializeField] Transform impact;
        [SerializeField] AudioClip fireSound;
        [SerializeField] AudioClip reloadSound;
        [SerializeField] Vector3 hipPosition = new Vector3(0.21f, -0.16f, 0.16f);
        [SerializeField] Vector3 aimPosition = new Vector3(0f, -0.082f, 0.19f);

        Camera view;
        AudioSource audioSource;
        float normalFov;
        float cooldown;
        float flashLeft;
        float impactLeft;
        float aimBlend;

        public int Loaded { get; private set; }
        public int Reserve { get; private set; }
        public float CarbineMassKg => carbineMassKg;
        public float RoundMassKg => roundMassKg;
        public int DefaultReserve => issuedReserve;
        public float FixedIssueMassKg => carbineMassKg + capacity * roundMassKg;
        public float AmmoMassKg => ((long)Loaded + Reserve) * roundMassKg;
        public float MassKg => CarbineMassKg + AmmoMassKg;
        public float ReloadRemaining { get; private set; }
        public bool Reloading => ReloadRemaining > 0f;
        public float ReloadProgress => Reloading ? Mathf.Clamp01(1f - ReloadRemaining / reloadSeconds) : 0f;
        public bool Equipped { get; private set; }
        public bool Aiming { get; private set; }
        public bool ShowingImpact => impactLeft > 0f;
        internal event System.Action ShotSound;
        internal AudioClip ReportSound => fireSound;

        internal void SyncStock(int loaded, int reserve, float remaining)
        {
            Loaded = loaded;
            Reserve = reserve;
            ReloadRemaining = remaining;
        }

        public void Initialize(Camera camera, Transform worldRoot)
        {
            view = camera;
            normalFov = view.fieldOfView;
            audioSource = GetComponent<AudioSource>();
            impact.SetParent(worldRoot, true);
            SetEquipped(false);
        }

        public void Issue(int reserve)
        {
            Loaded = capacity;
            Reserve = Mathf.Max(0, reserve);
            ReloadRemaining = 0;
            cooldown = 0;
        }

        internal bool ChangeReserve(int delta)
        {
            long next = (long)Reserve + delta;
            if (next < 0 || next > int.MaxValue) return false;
            Reserve = (int)next;
            return true;
        }

        public void SetEquipped(bool equipped)
        {
            Equipped = equipped;
            Aiming = false;
            aimBlend = flashLeft = impactLeft = 0f;
            view.fieldOfView = normalFov;
            model.localPosition = hipPosition;
            model.localRotation = Quaternion.identity;
            model.gameObject.SetActive(equipped);
            flash.gameObject.SetActive(false);
            impact.gameObject.SetActive(false);
            if (!equipped) audioSource.Stop();
        }

        public void Advance(float seconds, bool aimHeld, bool firePressed, bool reloadPressed)
        {
            if (!Equipped) return;
            cooldown = Mathf.Max(0f, cooldown - seconds);
            flashLeft = Mathf.Max(0f, flashLeft - seconds);
            impactLeft = Mathf.Max(0f, impactLeft - seconds);

            if (Reloading)
            {
                ReloadRemaining = Mathf.Max(0f, ReloadRemaining - seconds);
                if (!Reloading)
                {
                    int transfer = Mathf.Min(capacity - Loaded, Reserve);
                    Loaded += transfer;
                    Reserve -= transfer;
                }
            }
            else if (reloadPressed && Loaded < capacity && Reserve > 0)
            {
                ReloadRemaining = reloadSeconds;
                audioSource.PlayOneShot(reloadSound);
            }
            else if (firePressed && Loaded > 0 && cooldown <= 0f)
            {
                Loaded--;
                cooldown = shotInterval;
                flashLeft = 0.065f;
                audioSource.PlayOneShot(fireSound);
                ShotSound?.Invoke();
                var ray = view.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
                impactLeft = 0f;
                if (Physics.Raycast(ray, out var hit, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    var creature = hit.collider.GetComponentInParent<FieldCreature>();
                    if (creature) creature.TakeHit(shotDamage);
                    impact.SetPositionAndRotation(hit.point + hit.normal * 0.015f,
                        Quaternion.FromToRotation(Vector3.forward, hit.normal));
                    impactLeft = 0.22f;
                }
            }

            Aiming = aimHeld && !Reloading;
            aimBlend = Mathf.MoveTowards(aimBlend, Aiming ? 1f : 0f, seconds * 9f);
            view.fieldOfView = Mathf.Lerp(normalFov, Mathf.Min(normalFov, aimFov), aimBlend);
            float dip = Reloading ? Mathf.Sin(Mathf.PI * ReloadRemaining / reloadSeconds) : 0f;
            float kick = flashLeft / 0.065f;
            model.localPosition = Vector3.Lerp(hipPosition, aimPosition, aimBlend)
                + new Vector3(0, -0.12f * dip, -0.036f * kick);
            model.localRotation = Quaternion.Euler(16f * dip - 4f * kick, 0f, 25f * dip);
            flash.gameObject.SetActive(flashLeft > 0f);
            impact.gameObject.SetActive(ShowingImpact);
        }
    }
}
