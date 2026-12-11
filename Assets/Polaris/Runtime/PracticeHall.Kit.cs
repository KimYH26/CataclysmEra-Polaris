using UnityEngine;
using UnityEngine.InputSystem;

namespace Polaris
{
    internal sealed partial class PracticeHall
    {
        readonly FieldTrial owner;
        internal FieldExplorer Motor { get; private set; }
        internal FieldCarbine Gear { get; private set; }
        internal Expedition Trial { get; private set; }
        internal FieldInventory Pack => Trial.Inventory;
        internal MageSpells Spells { get; private set; }
        internal Transform World => root;
        internal ExplorerRole Role { get; private set; }
        CampLoadout issued;
        int slots, handsOpened;
        byte gesture;

        void CreateKit()
        {
            Motor=walker.gameObject.AddComponent<FieldExplorer>();
            Gear=Object.Instantiate(owner.rules.issuedCarbine,camera.transform,false);
            Gear.name="Lobby practice equipment";
            Gear.Initialize(camera,root);
            Gear.PracticeImpact=RecordImpact;
            Spells=new MageSpells(owner,null,this);
            Restock();
        }

        bool PlanChanged()
        {
            var p=owner.PlannedLoadout;
            return Role!=owner.SelectedRole || slots!=owner.NextPackCapacity || p.Gear!=issued.Gear ||
                p.Reserve!=issued.Reserve || p.HealthTonics!=issued.HealthTonics || p.ManaTonics!=issued.ManaTonics;
        }

        internal void Restock()
        {
            var rules=owner.rules;
            Role=owner.SelectedRole;
            issued=owner.PlannedLoadout;
            slots=owner.NextPackCapacity;
            Trial=new Expedition(rules.startingHealth,rules.packSlots,0,null,rules.kgPerPackSlot);
            Pack.BaseLimitKg=rules.BaseLimitKg(Role);
            Trial.Deploy(slots);
            Gear.Issue(issued.Reserve,issued.Gear,trim:FieldTrial.Party.Colors[owner.party.Slot]);
            Gear.SetEquipped(!suspended);
            Pack.EquipmentMass=()=>Gear.MassKg;
            Pack.HealthTonics.Issue(issued.HealthTonics,rules.tonicMassKg,rules.tonicHealth,rules.tonicResetSeconds);
            Pack.ManaTonics.Issue(Role==ExplorerRole.Mage ? issued.ManaTonics : 0,rules.tonicMassKg,rules.tonicMana,rules.tonicResetSeconds);
            Motor.BindPractice(camera,Pack,rules.sprintCameraMotion);
            Motor.ResetCameraMotion();
            Motor.ResetVitals(Role==ExplorerRole.Mage ? rules.mageMaxMana : 0,rules.manaPerRestSecond);
            // Provide a partly depleted practice profile so both supplies can be tried immediately.
            Trial.ApplyDamage(Mathf.Min(Trial.MaxHealth-1,Mathf.RoundToInt(Trial.MaxHealth*.4f)));
            Motor.SpendMana(Motor.MaxMana/2);
            Spells.Reset();
            handsOpened=Time.frameCount;
        }

        internal void RefreshHands()
        {
            bool show=!suspended && !Spells.Open;
            if(Gear.Equipped!=show)
            {
                Motor.ApplyViewLift(0);
                Gear.SetEquipped(show);
                handsOpened=Time.frameCount;
            }
            if(!show) Motor.ResetCameraMotion();
            if(owner.Hall==this) FieldTrial.SetCursor(show && !owner.SetupOpen);
        }

        internal void Signal(FieldTrial.Gesture action) =>
            gesture=(byte)(((gesture+8)&248)|(int)action);

        internal FieldTrial.TeamMotion Pose => new(
            (Motor.Grounded ? 0 : FieldTrial.PoseFlags.Airborne) |
            (Motor.Sprinting ? FieldTrial.PoseFlags.Sprint : 0) |
            (Gear.Aiming ? FieldTrial.PoseFlags.Focus : 0) |
            (Gear.Equipped ? 0 : FieldTrial.PoseFlags.Stowed),
            Gear.Reloading ? (byte)(1+Mathf.RoundToInt(Gear.ReloadProgress*254)) : (byte)0,gesture);

        internal bool Drink(bool mana)
        {
            if(suspended || Spells.Open || (mana && Role!=ExplorerRole.Mage)) return false;
            var stock=mana ? Pack.ManaTonics : Pack.HealthTonics;
            if(stock.Count==0) { Notify("No practice tonics left",.72f); return false; }
            float before=mana ? Motor.Mana : Trial.Health;
            if(mana) Motor.RestoreMana(stock.NextRecovery);
            else Trial.Heal(stock.NextRecovery);
            float gain=(mana ? Motor.Mana : Trial.Health)-before;
            if(gain<=0) { Notify(mana ? "Practice mana full" : "Practice health full",.8f); return false; }
            stock.Consume(gain);
            Signal(FieldTrial.Gesture.Drink);
            Notify($"+{gain:0.#} practice {(mana ? "MP" : "HP")}",1.2f);
            return true;
        }

        void ReadWheel(Keyboard keys,Mouse mouse,float dt)
        {
            Motor.Move(Vector2.zero,Vector2.zero,false,dt);
            Advance(dt);
            if(keys.escapeKey.wasPressedThisFrame || GameOptions.Press(GameAction.Compose,keys,mouse,pointerMenu:true)) Spells.Cancel();
            else if(keys.backspaceKey.wasPressedThisFrame || (mouse!=null && mouse.rightButton.wasPressedThisFrame)) Spells.Back();
            else if(keys.digit1Key.wasPressedThisFrame) Spells.Choose(0);
            else if(keys.digit2Key.wasPressedThisFrame) Spells.Choose(1);
            else if(keys.digit3Key.wasPressedThisFrame) Spells.Choose(2);
            else if(keys.enterKey.wasPressedThisFrame) Spells.Choose(Spells.Highlight);
        }

        void ReadKit(Keyboard keys,Mouse mouse,float dt)
        {
            if(GameOptions.Press(GameAction.Refill,keys,mouse)) { Restock(); Notify("Practice kit reissued",1.3f); return; }
            if(Role==ExplorerRole.Mage && GameOptions.Press(GameAction.Compose,keys,mouse)) { Spells.Begin(); return; }
            if(GameOptions.Press(GameAction.Health,keys,mouse)) Drink(false);
            if(GameOptions.Press(GameAction.Mana,keys,mouse)) Drink(true);
            if(Role==ExplorerRole.Mage && handsOpened!=Time.frameCount)
            {
                if(GameOptions.Press(GameAction.Cast,keys,mouse)) Spells.Cast();
                if(GameOptions.Press(GameAction.Repeat,keys,mouse)) Spells.QuickCast();
            }
            AdvanceEquipment(dt,GameOptions.Held(GameAction.Aim,keys,mouse),
                handsOpened!=Time.frameCount && Gear.ReadTrigger(GameOptions.Press(GameAction.Fire,keys,mouse),
                    GameOptions.Held(GameAction.Fire,keys,mouse)),GameOptions.Press(GameAction.Reload,keys,mouse));
        }

        internal void AdvanceEquipment(float dt,bool aim,bool primary,bool reload)
        {
            if(suspended || Spells.Open) return;
            Gear.Advance(dt,aim,primary,reload);
            Motor.ApplyViewLift(Gear.ViewLift);
        }

        internal bool PracticeSpell(Spell spell,out Vector3 center)
        {
            var view=camera.transform;
            center=walker.position;
            if(spell.Target!=SpellTarget.Self)
            {
                if(!Physics.Raycast(view.position,view.forward,out var hit,MageSpells.Reach,Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore)) return false;
                center=hit.point;
                if(spell.Target==SpellTarget.Ground && hit.normal.y<.5f) return false;
                if(spell.Target==SpellTarget.Creature)
                {
                    bool disc=false;
                    foreach(var p in Boards) if((center-Origin-p).sqrMagnitude<=.93f*.93f) { disc=true; break; }
                    if(!disc) return false;
                }
            }
            if(spell.Effect==SpellEffect.Mend && (center-walker.position).sqrMagnitude<=spell.Radius*spell.Radius)
                Trial.Heal(spell.HealthPoints);
            Signal(FieldTrial.Gesture.Cast);
            return true;
        }
    }
}
