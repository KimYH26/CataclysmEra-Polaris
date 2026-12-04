using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace Polaris
{
    public sealed class FieldTrial : MonoBehaviour
    {
        public FieldRules rules;
        public FieldExplorer explorer;
        public Transform insertion;
        public GameObject sampleCanister;
        public Transform returnBeacon;
        public BoxCollider hazard;
        public FieldDisplay display;

        public Expedition Run { get; private set; }
        public CampResearch Camp { get; private set; }
        public int NextPackCapacity => (int)System.Math.Min(int.MaxValue, (long)Mathf.Max(1, rules.packSlots) + Camp.PackLevel);
        public FieldCarbine Weapon { get; private set; }
        public FieldCreature Creature { get; private set; }
        NavMeshDataInstance navigation;
        public bool Paused { get; private set; }
        public bool InventoryOpen { get; private set; }
        readonly List<SamplePickup> pickups = new List<SamplePickup>();
        readonly List<AmmoPickup> ammoCases = new List<AmmoPickup>();
        SamplePickup pickupToRetry;
        float nextDamage;
        float warningUntil;
        string damageMessage;
        int controlsOpenedFrame;

        void Awake()
        {
            Camp = CampResearch.OpenLocal();
            Run = new Expedition(rules.startingHealth, rules.packSlots, rules.integrityLossPerDamage, Camp.TryCredit,
                rules.kgPerPackSlot);
            explorer.Pack = Run.Inventory;
            navigation = NavMesh.AddNavMeshData(rules.fieldNavigation);
            Weapon = Instantiate(rules.issuedCarbine, explorer.View.transform, false);
            Weapon.Initialize(explorer.View, transform);
            Run.Inventory.IncludeEquipment(rules.baseCarryLimitKg,
                () => Run.Phase == ExpeditionPhase.InField ? Weapon.MassKg : 0f);
            pickups.Add(new SamplePickup(sampleCanister, "station", "Station specimen", rules.stationSampleMassKg, rules.sampleBaseValue));
            foreach (var site in rules.additionalSamples)
            {
                var canister = Instantiate(sampleCanister, site.position, sampleCanister.transform.rotation, sampleCanister.transform.parent);
                canister.name = site.label;
                pickups.Add(new SamplePickup(canister, site.id, site.label, site.massKg, site.baseValue));
            }
            SetCursor(false);
        }

        void Update()
        {
            var keys = Keyboard.current;
            if (keys == null) return;
            if (Run.Phase != ExpeditionPhase.InField)
            {
                if (keys.uKey.wasPressedThisFrame) display.UpgradePack();
                else if (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame) Deploy();
                return;
            }
            if (keys.escapeKey.wasPressedThisFrame)
            {
                if (InventoryOpen) SetInventoryOpen(false);
                else SetPaused(!Paused);
                return;
            }
            if (Paused) return;
            bool toggle = keys.tabKey.wasPressedThisFrame;
            var mouse = Mouse.current;
            if (toggle) SetInventoryOpen(!InventoryOpen);
            if (InventoryOpen || toggle) explorer.Move(Vector2.zero, Vector2.zero, false, Time.deltaTime);
            else explorer.ReadMovement(keys, mouse);
            ResolveHazard(Time.time);
            if (!toggle && keys.eKey.wasPressedThisFrame) Interact();
            if (Weapon.Equipped && Time.frameCount != controlsOpenedFrame)
            {
                Weapon.Advance(Time.deltaTime, mouse != null && mouse.rightButton.isPressed,
                    mouse != null && mouse.leftButton.wasPressedThisFrame, keys.rKey.wasPressedThisFrame);
            }
        }

        void LateUpdate() => display.Render(this);
        void OnApplicationFocus(bool focus)
        {
            if (!focus && Run != null && Run.Phase == ExpeditionPhase.InField) SetPaused(true);
        }

        public void Deploy()
        {
            if (Run.Phase == ExpeditionPhase.InField) return;
            Camp.Refresh();
            Run.Deploy(NextPackCapacity);
            explorer.PlaceAt(insertion);
            if (!Creature)
            {
                Creature = Instantiate(rules.testCreature, rules.creatureSpawn, Quaternion.identity, transform);
                var canister = Instantiate(sampleCanister, sampleCanister.transform.parent);
                canister.name = "Creature tissue";
                pickups.Add(new SamplePickup(canister, "creature-tissue", canister.name,
                    rules.creatureSampleMassKg, rules.creatureSampleBaseValue, Creature));
            }
            Creature.ResetEncounter(this, rules.creatureSpawn);
            Weapon.Issue();
            foreach (var box in ammoCases) box.Remove();
            ammoCases.Clear();
            foreach (var pickup in pickups) pickup.Reset();
            pickupToRetry = null;
            InventoryOpen = false;
            nextDamage = warningUntil = 0;
            SetPaused(false);
        }

        public bool TryUpgradePack(int offeredLevel)
        {
            if (Run.Phase == ExpeditionPhase.InField || offeredLevel != Camp.PackLevel) return false;
            var cost = rules.PackUpgradeCost(offeredLevel);
            return cost.HasValue && Camp.Balance >= cost.Value && Camp.TryBuyPackSlot(offeredLevel, cost.Value);
        }

        public bool Near(Transform site)
        {
            Vector3 offset = explorer.transform.position - site.position;
            return offset.sqrMagnitude <= rules.interactionRange * rules.interactionRange;
        }

        public SamplePickup NearestPickup()
        {
            float rangeSquared = rules.interactionRange * rules.interactionRange;
            if (pickupToRetry != null)
            {
                // Keep the intended pickup ahead of the sample just dropped at the player's feet.
                if (pickupToRetry.Available && (pickupToRetry.Position - explorer.transform.position).sqrMagnitude <= rangeSquared)
                    return pickupToRetry;
                pickupToRetry = null;
            }
            float closest = rangeSquared;
            SamplePickup result = null;
            foreach (var pickup in pickups)
            {
                if (!pickup.Available) continue;
                float distance = (pickup.Position - explorer.transform.position).sqrMagnitude;
                // Freeing a pack slot at the carcass can leave a dropped canister directly underfoot.
                if (pickup.CanHarvest && distance <= rangeSquared) return pickup;
                if (distance > closest) continue;
                result = pickup;
                closest = distance;
            }
            return result;
        }

        AmmoPickup ClosestAmmo(Vector3 position, float range)
        {
            AmmoPickup closest = null;
            float best = range * range;
            foreach (var box in ammoCases)
            {
                float distance = (box.Ground - position).sqrMagnitude;
                if (distance > best) continue;
                best = distance;
                closest = box;
            }
            return closest;
        }

        internal AmmoPickup NearbyAmmo() => ClosestAmmo(explorer.transform.position, rules.interactionRange);

        internal int CollectibleRounds(AmmoPickup box) =>
            box == null ? 0 : Run.Inventory.FittingCount(box.Count, Weapon.RoundMassKg);

        internal bool CanCollect(SamplePickup pickup) =>
            pickup != null && !Run.Inventory.IsFull && Run.Inventory.FitsWeight(pickup.Sample);

        // The prompt and E must agree, including when dropping ammo frees space for a nearby sample.
        internal (SamplePickup sample, AmmoPickup ammo, int rounds) InteractionTarget()
        {
            var sample = NearestPickup();
            var ammo = NearbyAmmo();
            if (ammo == null) return (sample, null, 0);
            int rounds = CollectibleRounds(ammo);
            if (sample == null) return (null, ammo, rounds);
            bool canCollectSample = CanCollect(sample);
            if (canCollectSample != (rounds > 0))
                return canCollectSample ? (sample, null, 0) : (null, ammo, rounds);
            var position = explorer.transform.position;
            if (sample == pickupToRetry || sample.CanHarvest ||
                (sample.Position - position).sqrMagnitude < (ammo.Ground - position).sqrMagnitude)
                return (sample, null, 0);
            return (null, ammo, rounds);
        }

        public void Interact()
        {
            if (Paused || InventoryOpen || Run.Phase != ExpeditionPhase.InField) return;
            var (pickup, ammo, rounds) = InteractionTarget();
            if (rounds > 0)
            {
                CollectAmmo(ammo, rounds);
                return;
            }
            if (pickup != null && Run.Collect(pickup.Sample))
            {
                pickup.Stow();
                pickupToRetry = null;
            }
            else if (Near(returnBeacon) && Run.Extract()) RefreshControls();
        }

        bool FindDropGround(out RaycastHit hit)
        {
            var feet = explorer.transform.position + Vector3.up * 0.25f;
            return Physics.Raycast(feet, Vector3.down, out hit, Mathf.Infinity,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        public bool DropReserve(int count)
        {
            if (!InventoryOpen || Paused || Run.Phase != ExpeditionPhase.InField ||
                count <= 0 || count > Weapon.Reserve || !FindDropGround(out var hit)) return false;
            var box = ClosestAmmo(hit.point, 0.45f);
            if (box == null)
            {
                box = new AmmoPickup(hit.point, transform, sampleCanister.GetComponent<Renderer>().sharedMaterial);
                ammoCases.Add(box);
            }
            if (!Weapon.ChangeReserve(-count)) return false;
            box.Count += count;
            return true;
        }

        public bool PickUpReserve(int count)
        {
            if (!InventoryOpen || Paused || Run.Phase != ExpeditionPhase.InField) return false;
            return CollectAmmo(NearbyAmmo(), count);
        }

        bool CollectAmmo(AmmoPickup box, int count)
        {
            if (count <= 0 || count > CollectibleRounds(box) || !Weapon.ChangeReserve(count)) return false;
            box.Count -= count;
            if (box.Count == 0)
            {
                ammoCases.Remove(box);
                box.Remove();
            }
            return true;
        }

        public bool Drop(FieldSample sample)
        {
            if (!InventoryOpen || Paused || Run.Phase != ExpeditionPhase.InField) return false;
            var pickup = pickups.Find(site => site.Sample == sample);
            if (pickup == null || !FindDropGround(out var hit)) return false;
            if (!Run.Drop(sample)) return false;
            pickup.Place(hit.point);
            return true;
        }

        public void SetInventoryOpen(bool open)
        {
            if (Paused || Run.Phase != ExpeditionPhase.InField) return;
            if (open)
            {
                var target = NearestPickup();
                if (target != null && !CanCollect(target))
                    pickupToRetry = target;
            }
            InventoryOpen = open;
            RefreshControls();
        }

        public void ResolveHazard(float now)
        {
            if (Paused || Run.Phase != ExpeditionPhase.InField || now < nextDamage) return;
            if (!hazard.bounds.Contains(explorer.transform.position + Vector3.up * 0.5f)) return;
            nextDamage = now + rules.hazardInterval;
            ApplyExplorerDamage(rules.hazardDamage, "Exposure! Leave the amber ground.");
        }

        public void ApplyExplorerDamage(int damage, string message)
        {
            if (Paused || !Run.ApplyDamage(damage)) return;
            damageMessage = message;
            warningUntil = Time.time + 0.8f;
            if (Run.Phase == ExpeditionPhase.Lost)
            {
                InventoryOpen = false;
                RefreshControls();
            }
        }

        public string DamageNotice => Time.time < warningUntil ? damageMessage : "";

        public void SetPaused(bool value)
        {
            if (Run.Phase != ExpeditionPhase.InField) return;
            InventoryOpen = false;
            Paused = value;
            RefreshControls();
        }

        void RefreshControls()
        {
            bool active = Run.Phase == ExpeditionPhase.InField && !Paused && !InventoryOpen;
            if (Creature && (Paused || Run.Phase != ExpeditionPhase.InField)) Creature.Suspend();
            Weapon.SetEquipped(active);
            if (active) controlsOpenedFrame = Time.frameCount;
            SetCursor(active);
        }

        static void SetCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        void OnDisable()
        {
            if (Creature) Creature.Suspend();
            SetCursor(false);
        }

        void OnDestroy()
        {
            if (navigation.valid) navigation.Remove();
        }
    }
}
