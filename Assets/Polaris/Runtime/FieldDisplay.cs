using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace Polaris
{
    [RequireComponent(typeof(UIDocument))]
    public sealed class FieldDisplay : MonoBehaviour
    {
        public FieldTrial trial;
        internal OptionsMenu Options { get; private set; }
        GameOptions displayedOptions;
        int displayedBindings;
        VisualElement screen, hud, pack, weaponHud;
        ScrollView panel;
        Label reticle, ammoCount, weaponState, creatureHit;
        Label gearTitle;
        ItemIcon hudGear, packGear;
        VisualElement lampRow;
        VisualElement reloadRing, hallReload;
        float reloadProgress;
        VisualElement packItems;
        Label packLoad, packBreakdown, carryWeight, packHealth;
        TonicDisplay healthTonics, manaTonics;
        VisualElement groundAmmo;
        Label reserveTotal, groundTotal;
        SliderInt dropCount, takeCount;
        Button dropAmmo, takeAmmo;
        Button closePack;
        int packRevision = -1;
        Label kicker, heading, description, campResearch, report, objective, notice;
        Button action;
        Button closeSetup;
        VisualElement hall, hallReticle;
        Label hallStatus, hallRecords, hallRadio, hallFeedback, hallPrompt, hallKit, hallVitals, hallHints;
        VisualElement campPack;
        Label campPackStatus;
        Button upgradePack;
        Button buyCase;
        Label caseDetail;
        Button fighter, mage;
        Button day, night;
        VisualElement timePlan;
        Label timeDetail;
        Label fieldRole, fatiguePercent, packFatigue, seatFatigue;
        VisualElement fieldCorner, fatiguePanel, fatigueFill;
        int offeredPackLevel;
        FieldMap map;
        CampLoadoutDisplay loadout;
        VisualElement room, roomMode, joinRow, supplies;
        TextField address;
        Button hostRoom, joinRoom, leaveRoom;
        Button internetMode, lanMode, copyCode;
        bool lan, copied;
        string lastAddress = "127.0.0.1", lastCode = "";
        Label roomStatus;
        Label roomRadio,fieldRadio;
        internal bool EditingAddress => address?.panel?.focusController.focusedElement is VisualElement focus &&
            (focus == address || address.Contains(focus));
        public bool EditingLoadout => loadout != null && loadout.Editing;
        SpellWheel wheel;
        VisualElement ride, fade;
        FieldConditions conditions;
        Label bearing, route, rideStatus;
        Label flashlight;
        Button depart, leave;
        float blackout;
        static readonly string[] Headings = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

        void OnEnable()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            if (Options?.Root != root) Options = new OptionsMenu(root);
            map = new FieldMap(root);
            room = root.Q("room");
            roomMode = root.Q("room-mode");
            joinRow = root.Q("join-row");
            supplies = root.Q("loadout");
            address = root.Q<TextField>("host-address");
            roomStatus = root.Q<Label>("room-status");
            roomRadio = root.Q<Label>("room-radio");
            fieldRadio = root.Q<Label>("field-radio");
            hostRoom = root.Q<Button>("host-room");
            joinRoom = root.Q<Button>("join-room");
            leaveRoom = root.Q<Button>("leave-room");
            internetMode = root.Q<Button>("internet-mode");
            lanMode = root.Q<Button>("lan-mode");
            copyCode = root.Q<Button>("copy-code");
            internetMode.clicked += SelectInternet;
            lanMode.clicked += SelectLan;
            copyCode.clicked += CopyCode;
            SetMode(false);
            hostRoom.clicked += HostRoom;
            joinRoom.clicked += JoinRoom;
            leaveRoom.clicked += LeaveRoom;
            loadout = new CampLoadoutDisplay(root);
            wheel = new SpellWheel(root);
            conditions = new FieldConditions(root);
            fieldRole = root.Q<Label>("field-role");
            fieldCorner = root.Q("field-corner");
            fatiguePanel = root.Q("fatigue-panel");
            fatiguePercent = root.Q<Label>("fatigue-percent");
            packFatigue = root.Q<Label>("pack-fatigue");
            seatFatigue = root.Q<Label>("seat-fatigue");
            fatigueFill = root.Q("fatigue-fill");
            bearing = root.Q<Label>("bearing");
            flashlight = root.Q<Label>("flashlight");
            ride = root.Q("ride");
            fade = root.Q("fade");
            route = root.Q<Label>("route");
            rideStatus = root.Q<Label>("ride-status");
            depart = root.Q<Button>("depart");
            leave = root.Q<Button>("leave");
            depart.clicked += Depart;
            leave.clicked += Leave;
            screen = root.Q("screen");
            panel = root.Q<ScrollView>("panel");
            hud = root.Q("hud");
            reticle = root.Q<Label>("reticle");
            reloadRing = root.Q("reload-ring");
            reloadRing.generateVisualContent += DrawReloadRing;
            hallReload = root.Q("hall-reload");
            hallReload.generateVisualContent += DrawReloadRing;
            creatureHit = root.Q<Label>("creature-hit");
            weaponHud = root.Q("weapon-hud");
            gearTitle = root.Q<Label>("gear-title");
            hudGear = ItemIcon.Attach(root.Q("hud-gear"), "hud-gear-icon", ItemMark.Field);
            packGear = ItemIcon.Attach(root.Q("pack-gear"), "pack-gear-icon", ItemMark.Field);
            lampRow = root.Q("lamp-row");
            ItemIcon.Attach(lampRow, "lamp-icon", ItemMark.Lamp);
            ItemIcon.Attach(root.Q("health-tonic-actions"), "health-icon", ItemMark.Health);
            ItemIcon.Attach(root.Q("tonic-actions"), "mana-icon", ItemMark.Mana);
            ItemIcon.Attach(root.Q("pack-reserve"), "reserve-icon", ItemMark.Supply);
            ItemIcon.Attach(root.Q("ground-ammo"), "ground-icon", ItemMark.Supply);
            ammoCount = root.Q<Label>("ammo-count");
            weaponState = root.Q<Label>("weapon-state");
            pack = root.Q("pack");
            packItems = root.Q("pack-items");
            packLoad = root.Q<Label>("pack-load");
            packHealth = root.Q<Label>("pack-health");
            healthTonics = new TonicDisplay(root, "health-tonic", "Health", "HP", 3);
            manaTonics = new TonicDisplay(root, "tonic", "Mana", "MP", 2);
            healthTonics.Drink.clicked += DrinkHealthTonic;
            manaTonics.Drink.clicked += DrinkManaTonic;
            packBreakdown = root.Q<Label>("pack-breakdown");
            groundAmmo = root.Q("ground-ammo");
            reserveTotal = root.Q<Label>("reserve-total");
            groundTotal = root.Q<Label>("ground-total");
            dropCount = root.Q<SliderInt>("drop-count");
            takeCount = root.Q<SliderInt>("take-count");
            dropAmmo = root.Q<Button>("drop-ammo");
            takeAmmo = root.Q<Button>("take-ammo");
            dropAmmo.clicked += DropAmmo;
            takeAmmo.clicked += TakeAmmo;
            carryWeight = root.Q<Label>("carry-weight");
            closePack = root.Q<Button>("close-pack");
            closePack.clicked += ClosePack;
            packRevision = -1;
            kicker = root.Q<Label>("kicker");
            heading = root.Q<Label>("heading");
            description = root.Q<Label>("description");
            campResearch = root.Q<Label>("camp-research");
            campPack = root.Q("camp-pack");
            campPackStatus = root.Q<Label>("camp-pack-status");
            upgradePack = root.Q<Button>("upgrade-pack");
            upgradePack.clicked += UpgradePack;
            buyCase = root.Q<Button>("buy-case");
            caseDetail = root.Q<Label>("case-detail");
            buyCase.clicked += BuyCase;
            fighter = root.Q<Button>("fighter");
            mage = root.Q<Button>("mage");
            fighter.clicked += SelectFighter;
            mage.clicked += SelectMage;
            timePlan = root.Q("time-plan");
            timeDetail = root.Q<Label>("time-detail");
            day = root.Q<Button>("day");
            night = root.Q<Button>("night");
            day.clicked += SelectDay;
            night.clicked += SelectNight;
            report = root.Q<Label>("report");
            objective = root.Q<Label>("objective");
            notice = root.Q<Label>("notice");
            action = root.Q<Button>("action");
            closeSetup = root.Q<Button>("close-setup");
            closeSetup.clicked += CloseSetup;
            hall = root.Q("hall");
            hallReticle = root.Q("hall-dot");
            hallStatus = root.Q<Label>("hall-status");
            hallKit = root.Q<Label>("hall-kit");
            hallVitals = root.Q<Label>("hall-vitals");
            hallHints = root.Q<Label>("hall-hints");
            hallRecords = root.Q<Label>("hall-records");
            hallRadio = root.Q<Label>("hall-radio");
            hallFeedback = root.Q<Label>("hall-feedback");
            hallPrompt = root.Q<Label>("hall-prompt");
            action.clicked += Act;
        }

        void OnDisable()
        {
            Options?.Close(true);
            if (reloadRing != null) reloadRing.generateVisualContent -= DrawReloadRing;
            if (hallReload != null) hallReload.generateVisualContent -= DrawReloadRing;
            conditions?.Detach();
            if (hostRoom != null) hostRoom.clicked -= HostRoom;
            if (joinRoom != null) joinRoom.clicked -= JoinRoom;
            if (leaveRoom != null) leaveRoom.clicked -= LeaveRoom;
            if (internetMode != null) internetMode.clicked -= SelectInternet;
            if (lanMode != null) lanMode.clicked -= SelectLan;
            if (copyCode != null) copyCode.clicked -= CopyCode;
            loadout?.Detach();
            wheel?.Detach();
            healthTonics?.Detach();
            manaTonics?.Detach();
            if (healthTonics != null) healthTonics.Drink.clicked -= DrinkHealthTonic;
            if (manaTonics != null) manaTonics.Drink.clicked -= DrinkManaTonic;
            if (depart != null) depart.clicked -= Depart;
            if (leave != null) leave.clicked -= Leave;
            if (action != null) action.clicked -= Act;
            if (closeSetup != null) closeSetup.clicked -= CloseSetup;
            if (closePack != null) closePack.clicked -= ClosePack;
            if (dropAmmo != null) dropAmmo.clicked -= DropAmmo;
            if (takeAmmo != null) takeAmmo.clicked -= TakeAmmo;
            if (upgradePack != null) upgradePack.clicked -= UpgradePack;
            if (buyCase != null) buyCase.clicked -= BuyCase;
            if (fighter != null) fighter.clicked -= SelectFighter;
            if (mage != null) mage.clicked -= SelectMage;
            if (day != null) day.clicked -= SelectDay;
            if (night != null) night.clicked -= SelectNight;
        }

        void ClosePack() => trial.SetInventoryOpen(false);
        void DrinkHealthTonic()
        {
            if (trial.UseHealthTonic()) Render(trial);
        }

        void DrinkManaTonic()
        {
            if (trial.UseManaTonic()) Render(trial);
        }
        void Depart() => trial.ConfirmDeparture();
        void Leave() => trial.LeaveTransport();
        void DropAmmo()
        {
            if (trial.DropReserve(dropCount.value)) Render(trial);
        }

        void TakeAmmo()
        {
            if (trial.PickUpReserve(takeCount.value)) Render(trial);
        }

        public void UpgradePack() => trial.TryUpgradePack(offeredPackLevel);
        void BuyCase() => trial.TryBuyDampingCase();
        void SelectFighter() => trial.SelectRole(ExplorerRole.Fighter);
        void SelectMage() => trial.SelectRole(ExplorerRole.Mage);
        void SelectDay() => trial.SelectTime(ExpeditionTime.Day);
        void SelectNight() => trial.SelectTime(ExpeditionTime.Night);

        static void RenderTransfer(SliderInt slider, Button button, int limit, float unitMass, string action, string unavailable)
        {
            int count = limit > 0 ? Mathf.Clamp(slider.value, 1, limit) : 0;
            slider.lowValue = limit > 1 ? 1 : 0;
            slider.highValue = Mathf.Max(1, limit);
            if (slider.value != count) slider.SetValueWithoutNotify(count);
            slider.SetEnabled(limit > 1);
            button.SetEnabled(limit > 0);
            button.text = limit > 0 ? $"{action} {count}   •   {count * unitMass:0.0##} kg" : unavailable;
        }

        sealed class TonicDisplay
        {
            readonly VisualElement row;
            readonly Label count, detail;
            readonly VisualElement dropRow, takeRow;
            readonly Label ground;
            readonly SliderInt dropCount, takeCount;
            readonly Button drop, take;
            FieldTrial field;
            TonicStack stock;
            readonly string resource, unit;
            readonly int key;
            public Button Drink { get; }

            public TonicDisplay(VisualElement root, string id, string resource, string unit, int key)
            {
                this.resource = resource;
                this.unit = unit;
                this.key = key;
                row = root.Q(id + "-row");
                count = root.Q<Label>(id + "-count");
                detail = root.Q<Label>(id + "-detail");
                Drink = root.Q<Button>("use-" + id);
                dropRow = root.Q(id + "-drop-row");
                takeRow = root.Q(id + "-take-row");
                ground = root.Q<Label>(id + "-ground");
                dropCount = root.Q<SliderInt>(id + "-drop-count");
                takeCount = root.Q<SliderInt>(id + "-take-count");
                drop = root.Q<Button>(id + "-drop");
                take = root.Q<Button>(id + "-take");
                drop.clicked += Drop;
                take.clicked += Take;
            }

            public void Detach()
            {
                drop.clicked -= Drop;
                take.clicked -= Take;
            }

            void Drop()
            {
                if (field.DropTonics(stock, dropCount.value)) field.display.Render(field);
            }

            void Take()
            {
                if (field.PickUpTonics(stock, takeCount.value)) field.display.Render(field);
            }

            public void Render(FieldTrial field, TonicStack stock, bool visible, bool canDrink)
            {
                this.field = field;
                this.stock = stock;
                bool inPack = field.InventoryOpen;
                row.style.display = visible && inPack ? DisplayStyle.Flex : DisplayStyle.None;
                if (!visible || !inPack) return;
                int nearby = field.NearbyTonicCount(stock);
                bool empty = stock.Count == 0;
                string name = $"{resource} tonic ×{stock.Count}";
                string amount = $"+{stock.NextRecovery:0.##} {unit}";
                string reset = stock.ResetIn > 0 ? $"Full strength in {Mathf.CeilToInt(stock.ResetIn)} s" : "";
                string gain = stock.LastGain > 0 ? $"\nRestored {stock.LastGain:0.##} {unit}" : "";
                count.text = $"{name}   •   {stock.MassKg:0.0##} kg";
                Drink.text = empty ? "Empty" : canDrink ? GameOptions.Hint($"Drink   [{key}]") : $"{resource} full";
                Drink.SetEnabled(canDrink);
                string timing = reset.Length > 0 ? reset : $"Repeat within {stock.ResetSeconds:0.#} s for 10% less";
                detail.text = (empty && nearby == 0 ? "None nearby. Resupplied next expedition." :
                    $"Next dose   {amount}    •    {timing}") + gain;
                dropRow.style.display = empty ? DisplayStyle.None : DisplayStyle.Flex;
                takeRow.style.display = nearby > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                RenderTransfer(dropCount, drop, stock.Count, stock.UnitMassKg, "Drop", "Empty");
                ground.text = $"Ground ×{nearby}";
                RenderTransfer(takeCount, take, field.FittingTonics(stock), stock.UnitMassKg, "Take", "Too heavy");
            }
        }

        void RenderPack(FieldInventory inventory, FieldCarbine weapon)
        {
            // Ammo can change between visits without changing any sample rows.
            RenderWeight(packLoad, inventory, $"{inventory.Items.Count} / {inventory.Capacity} slots   •   ");
            packGear.Mark = ItemIcon.For(weapon.Gear);
            packBreakdown.text = $"{FieldKit.Title(weapon.Gear)}   {weapon.CarbineMassKg:0.0##} kg     •     Samples   {inventory.SampleMassKg:0.0##} kg\n" +
                $"Ammo   {weapon.Loaded} loaded + {weapon.Reserve} reserve   •   {weapon.AmmoMassKg:0.0##} kg";
            reserveTotal.text = $"Reserve   {weapon.Reserve}";
            RenderTransfer(dropCount, dropAmmo, weapon.Reserve, weapon.RoundMassKg, "Drop", "No reserve");
            var box = trial.NearbyAmmo();
            groundAmmo.style.display = box == null ? DisplayStyle.None : DisplayStyle.Flex;
            if (box != null)
            {
                groundTotal.text = $"Ground   {box.Count}";
                RenderTransfer(takeCount, takeAmmo, trial.CollectibleRounds(box), weapon.RoundMassKg, "Take", "Too heavy");
            }
            if (packRevision == inventory.Revision) return;
            packRevision = inventory.Revision;
            packItems.Clear();
            if (inventory.Items.Count == 0) packItems.Add(new Label("No samples in your pack."));
            foreach (var item in inventory.Items)
            {
                var row = new VisualElement();
                row.AddToClassList("pack-row");
                row.Add(new ItemIcon(ItemIcon.Sample(item.Id)) { name = "sample-icon-" + item.Id });
                var info = new VisualElement();
                info.AddToClassList("pack-item-info");
                var name = new Label(item.Name);
                name.AddToClassList("pack-item-name");
                var details = new Label($"{item.MassKg:0.0} kg   •   Integrity {item.Integrity:0}%   •   Value {item.Value}");
                details.AddToClassList("pack-details");
                info.Add(name);
                info.Add(details);
                row.Add(info);
                var drop = new Button(() => trial.Drop(item)) { text = "Drop" };
                drop.AddToClassList("drop-item");
                row.Add(drop);
                packItems.Add(row);
            }
        }

        static void RenderWeight(Label label, FieldInventory inventory, string prefix)
        {
            float fraction = inventory.LoadFraction;
            bool heavy = fraction >= FieldInventory.HeavyFraction;
            string state = heavy ? "   •   Heavy (no sprint)" : fraction > FieldInventory.UnburdenedFraction ? "   •   Loaded" : "";
            label.text = $"{prefix}{inventory.MassKg:0.0##} / {inventory.WeightLimitKg:0.0##} kg{state}";
            label.EnableInClassList("heavy", heavy);
        }

        void RenderFatigue(FieldTrial field)
        {
            var explorer = field.explorer;
            bool slowing = explorer.Fatigue > FieldExplorer.SlowdownStarts;
            bool tired = slowing || explorer.Exhausted;
            string state = explorer.Exhausted ? $"No sprint until fatigue falls to {FieldExplorer.SprintRecovery:0}%"
                : slowing ? "Moving slower" : "";
            float percent = explorer.Exhausted ? Mathf.Ceil(explorer.Fatigue) : Mathf.Floor(explorer.Fatigue);
            if (field.Aboard || field.InventoryOpen)
            {
                var label = field.Aboard ? seatFatigue : packFatigue;
                label.text = $"Fatigue   {percent:0}%" + (tired ? "   •   " + state : "");
                label.EnableInClassList("tired", tired);
                return;
            }
            fatiguePercent.text = $"{percent:0}%";
            fatigueFill.style.width = Length.Percent(explorer.Fatigue);
            fatiguePanel.EnableInClassList("tired", tired);
        }

        void SelectInternet() => SetMode(false);
        void SelectLan() => SetMode(true);
        void SetMode(bool local)
        {
            if (lan != local) trial?.party?.ClearNotice();
            if (lan) lastAddress = address.value;
            else lastCode = address.value;
            lan = local;
            internetMode.EnableInClassList("selected", !lan);
            lanMode.EnableInClassList("selected", lan);
            address.SetValueWithoutNotify(lan ? lastAddress : lastCode);
            address.textEdition.placeholder = lan ? "Host IPv4" : "Room code";
            address.tooltip = lan ? "Host IPv4 address" : "Paste the code from your host";
        }
        void HostRoom()
        {
            copied = false;
            if (lan) trial.party.Open(true,"");
            else _ = trial.party.OpenInternet(true,"");
        }
        void JoinRoom()
        {
            if (lan) trial.party.Open(false,address.value);
            else _ = trial.party.OpenInternet(false,address.value);
        }
        void CopyCode()
        {
            if (string.IsNullOrEmpty(trial.party.JoinCode)) return;
            GUIUtility.systemCopyBuffer = trial.party.JoinCode;
            copied = true;
        }
        void LeaveRoom() => trial.party.Close();

        internal void RenderParty(FieldTrial field)
        {
            var p = field.party;
            if (p == null) return;
            if (field.WalkingLobby)
            {
                fieldRadio.style.display = DisplayStyle.None;
                hallRadio.style.display = p.RadioAvailable ? DisplayStyle.Flex : DisplayStyle.None;
                if (p.RadioAvailable)
                {
                    string state = p.Guest ? (p.Ready ? "Ready" : "Not ready") : (p.CanStart ? "Team ready" : "Waiting for team");
                    hallRadio.text = $"P{p.Slot+1}    /    {p.Count} in room    •    {state}    •    {p.RadioCaption()}";
                }
                return;
            }
            bool active = field.Run.Phase == ExpeditionPhase.InField;
            bool fieldView = active && !field.Paused;
            fieldRadio.style.display = p.RadioAvailable && fieldView ? DisplayStyle.Flex : DisplayStyle.None;
            roomRadio.style.display = p.RadioAvailable && !fieldView ? DisplayStyle.Flex : DisplayStyle.None;
            if (p.RadioAvailable)
            {
                var label = fieldView ? fieldRadio : roomRadio;
                label.text = p.RadioCaption();
                label.EnableInClassList("transmitting",p.Transmitting);
            }
            room.style.display = !active || (field.Paused && p.Online) ? DisplayStyle.Flex : DisplayStyle.None;
            if (active && !field.Paused) return;
            bool busy = p.Online || p.Connecting;
            roomMode.style.display = joinRow.style.display = busy ? DisplayStyle.None : DisplayStyle.Flex;
            leaveRoom.style.display = busy ? DisplayStyle.Flex : DisplayStyle.None;
            leaveRoom.text = p.Connecting ? "Cancel" : p.Guest ? "Leave room" : "Close room for everyone";
            bool share = !string.IsNullOrEmpty(p.JoinCode) && !p.Running;
            copyCode.style.display = share ? DisplayStyle.Flex : DisplayStyle.None;
            if (share) copyCode.text = $"{p.JoinCode}     /     {(copied ? "Copied" : "Copy code")}";
            bool locked = p.Ready || p.Running;
            supplies.SetEnabled(!locked);
            fighter.SetEnabled(!locked);
            mage.SetEnabled(!locked);
            campPack.SetEnabled(!locked);
            timePlan.SetEnabled(!p.Guest && !p.Running);
            if (p.Connecting)
            {
                roomStatus.text = p.Notice;
                action.SetEnabled(false);
                return;
            }
            string tip = lan ? "Share the host IPv4 address on your local network." :
                "Host to get a code, or enter a friend's code and join. Deploy plays solo.";
            roomStatus.text = p.Online ? $"{p.Notice}\n{p.Count} / 4    {p.Roster}" :
                (string.IsNullOrEmpty(p.Notice) ? tip : p.Notice);
            if (!p.Online) return;
            if (field.Paused) heading.text = "Team menu";
            if (field.Paused)
            {
                description.text = "The team expedition continues while this menu is open.";
                return;
            }
            action.text = p.Running ? "Waiting for the team" : p.Guest ?
                (p.Ready ? "Cancel ready" : "Ready   [Enter]") : "Deploy team   [Enter]";
            action.SetEnabled(p.Guest ? !p.Running && p.Slot > 0 && (p.Ready || field.LoadoutFits) : p.CanStart);
            if (!p.Running) roomStatus.text += p.Guest ? "\nChoose your pack and press Ready. The host selects the time." :
                "\nDeploy when everyone is ready. Joining closes during exploration.";
        }

        void CloseSetup() => trial.SetSetupOpen(false);

        void Act()
        {
            if (trial.Paused) trial.SetPaused(false);
            else trial.Deploy();
        }

        void RenderRide(FieldTrial field, bool visible)
        {
            var truck = field.Ride;
            ride.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (visible)
            {
                route.text = $"POLARIS   /   {truck.direction.ToUpperInvariant()} TRANSPORT     {truck.Occupancy}/{truck.Capacity}";
                rideStatus.text = truck.Arrived ? "Camp save failed. Retry to finish recovery." :
                    truck.Moving ? "Returning to Camp Polaris" :
                    $"Samples aboard   {field.Run.Inventory.Items.Count}   •   Sites surveyed   {field.SurveyCount}";
                depart.text = truck.Arrived ? "Retry save   [Enter]" : "Depart   [Enter]";
                depart.style.display = !truck.Moving || truck.Arrived ? DisplayStyle.Flex : DisplayStyle.None;
                leave.style.display = truck.Moving ? DisplayStyle.None : DisplayStyle.Flex;
            }
            if (field.Run.Phase == ExpeditionPhase.Extracted)
                blackout = Mathf.MoveTowards(blackout, 0f, Time.unscaledDeltaTime * 2f);
            else blackout = visible && !truck.Arrived ? truck.Fade : 0f;
            fade.style.display = blackout > 0f ? DisplayStyle.Flex : DisplayStyle.None;
            fade.style.opacity = blackout;
        }

        static string RouteHint(FieldTrial field)
        {
            var player = field.explorer.transform;
            string facing = Headings[Mathf.RoundToInt(player.eulerAngles.y / 45f) % 8];
            float nearest = float.PositiveInfinity;
            string direction = "";
            foreach (var truck in field.transports)
            {
                if (truck.Moving) continue;
                float distance = Vector3.Distance(player.position, truck.transform.position);
                if (distance >= nearest) continue;
                nearest = distance;
                direction = truck.direction;
            }
            return direction.Length == 0 ? $"Facing {facing}    •    All transports departed" :
                $"Facing {facing}    •    Nearest truck   {direction}   {nearest:0} m";
        }

        public void Render(FieldTrial field)
        {
            if (displayedOptions != GameOptions.Current || displayedBindings != GameOptions.Current.BindingRevision)
            {
                displayedOptions=GameOptions.Current;
                displayedBindings=displayedOptions.BindingRevision;
                var root=Options.Root;
                leave.text=GameOptions.Hint("Get out   [E]");
                root.Q<Label>("hall-setup").text=GameOptions.Hint("[Tab]   Expedition setup   /   Team   /   Deploy");
                root.Q<Label>("hall-keys").text=GameOptions.Hint("[R] Reload     [G] Refill kit     [Backspace] Reset drill");
                root.Q<Label>("spell-navigation").text=GameOptions.Hint("Right click to go back     •     [Q] or Esc to cancel     •     The field stays active");
            }
            var run = field.Run;
            bool active = run.Phase == ExpeditionPhase.InField;
            if (screen.ClassListContains("setup-open") != field.SetupOpen)
            {
                screen.EnableInClassList("setup-open",field.SetupOpen);
                panel.scrollOffset = Vector2.zero;
                if (!field.SetupOpen) panel.focusController?.focusedElement?.Blur();
            }
            hall.style.display = field.WalkingLobby && !field.Hall.Spells.Open ? DisplayStyle.Flex : DisplayStyle.None;
            if (field.WalkingLobby)
            {
                panel.style.display = hud.style.display = fade.style.display = DisplayStyle.None;
                wheel.Render(field);
                var h=field.Hall;
                var kit=h.Gear;
                hallReticle.style.display = kit.Aiming ? DisplayStyle.None : DisplayStyle.Flex;
                bool mage=h.Role==ExplorerRole.Mage;
                hallKit.text=$"{FieldKit.Title(kit.Gear)}    {kit.Loaded} / {kit.Reserve}    •    {h.Pack.MassKg:0.##} / {h.Pack.WeightLimitKg:0.#} kg";
                hallVitals.text=$"Practice HP   {h.Trial.Health:0}/{h.Trial.MaxHealth}    •    [3] Tonics   {h.Pack.HealthTonics.Count}";
                if(mage) hallVitals.text+=$"\nMP   {h.Motor.Mana:0}/{h.Motor.MaxMana}    •    [2] Tonics   {h.Pack.ManaTonics.Count}";
                hallHints.text=mage ? (h.Spells.Message.Length>0 ? h.Spells.Message :
                    h.Spells.Prepared.HasValue ? $"{h.Spells.Prepared}    [F] Cast    [1] Repeat" : "[Q] Compose a practice spell") : "";
                hallVitals.text=GameOptions.Hint(hallVitals.text);
                hallHints.text=GameOptions.Hint(hallHints.text);
                hallHints.style.display=mage ? DisplayStyle.Flex : DisplayStyle.None;
                reloadProgress=kit.ReloadProgress;
                hallReload.style.display=kit.Reloading ? DisplayStyle.Flex : DisplayStyle.None;
                if(kit.Reloading) hallReload.MarkDirtyRepaint();
                hallStatus.text = field.Hall.Status;
                hallRecords.text = field.Hall.RecordsText;
                hallFeedback.text = field.Hall.Feedback;
                hallFeedback.style.display = hallFeedback.text.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
                hallPrompt.text = GameOptions.Hint(field.Hall.Prompt);
                return;
            }
            closeSetup.style.display = field.SetupOpen ? DisplayStyle.Flex : DisplayStyle.None;
            bool fieldView = active && !field.Paused;
            panel.style.display = fieldView ? DisplayStyle.None : DisplayStyle.Flex;
            wheel.Render(field);
            bool showHud = fieldView && !field.Aboard && !field.Spells.Open;
            hud.style.display = showHud ? DisplayStyle.Flex : DisplayStyle.None;
            fieldCorner.style.display = field.InventoryOpen ? DisplayStyle.None : DisplayStyle.Flex;
            bool showTimer = showHud && !field.Falling && !field.InventoryOpen && field.Weapon.Reloading;
            reloadRing.style.display = showTimer ? DisplayStyle.Flex : DisplayStyle.None;
            if (showTimer && reloadProgress != field.Weapon.ReloadProgress)
            {
                reloadProgress = field.Weapon.ReloadProgress;
                reloadRing.MarkDirtyRepaint();
            }
            map.Render(field, fieldView && field.MapOpen);
            pack.EnableInClassList("solo", field.InventoryOpen && !field.MapOpen);
            RenderRide(field, fieldView && field.Aboard);
            pack.style.display = fieldView && field.InventoryOpen ? DisplayStyle.Flex : DisplayStyle.None;
            if (fieldView)
            {
                RenderFatigue(field);
                if (field.Aboard) return;
                conditions.Render(field);
                fieldRole.text = $"POLARIS   /   {field.SelectedRole.ToString().ToUpperInvariant()}   /   {(field.SelectedTime == ExpeditionTime.Night ? "NIGHT" : "DAY")}";
                var inventory = run.Inventory;
                lampRow.style.display = flashlight.style.display = field.SelectedTime == ExpeditionTime.Night ? DisplayStyle.Flex : DisplayStyle.None;
                flashlight.text = GameOptions.Hint(field.FlashlightOn ? "[T]  Flashlight   ON" : "[T]  Flashlight   OFF");
                flashlight.EnableInClassList("lit", field.FlashlightOn);
                RenderWeight(carryWeight, inventory, "Load   ");
                reticle.style.display = field.InventoryOpen || field.Falling || field.Weapon.Aiming ? DisplayStyle.None : DisplayStyle.Flex;
                weaponHud.style.display = field.InventoryOpen || field.Falling ? DisplayStyle.None : DisplayStyle.Flex;
                if (!field.InventoryOpen) RenderWeapon(field.Weapon);
                var creature = field.ShowingHit;
                bool showHit = !field.InventoryOpen && creature;
                creatureHit.style.display = showHit ? DisplayStyle.Flex : DisplayStyle.None;
                if (showHit) creatureHit.text = creature.Health == 0 ? "Creature down" : $"Creature   {creature.Health} / {creature.MaxHealth} HP";
                string message = "";
                if (field.InventoryOpen)
                {
                    objective.text = run.CarriesSample ? "Reach a Polaris transport" : "Recover a field sample";
                    bearing.text = RouteHint(field);
                    packHealth.text = $"Health   {run.Health:0.##} / {run.MaxHealth}" +
                        (field.DamageNotice.Length > 0 ? "\n" + field.DamageNotice : "");
                    healthTonics.Render(field, inventory.HealthTonics, true, field.CanUseHealthTonic);
                    manaTonics.Render(field, inventory.ManaTonics, field.SelectedRole == ExplorerRole.Mage, field.CanUseManaTonic);
                    RenderPack(inventory, field.Weapon);
                }
                else
                {
                    var (pickup, ammo, rounds) = field.InteractionTarget();
                    if (rounds > 0)
                    {
                        string amount = rounds == ammo.Count ? $"{rounds}" : $"{rounds} of {ammo.Count}";
                        message = $"[E]  Take {amount} reserve ammo   •   {rounds * field.Weapon.RoundMassKg:0.0##} kg    [I]  Choose amount";
                    }
                    else if (field.CanCollect(pickup))
                    {
                        string actionText = pickup.CanHarvest ? "[E]  Harvest creature tissue" : $"[E]  Collect {pickup.Sample.Name}";
                        message = $"{actionText}   •   {pickup.Sample.MassKg:0.0} kg";
                    }
                    else if (field.NearbyTransport() is FieldTransport truck)
                    {
                        message = truck.Occupancy < truck.Capacity
                            ? $"[E]  Board {truck.direction} transport   •   {truck.Occupancy}/{truck.Capacity}"
                            : $"{truck.direction} transport full";
                    }
                    else if (field.NearbySurvey() is Transform site)
                        message = field.Surveyed(site) ? $"{site.name}   •   Survey recorded" : $"[E]  Survey {site.name}";
                    else if (field.NearbyTonicTarget() is TonicStack stock)
                    {
                        int nearby = field.NearbyTonicCount(stock);
                        int fitting = field.FittingTonics(stock);
                        string kind = stock == inventory.HealthTonics ? "Health tonic" : "Mana tonic";
                        string amount = fitting == nearby ? $"{fitting}" : $"{fitting} of {nearby}";
                        message = fitting > 0
                            ? $"[E]  Take {amount}   •   {kind}   •   {fitting * stock.UnitMassKg:0.0##} kg    [I]  Choose amount"
                            : $"Too heavy   •   {kind} ×{nearby} on ground    [I]  Manage pack";
                    }
                    else if (ammo != null)
                        message = $"Too heavy   •   {ammo.Count} reserve ammo on ground    [I]  Manage pack";
                    else if (pickup != null)
                        message = inventory.IsFull ? "Pack full    [I]  Manage samples" :
                            $"Too heavy   •   {pickup.Sample.MassKg:0.0##} kg needed, {Mathf.Max(0, inventory.WeightLimitKg - inventory.MassKg):0.0##} kg free    [I]  Manage pack";
                }
                if (field.Falling)
                {
                    message = "Spore burst!";
                    if (inventory.Items.Count > 0 && field.rules.sporeIntegrityLoss > 0)
                        message += field.CaseEquipped ? "   •   Case protected samples" : "   •   Sample integrity reduced";
                    if (field.Rising) message = "Getting back up...";
                }
                notice.text = GameOptions.Hint(message);
                notice.style.display = message.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
                return;
            }

            campResearch.style.display = active ? DisplayStyle.None : DisplayStyle.Flex;
            campPack.style.display = campResearch.style.display;
            timePlan.style.display = campResearch.style.display;
            loadout.Render(field, active);
            if (!active) RenderCamp(field);
            if (active)
            {
                SetPanel("FIELD OPERATIONS", "Expedition paused", "Your expedition will resume in place.", "", "Resume   [Esc]");
            }
            else if (run.Phase == ExpeditionPhase.Briefing)
            {
                SetPanel("CAMP POLARIS    /    LOBBY", "Expedition setup",
                    "Choose your role, supplies and departure time. Deploy solo or join a team below.",
                    GameOptions.Hint("Recover samples, survey the high ground and leave by transport. Use [Tab] for the field map and [E] to interact."),
                    $"Deploy   /   {field.SelectedTime}   [Enter]");
            }
            else if (run.Phase == ExpeditionPhase.Lost)
            {
                SetPanel("CAMP POLARIS    /    FIELD REPORT", "Contact lost",
                    "The expedition ended before the transport returned to camp.", "Samples recovered   0     /     Research value   0", $"New trial   /   {field.SelectedTime}   [Enter]");
            }
            else
            {
                var items = run.Inventory.Items;
                SetPanel("CAMP POLARIS    /    FIELD REPORT", run.CarriesSample ? "Specimens recovered" : "Returned to camp",
                    run.CarriesSample ? $"Research value   {run.ResearchValue} of {items.Sum(item => item.BaseValue)}\n" +
                        string.Join("\n", items.Select(item => $"{item.Name}   {item.Integrity:0}%"))
                        : "No sample was handed over. Research value   0",
                    $"{field.Ride.direction} transport    /    Health   {run.Health:0.##}    /    Surveys recovered   {field.SurveyCount}/{field.surveySites.Length}", $"New trial   /   {field.SelectedTime}   [Enter]");
            }
        }

        void RenderCamp(FieldTrial field)
        {
            var camp = field.Camp;
            offeredPackLevel = camp.PackLevel;
            var cost = field.rules.PackUpgradeCost(offeredPackLevel);
            campResearch.text = "Camp research total   " + (camp.Total?.ToString("N0") ?? "Unavailable");
            string availability = camp.Balance?.ToString("N0") ?? "Unavailable";
            string capacity = $"{field.NextPackCapacity} slots" + (cost.HasValue ? "" : " (max)");
            float fighterLimit = field.PreviewLimitKg(ExplorerRole.Fighter, field.NextPackCapacity);
            float mageLimit = field.PreviewLimitKg(ExplorerRole.Mage, field.NextPackCapacity);
            fighter.text = $"[1]  Fighter    {fighterLimit:0.0} kg";
            mage.text = $"[2]  Mage    {mageLimit:0.0} kg";
            fighter.EnableInClassList("selected", field.SelectedRole == ExplorerRole.Fighter);
            mage.EnableInClassList("selected", field.SelectedRole == ExplorerRole.Mage);
            bool afterDark = field.SelectedTime == ExpeditionTime.Night;
            day.EnableInClassList("selected", !afterDark);
            night.EnableInClassList("selected", afterDark);
            timeDetail.text = afterDark
                ? "Reduced visibility in moonlight. Press T to toggle your flashlight."
                : "Sunlight and longer visibility for the entire expedition.";
            campPackStatus.text = $"Available research   {availability}    •    Next pack   {capacity}";
            if (camp.SaveFailed) campPackStatus.text += "\nCamp save unavailable. Check storage and retry.";
            upgradePack.style.display = cost.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
            if (cost.HasValue)
            {
                int slots = field.NextPackCapacity + 1;
                upgradePack.text = $"[U]  Expand pack to {slots} slots, {field.PreviewLimitKg(field.SelectedRole, slots):0.0} kg   •   {cost.Value:N0} RP";
                upgradePack.SetEnabled(camp.Balance >= cost.Value);
            }
            int price = Mathf.Max(1, field.rules.dampingCaseCost);
            buyCase.text = camp.HasDampingCase ? "Vibration Damping Case   •   Equipped"
                : $"Buy Vibration Damping Case   •   {price:N0} RP";
            buyCase.EnableInClassList("owned", camp.HasDampingCase);
            buyCase.SetEnabled(!camp.HasDampingCase && camp.Balance >= price);
            caseDetail.text = $"Blocks spore damage to samples ({field.rules.sporeIntegrityLoss} integrity per burst). Permanent for both roles.";
        }

        void DrawReloadRing(MeshGenerationContext context)
        {
            var bounds = context.visualElement.contentRect;
            float radius = Mathf.Min(bounds.width, bounds.height) * 0.5f - 4f;
            if (radius <= 0f) return;
            var painter = context.painter2D;
            painter.lineCap = LineCap.Round;
            // A dark rim keeps the thin track visible against both sky and foliage.
            Stroke(360f, 6f, new Color32(9, 22, 26, 210));
            Stroke(360f, 3f, new Color32(101, 124, 125, 230));
            if (reloadProgress > 0f)
                Stroke(360f * reloadProgress, 3.5f, new Color32(157, 255, 210, 255));

            void Stroke(float sweep, float width, Color color)
            {
                painter.lineWidth = width;
                painter.strokeColor = color;
                painter.BeginPath();
                painter.Arc(bounds.center, radius, -90f, -90f + sweep);
                painter.Stroke();
            }
        }

        void RenderWeapon(FieldCarbine weapon)
        {
            hudGear.Mark = ItemIcon.For(weapon.Gear);
            gearTitle.text = FieldKit.Title(weapon.Gear).ToUpperInvariant();
            ammoCount.text = $"{weapon.Loaded}  /  {weapon.Reserve}";
            if (weapon.Reloading) weaponState.text = "Reloading";
            else if (weapon.Loaded == 0) weaponState.text = weapon.Reserve > 0 ? GameOptions.Hint("Empty   [R] Reload") : "Out of ammunition";
            else weaponState.text = "Loaded / reserve";
            reticle.text = weapon.ShowingImpact ? "×" : "+";
        }

        void SetPanel(string category, string title, string body, string details, string button)
        {
            kicker.text = category;
            heading.text = title;
            description.text = body;
            report.text = details;
            action.text = button;
        }
    }
}
