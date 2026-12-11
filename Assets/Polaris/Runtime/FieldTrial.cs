using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace Polaris
{
    public readonly struct CampLoadout
    {
        public readonly int HealthTonics, ManaTonics, Reserve;
        public readonly FieldGear Gear;

        public CampLoadout(int healthTonics, int manaTonics, int reserve, FieldGear gear = FieldGear.Carbine)
        {
            Gear = gear;
            HealthTonics = healthTonics;
            ManaTonics = manaTonics;
            Reserve = reserve;
        }
    }

    public sealed partial class FieldTrial : MonoBehaviour
    {
        public FieldRules rules;
        public FieldExplorer explorer;
        public Transform insertion;
        public GameObject sampleCanister;
        public FieldTransport[] transports;
        public Transform[] surveySites;
        public BoxCollider[] hazards;
        public Texture2D fieldMap;
        public FieldDisplay display;

        public Expedition Run { get; private set; }
        public CampResearch Camp { get; private set; }
        public bool CaseEquipped { get; private set; }
        CampRoleSave savedRole;
        CampTimeSave savedTime;
        ExpeditionLighting lighting;
        public ExpeditionTime SelectedTime => party != null && party.Guest ? party.TimeOfDay : savedTime?.Value ?? ExpeditionTime.Day;
        public bool FlashlightOn => lighting != null && lighting.FlashlightOn;
        internal CampSaveState TimeState => savedTime.State;
        public ExplorerRole SelectedRole => proxy ? proxyRole : party?.ConfirmedRole ?? savedRole?.Value ?? ExplorerRole.Fighter;
        CampLoadoutSave fighterLoadout, mageLoadout;
        CampLoadoutSave CurrentLoadout => SelectedRole == ExplorerRole.Mage ? mageLoadout : fighterLoadout;
        internal CampSaveState RoleState => savedRole.State;
        internal CampSaveState LoadoutState => CurrentLoadout.State;
        public CampLoadout PlannedLoadout => party?.ConfirmedPack ?? CurrentLoadout.Value
            ?? new CampLoadout(Mathf.Max(0, rules.startingHealthTonics),
                SelectedRole == ExplorerRole.Mage ? Mathf.Max(0, rules.startingManaTonics) : 0,
                Mathf.Max(0, Weapon.DefaultReserve));
        public float DepartureLimitKg => PreviewLimitKg(SelectedRole, NextPackCapacity);
        public float DepartureMassKg
        {
            get
            {
                var plan = PlannedLoadout;
                return Weapon.IssueMass(plan.Gear) + plan.Reserve * Weapon.RoundMassKg
                    + plan.HealthTonics * rules.tonicMassKg + plan.ManaTonics * rules.tonicMassKg;
            }
        }
        public bool LoadoutFits => DepartureMassKg <= DepartureLimitKg + FieldInventory.WeightToleranceKg;
        public int NextPackCapacity => party?.ConfirmedSlots ?? (int)System.Math.Min(int.MaxValue, (long)Mathf.Max(1, rules.packSlots) + Camp.PackLevel);
        public FieldCarbine Weapon { get; private set; }
        public MageSpells Spells { get; private set; }
        List<FieldCreature> creatures = new List<FieldCreature>();
        HashSet<Transform> surveyed = new HashSet<Transform>();
        public FieldCreature Creature => creatures.Count == 0 ? null : creatures[0];
        public FieldCreature Listener { get; private set; }
        AudioSource footsteps;
        public FieldCreature ShowingHit => creatures.Find(creature => creature.ShowingHit);
        public FieldTransport Ride { get; private set; }
        public bool Aboard => Ride != null;
        public bool Surveyed(Transform site) => surveyed.Contains(site);
        public int SurveyCount => surveyed.Count;
        public IReadOnlyList<SamplePickup> Pickups => pickups;
        NavMeshDataInstance navigation;
        public bool Paused { get; private set; }
        public bool InventoryOpen { get; private set; }
        public bool MapOpen => InventoryOpen && showMap;
        bool showMap;
        List<SamplePickup> pickups = new List<SamplePickup>();
        List<AmmoPickup> ammoCases = new List<AmmoPickup>();
        List<TonicPickup> droppedTonics = new List<TonicPickup>();
        SamplePickup pickupToRetry;
        float nextDamage;
        float warningUntil;
        string damageMessage;
        int controlsOpenedFrame;
        internal PracticeHall Hall { get; private set; }
        readonly PracticeHall.Records practiceRecords = new();

        internal bool SetupOpen { get; private set; }
        internal bool WalkingLobby => Hall != null && !SetupOpen;

        void EnterHall()
        {
            if (Hall != null || Run.Phase == ExpeditionPhase.InField || party.Running) return;
            explorer.ResetCameraMotion();
            lighting.Apply(ExpeditionTime.Day);
            Hall = new PracticeHall(this,practiceRecords,party.Slot);
            SetSetupOpen(Run.Phase != ExpeditionPhase.Briefing);
        }

        internal void SetSetupOpen(bool open)
        {
            if (Hall == null) return;
            SetupOpen = open;
            if (open) Hall.Suspend();
            else Hall.Resume();
            SetCursor(!open);
        }

        void LeaveHall()
        {
            if (Hall == null) return;
            display.Options?.Close(true);
            Hall.Dispose();
            Hall = null;
            SetupOpen = false;
            party.LeftHall();
            SetCursor(false);
        }

        void Awake()
        {
            team[0] = this;
            party = new Party(this);
            string directory = CampFiles.LocalDirectory;
            GameOptions.Load(directory);
            Camp = new CampResearch(directory);
            savedRole = new CampRoleSave(directory);
            savedTime = new CampTimeSave(directory);
            lighting = new ExpeditionLighting(sampleCanister.transform.parent, explorer.View);
            fighterLoadout = new CampLoadoutSave(directory, ExplorerRole.Fighter);
            mageLoadout = new CampLoadoutSave(directory, ExplorerRole.Mage);
            Spells = new MageSpells(this, creatures);
            Run = new Expedition(rules.startingHealth, rules.packSlots, rules.integrityLossPerDamage, Camp.TryCredit,
                rules.kgPerPackSlot);
            explorer.Pack = Run.Inventory;
            explorer.CameraMotionStrength = rules.sprintCameraMotion;
            navigation = NavMesh.AddNavMeshData(rules.fieldNavigation);
            Weapon = Instantiate(rules.issuedCarbine, explorer.View.transform, false);
            Weapon.Initialize(explorer.View, transform);
            footsteps = explorer.gameObject.AddComponent<AudioSource>();
            footsteps.playOnAwake = false;
            explorer.SprintStep += OnSprintStep;
            Weapon.ShotSound += OnShotSound;
            Run.Inventory.BaseLimitKg = rules.BaseLimitKg(SelectedRole);
            Run.Inventory.EquipmentMass = () => Run.Phase == ExpeditionPhase.InField ? Weapon.MassKg : 0f;
            pickups.Add(new SamplePickup(sampleCanister, "station", "Station specimen", rules.stationSampleMassKg, rules.sampleBaseValue));
            foreach (var site in rules.additionalSamples)
            {
                var canister = Instantiate(sampleCanister, site.position, sampleCanister.transform.rotation, sampleCanister.transform.parent);
                canister.name = site.label;
                pickups.Add(new SamplePickup(canister, site.id, site.label, site.massKg, site.baseValue));
            }
            grove=new SporeGrove(this);
            EnterHall();
        }

        void Update()
        {
            party.Tick();
            if (display.Options.HandleInput()) return;
            if (WalkingLobby)
            {
                var keyboard = Keyboard.current;
                bool suspended = Hall.Suspended;
                if (keyboard != null && Hall.InputFrame(keyboard,Mouse.current,Time.deltaTime)) SetSetupOpen(true);
                else if (suspended && !Hall.Suspended) SetCursor(true);
                return;
            }
            grove.Animate();
            if (!Shared && !Paused && Run.Phase==ExpeditionPhase.InField)
            {
                grove.Check(team);
                AdvanceFall(Time.deltaTime);
            }
            if (!Paused && Run.Phase == ExpeditionPhase.InField)
            {
                Spells.Advance(Time.deltaTime);
                Run.AdvanceBleeding(Time.deltaTime);
                Run.Inventory.ManaTonics.Advance(Time.deltaTime);
                Run.Inventory.HealthTonics.Advance(Time.deltaTime);
            }
            if (Aboard && Run.Phase == ExpeditionPhase.InField)
            {
                if (!Paused) explorer.Rest(Time.deltaTime);
                if (!party.Online) AdvanceDeparture(Time.deltaTime);
                if (Run.Phase == ExpeditionPhase.Extracted) return;
            }
            var keys = Keyboard.current;
            if (keys == null) return;
            if (Run.Phase != ExpeditionPhase.InField)
            {
                if (keys.escapeKey.wasPressedThisFrame) { SetSetupOpen(false); return; }
                if (display.EditingLoadout || display.EditingAddress) return;
                if (keys.tabKey.wasPressedThisFrame || keys.lKey.wasPressedThisFrame) { SetSetupOpen(false); return; }
                if (party.Ready || party.Running)
                {
                    if (keys.enterKey.wasPressedThisFrame && !party.Running) RequestDeployment();
                    return;
                }
                if (keys.digit1Key.wasPressedThisFrame) SelectRole(ExplorerRole.Fighter);
                if (keys.digit2Key.wasPressedThisFrame) SelectRole(ExplorerRole.Mage);
                if (keys.digit3Key.wasPressedThisFrame) SelectTime(ExpeditionTime.Day);
                if (keys.digit4Key.wasPressedThisFrame) SelectTime(ExpeditionTime.Night);
                if (keys.uKey.wasPressedThisFrame) display.UpgradePack();
                else if (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame) RequestDeployment();
                return;
            }
            if (keys.escapeKey.wasPressedThisFrame)
            {
                if (Spells.Open) Spells.Cancel();
                else if (InventoryOpen) SetInventoryOpen(false);
                else SetPaused(!Paused);
                return;
            }
            if (Paused || Falling) return;
            // The unlocked pointer belongs to the pack, vehicle buttons or spell wheel.
            var mouse = Mouse.current;
            bool Press(GameAction action) => GameOptions.Press(action, keys, mouse, InventoryOpen || Aboard || Spells.Open);
            if (Aboard)
            {
                if (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame) ConfirmDeparture();
                else if (Press(GameAction.Interact)) Interact();
                return;
            }
            bool mapKey = Press(GameAction.Map);
            bool toggle = mapKey || Press(GameAction.Pack);
            if (Spells.Open || (SelectedRole == ExplorerRole.Mage && !InventoryOpen && Press(GameAction.Compose)))
            {
                if (!Spells.Open) Spells.Begin();
                else if (Press(GameAction.Compose)) Spells.Cancel();
                else if (keys.backspaceKey.wasPressedThisFrame || (mouse != null && mouse.rightButton.wasPressedThisFrame)) Spells.Back();
                else if (keys.digit1Key.wasPressedThisFrame) Spells.Choose(0);
                else if (keys.digit2Key.wasPressedThisFrame) Spells.Choose(1);
                else if (keys.digit3Key.wasPressedThisFrame) Spells.Choose(2);
                else if (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame) Spells.Choose(Spells.Highlight);
                explorer.Move(Vector2.zero, Vector2.zero, false, Time.deltaTime);
                ResolveHazard(Time.time);
                return;
            }
            if (toggle) SetInventoryOpen(!InventoryOpen || MapOpen != mapKey, mapKey);
            if (Press(GameAction.Light)) ToggleFlashlight();
            if (InventoryOpen || toggle) explorer.Move(Vector2.zero, Vector2.zero, false, Time.deltaTime);
            else explorer.ReadMovement(keys, mouse);
            ResolveHazard(Time.time);
            if (!toggle && Press(GameAction.Mana)) UseManaTonic();
            if (!toggle && Press(GameAction.Health)) UseHealthTonic();
            if (Time.frameCount != controlsOpenedFrame)
            {
                if (Press(GameAction.Repeat)) Spells.QuickCast();
                else if (Press(GameAction.Cast)) Spells.Cast();
            }
            if (!toggle && Press(GameAction.Interact)) Interact();
            if (Weapon.Equipped && Time.frameCount != controlsOpenedFrame)
            {
                bool wasHeld = Weapon.TriggerHeld;
                bool pressed = Press(GameAction.Fire);
                bool primary = Weapon.ReadTrigger(pressed, GameOptions.Held(GameAction.Fire,keys,mouse));
                bool reload = Press(GameAction.Reload);
                if (pressed || reload || wasHeld != Weapon.TriggerHeld)
                {
                    var trigger = Weapon.TriggerHeld ? TriggerOrder.Hold : pressed ? TriggerOrder.Tap : TriggerOrder.Release;
                    Forward(Order.Equipment, (int)trigger, reload ? 1 : 0);
                }
                Weapon.Advance(Time.deltaTime, GameOptions.Held(GameAction.Aim,keys,mouse), primary, reload);
                explorer.ApplyViewLift(Weapon.ViewLift);
            }
        }

        void LateUpdate()
        {
            if (Hall == null && Run.Phase != ExpeditionPhase.InField && !party.Running) EnterHall();
            if (Falling) FollowFall();
            display.Render(this);
            display.RenderParty(this);
        }
        void OnApplicationFocus(bool focus)
        {
            if (!focus && WalkingLobby) { Hall.Suspend(); SetCursor(false); }
            if (!focus)
            {
                ReleaseTrigger();
                party?.StopTalking();
            }
            if (!focus && party!=null && !party.Online && Run != null && Run.Phase == ExpeditionPhase.InField) SetPaused(true);
        }

        void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                ReleaseTrigger();
                party?.StopTalking();
            }
        }

        void ReleaseTrigger()
        {
            if (!Weapon || !Weapon.TriggerHeld) return;
            Weapon.ReadTrigger(false, false);
            Forward(Order.Equipment, (int)TriggerOrder.Release);
        }

        public void SelectRole(ExplorerRole role)
        {
            if (Run.Phase == ExpeditionPhase.InField || party.Ready || party.Running ||
                (role != ExplorerRole.Fighter && role != ExplorerRole.Mage)) return;
            if (role != SelectedRole || savedRole.State != CampSaveState.Saved)
                savedRole.Store(role);
        }

        public void SelectTime(ExpeditionTime time)
        {
            if (party.Guest || party.Running) return;
            if (Run.Phase == ExpeditionPhase.InField ||
                (time != ExpeditionTime.Day && time != ExpeditionTime.Night)) return;
            if (time != SelectedTime || savedTime.State != CampSaveState.Saved)
                savedTime.Store(time);
        }

        public void ToggleFlashlight()
        {
            if (SelectedTime != ExpeditionTime.Night || Run.Phase != ExpeditionPhase.InField ||
                Paused || Aboard || InventoryOpen || Spells.Open) return;
            lighting.SetFlashlight(!FlashlightOn);
        }

        public bool SetLoadout(int healthTonics, int manaTonics, int reserve)
        {
            if (Run.Phase == ExpeditionPhase.InField || party.Ready || party.Running ||
                healthTonics < 0 || manaTonics < 0 || reserve < 0 ||
                (SelectedRole != ExplorerRole.Mage && manaTonics != 0)) return false;
            CurrentLoadout.Store(new CampLoadout(healthTonics, manaTonics, reserve, PlannedLoadout.Gear));
            return true;
        }

        public bool SelectGear(FieldGear gear)
        {
            if (!FieldKit.Valid(gear) || Run.Phase == ExpeditionPhase.InField || party.Ready || party.Running)
                return false;
            var plan = PlannedLoadout;
            CurrentLoadout.Store(new CampLoadout(plan.HealthTonics, plan.ManaTonics, plan.Reserve, gear));
            return true;
        }

        public void ResetLoadout()
        {
            if (Run.Phase == ExpeditionPhase.InField || party.Ready || party.Running) return;
            CurrentLoadout.Store(null);
        }

        internal void RetryCampSettings()
        {
            if (Run.Phase == ExpeditionPhase.InField) return;
            CurrentLoadout.Retry();
            savedRole.Retry();
            savedTime.Retry();
        }

        public float PreviewLimitKg(ExplorerRole role, int slots) =>
            Run.Inventory.LimitForSlots(slots, rules.BaseLimitKg(role));

        public void Deploy()
        {
            if (party.Connecting) return;
            if (party.Online) { RequestDeployment(); return; }
            DeployLocal();
        }

        void DeployLocal()
        {
            if (Run.Phase == ExpeditionPhase.InField) return;
            Camp.Refresh();
            if (!LoadoutFits) return;
            LeaveHall();
            lighting.Apply(SelectedTime);
            CaseEquipped = party.ConfirmedCase ?? Camp.HasDampingCase;
            EndFall();
            grove.Reset();
            var plan = PlannedLoadout;
            Run.Inventory.BaseLimitKg = rules.BaseLimitKg(SelectedRole);
            Run.Deploy(NextPackCapacity);
            lighting.SetFlashlight(false);
            Run.Inventory.HealthTonics.Issue(plan.HealthTonics, rules.tonicMassKg, rules.tonicHealth, rules.tonicResetSeconds);
            if (SelectedRole == ExplorerRole.Mage)
                Run.Inventory.ManaTonics.Issue(plan.ManaTonics, rules.tonicMassKg, rules.tonicMana, rules.tonicResetSeconds);
            Spells.Reset();
            Ride = null;
            foreach (var transport in transports) transport.ResetForDeployment();
            surveyed.Clear();
            explorer.ResetVitals(SelectedRole == ExplorerRole.Mage ? rules.mageMaxMana : 0, rules.manaPerRestSecond);
            explorer.PlaceAt(insertion);
            ResetCreature(0, rules.testCreature, rules.creatureSpawn, "creature-tissue", "Creature tissue");
            for (int i = 0; i < rules.outerHabitats.Length; ++i)
                ResetCreature(i + 1, rules.testCreature, rules.outerHabitats[i], $"creature-tissue-{i + 1}", "Creature tissue");
            Listener = ResetCreature(1 + rules.outerHabitats.Length, rules.listener, rules.listenerHabitat,
                "listener-tissue", "Listener tissue");
            Weapon.Issue(plan.Reserve, plan.Gear, trim:Party.Colors[party.Guest ? party.Slot : 0]);
            gesture = 0;
            foreach (var box in ammoCases) box.Remove();
            ammoCases.Clear();
            ClearDroppedTonics();
            foreach (var pickup in pickups) pickup.Reset();
            pickupToRetry = null;
            InventoryOpen = false;
            nextDamage = warningUntil = 0;
            SetPaused(false);
        }

        FieldCreature ResetCreature(int index, FieldCreature prefab, Vector3 spawn, string sampleId, string label)
        {
            if (index == creatures.Count)
            {
                var creature = Instantiate(prefab, spawn, Quaternion.identity, transform);
                creatures.Add(creature);
                var canister = Instantiate(sampleCanister, sampleCanister.transform.parent);
                canister.name = label;
                pickups.Add(new SamplePickup(canister, sampleId, label,
                    rules.creatureSampleMassKg, rules.creatureSampleBaseValue, creature));
            }
            creatures[index].ResetEncounter(this, spawn);
            return creatures[index];
        }

        void OnSprintStep()
        {
            if (Paused || Aboard || Run.Phase != ExpeditionPhase.InField) return;
            footsteps.PlayOneShot(rules.sprintStep, 0.45f * GameOptions.EffectsGain);
            steps++;
            if (!Forward(Order.Step)) Listener.Hear(explorer.transform.position, loud: false);
        }

        void OnShotSound()
        {
            shots++;
            Signal(Gesture.Pulse);
            if (!Replica) Listener.Hear(explorer.transform.position, loud: true);
        }

        bool CanManageTonics => OnFoot && !Paused && !Spells.Open;
        public bool CanUseManaTonic => CanManageTonics && SelectedRole == ExplorerRole.Mage &&
            Run.Inventory.ManaTonics.Count > 0 && explorer.Mana < explorer.MaxMana;
        public bool CanUseHealthTonic => CanManageTonics && Run.Inventory.HealthTonics.Count > 0 && Run.Health < Run.MaxHealth;

        public bool UseManaTonic()
        {
            if (Forward(Order.DrinkMana)) return true;
            if (!CanUseManaTonic) return false;
            var stock = Run.Inventory.ManaTonics;
            stock.Consume(explorer.RestoreMana(stock.NextRecovery));
            Signal(Gesture.Drink);
            return true;
        }

        public bool UseHealthTonic()
        {
            if (Forward(Order.DrinkHealth)) return true;
            if (!CanUseHealthTonic) return false;
            var stock = Run.Inventory.HealthTonics;
            float before = Run.Health;
            if (!Run.Heal(stock.NextRecovery)) return false;
            stock.Consume(Run.Health - before);
            Signal(Gesture.Drink);
            return true;
        }

        public bool TryBuyDampingCase()
        {
            if (Run.Phase == ExpeditionPhase.InField || party.Ready || party.Running) return false;
            return Camp.TryBuyDampingCase(Mathf.Max(1,rules.dampingCaseCost));
        }

        public bool TryUpgradePack(int offeredLevel)
        {
            if (Run.Phase == ExpeditionPhase.InField || party.Ready || party.Running || offeredLevel != Camp.PackLevel) return false;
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

        public FieldTransport NearbyTransport()
        {
            foreach (var transport in transports)
                if (transport.WithinReach(explorer.transform.position, rules.interactionRange)) return transport;
            return null;
        }

        public Transform NearbySurvey()
        {
            foreach (var site in surveySites)
                if (Near(site)) return site;
            return null;
        }

        public void Interact()
        {
            if (Falling || Paused || InventoryOpen || Spells.Open || Run.Phase != ExpeditionPhase.InField) return;
            if (Aboard)
            {
                LeaveTransport();
                return;
            }
            var (pickup, ammo, rounds) = InteractionTarget();
            if (Forward(Order.Interact, pickup == null ? -1 : pickups.IndexOf(pickup))) return;
            if (rounds > 0)
            {
                CollectAmmo(ammo, rounds);
                return;
            }
            if (pickup != null && Run.Collect(pickup.Sample))
            {
                pickup.Stow();
                Signal(Gesture.Gather);
                pickupToRetry = null;
            }
            else
            {
                var transport = NearbyTransport();
                if (transport && transport.Board(explorer))
                {
                    Ride = transport;
                    RefreshControls();
                }
                else if (NearbySurvey() is Transform site) surveyed.Add(site);
                else if (NearbyTonicTarget() is TonicStack stock)
                    CollectTonics(stock, FittingTonics(stock));
            }
        }

        public void LeaveTransport()
        {
            if (Forward(Order.Leave)) return;
            if (Paused || !Ride || !Ride.Leave(explorer)) return;
            Ride = null;
            RefreshControls();
        }

        public void ConfirmDeparture()
        {
            if (Forward(Order.Depart)) return;
            if (Paused || !Ride || Run.Phase != ExpeditionPhase.InField) return;
            if (Ride.Arrived) FinishDeparture();
            else if (Ride.Depart()) RefreshControls();
        }

        public void AdvanceDeparture(float seconds)
        {
            if (Paused || !Ride || !Ride.Moving || Ride.Arrived || Run.Phase != ExpeditionPhase.InField) return;
            Ride.Advance(seconds);
            if (Ride.Arrived) FinishDeparture();
        }

        void FinishDeparture()
        {
            if (!Run.Extract()) return;
            if (!Shared) ClearDroppedTonics();
            RefreshControls();
        }

        bool FindDropGround(out RaycastHit hit)
        {
            var feet = explorer.transform.position + Vector3.up * 0.25f;
            return Physics.Raycast(feet, Vector3.down, out hit, Mathf.Infinity,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        void ClearDroppedTonics()
        {
            foreach (var pile in droppedTonics) pile.Remove();
            droppedTonics.Clear();
        }

        bool OwnsTonic(TonicStack stock) => stock == Run.Inventory.HealthTonics ||
            (SelectedRole == ExplorerRole.Mage && stock == Run.Inventory.ManaTonics);

        TonicPickup ClosestTonic(TonicStack stock, Vector3 origin, float range)
        {
            TonicPickup closest = null;
            float best = range * range;
            foreach (var pile in droppedTonics)
            {
                if (pile.Stock != GroundStock(stock)) continue;
                float distance = (pile.Ground - origin).sqrMagnitude;
                if (distance > best) continue;
                closest = pile;
                best = distance;
            }
            return closest;
        }

        public int NearbyTonicCount(TonicStack stock)
        {
            int count = 0;
            float range = rules.interactionRange;
            Vector3 position = explorer.transform.position;
            foreach (var pile in droppedTonics)
                if (pile.Stock == GroundStock(stock) && (pile.Ground - position).sqrMagnitude <= range * range)
                    count += pile.Count;
            return count;
        }

        internal int FittingTonics(TonicStack stock) =>
            Run.Inventory.FittingCount(NearbyTonicCount(stock), stock.UnitMassKg);

        // Samples, vehicles and surveys keep their existing E action when bottles are set down nearby.
        internal TonicStack NearbyTonicTarget()
        {
            Vector3 position = explorer.transform.position;
            var health = ClosestTonic(Run.Inventory.HealthTonics, position, rules.interactionRange);
            var mana = ClosestTonic(Run.Inventory.ManaTonics, position, rules.interactionRange);
            if (health == null) return mana == null ? null : Run.Inventory.ManaTonics;
            if (mana == null) return Run.Inventory.HealthTonics;
            return (health.Ground - position).sqrMagnitude <= (mana.Ground - position).sqrMagnitude
                ? Run.Inventory.HealthTonics : Run.Inventory.ManaTonics;
        }

        Vector3 BottlePosition(bool health, Vector3 feet)
        {
            // Separate the two colours without placing a bottle through a wall or over a ledge.
            var player = explorer.transform;
            Vector3 start = feet + Vector3.up * 0.5f;
            Vector3 end = start + player.forward * 0.55f + player.right * (health ? -0.2f : 0.2f);
            if (!Physics.Linecast(start, end, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                Physics.Raycast(end, Vector3.down, out var hit, 1f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                hit.normal.y > 0.5f && (hit.point - player.position).sqrMagnitude <= rules.interactionRange * rules.interactionRange)
                return hit.point;
            return feet;
        }

        public bool DropTonics(TonicStack stock, int count)
        {
            if (!InventoryOpen || !CanManageTonics || !OwnsTonic(stock) || count <= 0 || count > stock.Count ||
                !FindDropGround(out var hit)) return false;
            bool health = stock == Run.Inventory.HealthTonics;
            if (Forward(health ? Order.DropHealth : Order.DropMana, count)) return true;
            Vector3 position = BottlePosition(health, hit.point);
            var pile = ClosestTonic(stock, position, 0.45f);
            if (pile == null)
            {
                pile = new TonicPickup(GroundStock(stock), health, position, WorldRoot, sampleCanister.GetComponent<Renderer>().sharedMaterial);
                droppedTonics.Add(pile);
            }
            stock.MoveToGround(count);
            pile.Count += count;
            return true;
        }

        public bool PickUpTonics(TonicStack stock, int count) =>
            InventoryOpen && CanManageTonics && CollectTonics(stock, count);

        bool CollectTonics(TonicStack stock, int count)
        {
            if (!OwnsTonic(stock) || count <= 0 || count > FittingTonics(stock)) return false;
            if (Forward(stock == Run.Inventory.HealthTonics ? Order.TakeHealth : Order.TakeMana, count)) return true;
            // Validate the entire request before taking from the nearest matching piles.
            int remaining = count;
            while (remaining > 0)
            {
                var pile = ClosestTonic(stock, explorer.transform.position, rules.interactionRange);
                int take = Mathf.Min(remaining, pile.Count);
                remaining -= take;
                pile.Count -= take;
                if (pile.Count == 0)
                {
                    droppedTonics.Remove(pile);
                    pile.Remove();
                }
            }
            stock.MoveToPack(count);
            Signal(Gesture.Gather);
            return true;
        }

        public bool DropReserve(int count)
        {
            if (!InventoryOpen || Paused || Run.Phase != ExpeditionPhase.InField ||
                count <= 0 || count > Weapon.Reserve || !FindDropGround(out var hit)) return false;
            if (Forward(Order.DropSupply, count)) return true;
            var box = ClosestAmmo(hit.point, 0.45f);
            if (box == null)
            {
                box = new AmmoPickup(hit.point, WorldRoot, sampleCanister.GetComponent<Renderer>().sharedMaterial);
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
            if (count <= 0 || count > CollectibleRounds(box)) return false;
            if (Forward(Order.TakeSupply, count)) return true;
            if (!Weapon.ChangeReserve(count)) return false;
            Signal(Gesture.Gather);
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
            if (Forward(Order.DropSample, pickups.IndexOf(pickup))) return true;
            if (!Run.Drop(sample)) return false;
            pickup.Place(hit.point);
            return true;
        }

        public void SetInventoryOpen(bool open, bool withMap = true)
        {
            if (Falling || Paused || Aboard || Spells.Open || Run.Phase != ExpeditionPhase.InField) return;
            if (open)
            {
                var target = NearestPickup();
                if (target != null && !CanCollect(target))
                    pickupToRetry = target;
            }
            InventoryOpen = open;
            showMap = open && withMap;
            RefreshControls();
        }

        public bool Exposed
        {
            get
            {
                if (Aboard || Run.Phase != ExpeditionPhase.InField) return false;
                var position = explorer.transform.position + Vector3.up * 0.5f;
                foreach (var hazard in hazards)
                    if (hazard.bounds.Contains(position)) return true;
                return false;
            }
        }

        public void ResolveHazard(float now)
        {
            if (Replica || (Paused && !Shared) || now < nextDamage || !Exposed) return;
            nextDamage = now + rules.hazardInterval;
            ApplyExplorerDamage(rules.hazardDamage, "Exposure! Leave the amber ground.");
        }

        public void ApplyExplorerDamage(int damage, string message, bool causesBleeding = false)
        {
            if (Replica || (Paused && !Shared) || Aboard || !Run.ApplyDamage(damage, causesBleeding)) return;
            damageMessage = message;
            warningUntil = Time.time + 0.8f;
            if (Run.Phase == ExpeditionPhase.Lost)
            {
                EndFall();
                InventoryOpen = false;
                if (!Shared) ClearDroppedTonics();
                Paused = false;
                Spells.Reset();
                RefreshControls();
            }
        }

        public string DamageNotice => Time.time < warningUntil ? damageMessage : "";

        public void SetPaused(bool value)
        {
            if (Run.Phase != ExpeditionPhase.InField) return;
            InventoryOpen = false;
            Paused = value;
            if (!Shared) tumble?.Pause(value);
            if (Spells.Open) Spells.Cancel();
            else RefreshControls();
        }

        internal void RefreshControls()
        {
            if (proxy)
            {
                Weapon.SetEquipped(OnFoot && !InventoryOpen);
                return;
            }
            if (Aboard || Run.Phase != ExpeditionPhase.InField) lighting.SetFlashlight(false);
            bool active = OnFoot && !Paused && !InventoryOpen && !Spells.Open;
            if (!active) ReleaseTrigger();
            if (!active) explorer.ResetCameraMotion();
            if (!Shared && (Paused || Aboard || Run.Phase != ExpeditionPhase.InField))
                foreach (var creature in creatures) creature.Suspend();
            Weapon.SetEquipped(active);
            if (active) controlsOpenedFrame = Time.frameCount;
            SetCursor(active || (Falling && !Paused));
        }

        internal static void SetCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        void OnDisable()
        {
            LeaveHall();
            if (explorer) explorer.ResetCameraMotion();
            party?.StopTalking();
            lighting?.SetFlashlight(false);
            foreach (var creature in creatures) if (creature) creature.Suspend();
            SetCursor(false);
        }

        void OnDestroy()
        {
            tumble?.Dispose();
            grove?.Dispose();
            if (proxy) return;
            party?.Dispose();
            if (explorer) explorer.SprintStep -= OnSprintStep;
            if (Weapon) Weapon.ShotSound -= OnShotSound;
            lighting?.Release();
            if (navigation.valid) navigation.Remove();
        }
    }
}
