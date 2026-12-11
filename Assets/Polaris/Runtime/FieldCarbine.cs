using UnityEngine;

namespace Polaris
{
    [RequireComponent(typeof(AudioSource))]
    public sealed class FieldCarbine : MonoBehaviour
    {
        [Header("Field trial tuning")]
        [SerializeField, Min(1)] int carbineCapacity = 20;
        [UnityEngine.Serialization.FormerlySerializedAs("capacity")]
        [SerializeField, Min(1)] int otherCapacity = 8;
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
        float kick;
        internal float ViewLift => kick;
        internal System.Action<Vector3> PracticeImpact { get; set; }

        public int Loaded { get; private set; }
        public int Reserve { get; private set; }
        public FieldGear Gear { get; private set; }
        FieldModel fieldModel;
        ExplorerArms arms;
        internal Transform Artwork => model;
        // Leave space at the bottom of the frame for the hands and cuffs.
        Vector3 FramedHip => hipPosition + new Vector3(-.055f,.035f,Gear == FieldGear.Carbine ? .27f : .23f);
        internal float GearMass(FieldGear gear) => gear switch
        {
            FieldGear.Wisp => 0.7f,
            FieldGear.Nova => 1.9f,
            _ => carbineMassKg
        };
        internal int Power(FieldGear gear) => gear switch
        {
            FieldGear.Wisp => 14,
            FieldGear.Nova => 34,
            _ => shotDamage
        };
        public float CarbineMassKg => GearMass(Gear);
        public float RoundMassKg => roundMassKg;
        public int DefaultReserve => issuedReserve;
        internal int MagazineSize(FieldGear gear) => gear == FieldGear.Carbine ? carbineCapacity : otherCapacity;
        internal float IssueMass(FieldGear gear) => GearMass(gear) + MagazineSize(gear) * roundMassKg;
        public float FixedIssueMassKg => IssueMass(Gear);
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

        public void Issue(int reserve, FieldGear gear = FieldGear.Carbine, bool showModel = true, Color? trim = null)
        {
            Gear = gear;
            if (showModel)
            {
                model.GetComponent<MeshRenderer>().enabled = gear == FieldGear.Carbine;
                if (gear != FieldGear.Carbine) fieldModel ??= new FieldModel(model);
                fieldModel?.Show(gear);
                arms ??= new ExplorerArms(model);
                arms.Dress(gear,trim ?? FieldTrial.Party.Colors[0]);
            }
            Loaded = MagazineSize(gear);
            TriggerHeld = false;
            Reserve = Mathf.Max(0, reserve);
            ReloadRemaining = 0;
            cooldown = kick = 0;
        }

        internal bool ChangeReserve(int delta)
        {
            long next = (long)Reserve + delta;
            if (next < 0 || next > int.MaxValue) return false;
            Reserve = (int)next;
            return true;
        }

        internal bool TriggerHeld { get; private set; }

        internal bool ReadTrigger(bool pressed, bool held)
        {
            // Require a fresh press after a menu closes or equipment is reissued.
            TriggerHeld = Equipped && Gear == FieldGear.Carbine && held && (pressed || TriggerHeld);
            return Equipped && (pressed || TriggerHeld);
        }

        public void SetEquipped(bool equipped)
        {
            if (!equipped) TriggerHeld = false;
            Equipped = equipped;
            Aiming = false;
            aimBlend = flashLeft = impactLeft = kick = 0f;
            view.fieldOfView = normalFov;
            model.localPosition = FramedHip;
            model.localRotation = Quaternion.identity;
            model.gameObject.SetActive(equipped);
            flash.gameObject.SetActive(false);
            impact.gameObject.SetActive(false);
            if (!equipped) audioSource.Stop();
        }

        public void Advance(float seconds, bool aimHeld, bool fireRequested, bool reloadPressed)
        {
            if (!Equipped) return;
            kick *= Mathf.Exp(-8f * seconds);
            if (kick < .01f) kick = 0;
            cooldown = Mathf.Max(0f, cooldown - seconds);
            flashLeft = Mathf.Max(0f, flashLeft - seconds);
            impactLeft = Mathf.Max(0f, impactLeft - seconds);

            if (Reloading)
            {
                ReloadRemaining = Mathf.Max(0f, ReloadRemaining - seconds);
                if (!Reloading)
                {
                    int transfer = Mathf.Min(MagazineSize(Gear) - Loaded, Reserve);
                    Loaded += transfer;
                    Reserve -= transfer;
                }
            }
            else if (reloadPressed && Loaded < MagazineSize(Gear) && Reserve > 0)
            {
                ReloadRemaining = reloadSeconds;
                audioSource.PlayOneShot(reloadSound,GameOptions.EffectsGain);
            }
            else if (fireRequested && Loaded > 0 && cooldown <= 0f)
            {
                Loaded--;
                cooldown = shotInterval;
                flashLeft = 0.065f;
                audioSource.PlayOneShot(fireSound,GameOptions.EffectsGain);
                ShotSound?.Invoke();
                var ray = view.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
                // Animate only accepted actions, after sampling the current screen centre.
                float lift = Gear switch { FieldGear.Wisp => 1.25f, FieldGear.Nova => 3.1f, _ => 2.1f };
                kick = Mathf.Min(5f, kick + lift * (aimHeld ? .72f : 1f));
                impactLeft = 0f;
                Vector3 end = ray.GetPoint(reach);
                if (Physics.Raycast(ray, out var hit, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    end = hit.point;
                    if (PracticeImpact == null)
                    {
                        var creature = hit.collider.GetComponentInParent<FieldCreature>();
                        if (creature) creature.TakeHit(Power(Gear));
                    }
                    impact.SetPositionAndRotation(hit.point + hit.normal * 0.015f,
                        Quaternion.FromToRotation(Vector3.forward, hit.normal));
                    impactLeft = 0.22f;
                }
                PracticeImpact?.Invoke(end);
            }

            Aiming = aimHeld && !Reloading;
            aimBlend = Mathf.MoveTowards(aimBlend, Aiming ? 1f : 0f, seconds * 9f);
            view.fieldOfView = Mathf.Lerp(normalFov, Mathf.Min(normalFov, aimFov), aimBlend);
            float dip = Reloading ? Mathf.Sin(Mathf.PI * ReloadRemaining / reloadSeconds) : 0f;
            Vector3 sightPose = aimPosition + Vector3.forward * .21f;
            // The front tip and the top of the rear notch share this local height on the carbine mesh.
            if (Gear == FieldGear.Carbine) sightPose.y = -.116f;
            float modelLift = Gear == FieldGear.Carbine ? kick * (1f - aimBlend) : kick;
            model.localPosition = Vector3.Lerp(FramedHip, sightPose, aimBlend)
                + new Vector3(0, -.12f * dip + .004f * modelLift, -.017f * kick);
            model.localRotation = Quaternion.Euler(16f * dip - 2.3f * modelLift, 0f, 25f * dip);
            flash.gameObject.SetActive(flashLeft > 0f);
            impact.gameObject.SetActive(ShowingImpact);
        }

        void OnDestroy()
        {
            arms?.Dispose();
            fieldModel?.Dispose();
        }
    }
}
