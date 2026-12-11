using System.Collections.Generic;
using UnityEngine;

namespace Polaris
{
    public enum SpellEffect { Ember, Frost, Mend }
    public enum SpellTarget { Creature, Ground, Self }
    public enum SpellArea { Single, Near, Wide }
    public enum SpellStep { Closed, Effect, Target, Area }

    public readonly struct Spell
    {
        public readonly SpellEffect Effect;
        public readonly SpellTarget Target;
        public readonly SpellArea Area;

        public Spell(SpellEffect effect, SpellTarget target, SpellArea area)
        {
            Effect = effect;
            Target = target;
            Area = area;
        }

        public float Radius => Area == SpellArea.Single ? 0 : Area == SpellArea.Near ? 4 : 9;
        public int HealthPoints => 40 - 10 * (int)Area;
        public int FreezeSeconds => 5 - (int)Area;
        public int Cooldown => 2 + 2 * (int)Area;
        public int ManaCost
        {
            get
            {
                int effect = Effect == SpellEffect.Ember ? 12 : Effect == SpellEffect.Frost ? 16 : 20;
                int target = Target == SpellTarget.Self ? 0 : Target == SpellTarget.Creature ? 2 : 4;
                int area = Area == SpellArea.Single ? 0 : Area == SpellArea.Near ? 10 : 26;
                return effect + target + area;
            }
        }
        public bool Available => Area != SpellArea.Single || Target == SpellTarget.Creature ||
            (Target == SpellTarget.Self && Effect == SpellEffect.Mend);
        public string Size => Radius == 0 ? "Single" : $"{Radius} m";
        public string Power => Effect == SpellEffect.Frost ? $"Freeze for {FreezeSeconds} s" :
            Effect == SpellEffect.Mend ? $"Restore {HealthPoints} HP" : $"Deal {HealthPoints} damage";
        public override string ToString() => $"{Effect} / {Target} / {Size}";
    }

    public sealed class MageSpells
    {
        public const float Reach = 25f;
        readonly FieldTrial field;
        readonly PracticeHall practice;
        readonly List<FieldCreature> creatures;
        SpellRing pulse;
        float pulseTime, pulseRadius, messageTime;
        Vector3 pulseOrigin;
        public Spell? Prepared { get; private set; }
        public Spell? LastCast { get; private set; }
        public SpellStep Step { get; private set; }
        public bool Open => Step != SpellStep.Closed;
        internal bool Practising => practice!=null;
        public SpellEffect Effect { get; private set; }
        public SpellTarget Target { get; private set; }
        public int Highlight { get; private set; }
        public float Cooldown { get; private set; }
        public string Message { get; private set; } = "";
        bool CanUse => practice != null ? field.WalkingLobby && !practice.Suspended && practice.Role == ExplorerRole.Mage :
            field.SelectedRole == ExplorerRole.Mage && field.Run.Phase == ExpeditionPhase.InField &&
            !field.Paused && !field.Aboard && !field.InventoryOpen;

        internal MageSpells(FieldTrial field, List<FieldCreature> creatures, PracticeHall practice=null)
        {
            this.field = field;
            this.practice = practice;
            this.creatures = creatures;
        }

        internal void Reset()
        {
            CastNumber = 0;
            Step = SpellStep.Closed;
            Prepared = null;
            LastCast = null;
            Cooldown = messageTime = pulseTime = 0;
            Message = "";
            pulse?.Hide();
        }

        public void Begin()
        {
            if (!CanUse || Open) return;
            Step = SpellStep.Effect;
            Highlight = Prepared.HasValue ? (int)Prepared.Value.Effect : 0;
            if (practice != null) practice.RefreshHands(); else field.RefreshControls();
        }

        public void Cancel()
        {
            if (!Open) return;
            Step = SpellStep.Closed;
            if (practice != null) practice.RefreshHands(); else field.RefreshControls();
        }

        public void Back()
        {
            if (Step == SpellStep.Area) { Step = SpellStep.Target; Highlight = (int)Target; }
            else if (Step == SpellStep.Target) { Step = SpellStep.Effect; Highlight = (int)Effect; }
            else Cancel();
        }

        public Spell Preview(int index) => new Spell(Effect, Target, (SpellArea)index);
        public bool Enabled(int index) => Open && index >= 0 && index < 3 &&
            (Step != SpellStep.Area || Preview(index).Available);

        public void Hover(int index)
        {
            if (Enabled(index)) Highlight = index;
        }

        public void Cycle(int direction)
        {
            if (!Open || direction == 0) return;
            int next = Highlight;
            do next = (next + (direction > 0 ? 1 : 2)) % 3;
            while (!Enabled(next));
            Highlight = next;
        }

        public void Choose(int index)
        {
            if (!CanUse || !Enabled(index)) return;
            switch (Step)
            {
                case SpellStep.Effect:
                    Effect = (SpellEffect)index;
                    Step = SpellStep.Target;
                    Highlight = 0;
                    break;
                case SpellStep.Target:
                    Target = (SpellTarget)index;
                    Step = SpellStep.Area;
                    Highlight = Enabled(0) ? 0 : 1;
                    break;
                case SpellStep.Area:
                    Prepared = Preview(index);
                    Message = "";
                    messageTime = 0;
                    Cancel();
                    break;
            }
        }

        internal void Advance(float dt)
        {
            Cooldown = Mathf.Max(0, Cooldown - dt);
            if (messageTime > 0 && (messageTime -= dt) <= 0) Message = "";
            if (pulseTime <= 0) return;
            pulseTime -= dt;
            if (pulseTime <= 0) pulse.Hide();
            else pulse.SetRadius(pulseOrigin, pulseRadius * Mathf.SmoothStep(0.12f, 1f, 1f - pulseTime / 0.55f));
        }

        void Notify(string text)
        {
            Message = text;
            messageTime = 2.3f;
        }

        bool Reject(string text)
        {
            Notify(text);
            return false;
        }

        public bool Cast() => TryCast(Prepared, "Press Q to compose a spell.");

        public bool QuickCast() => TryCast(LastCast, "Cast a spell with F to fill this slot.");

        internal static int Code(Spell? s) => s.HasValue
            ? (int)s.Value.Effect * 9 + (int)s.Value.Target * 3 + (int)s.Value.Area : -1;
        static Spell Decode(int n) => new((SpellEffect)(n / 9), (SpellTarget)(n / 3 % 3), (SpellArea)(n % 3));
        internal void CastRemote(int n)
        {
            if (n >= 0 && n < 27 && Decode(n).Available) TryCast(Decode(n), "");
        }

        internal int CastNumber { get; private set; }
        internal Vector3 PulseOrigin => pulseOrigin;
        internal void Mirror(int last, float cooldown, string message)
        {
            LastCast = last < 0 ? null : Decode(last);
            Cooldown = cooldown;
            if (message != Message) Notify(message);
        }

        bool TryCast(Spell? selection, string emptyMessage)
        {
            if (!CanUse || Open || Cooldown > 0) return false;
            if (!selection.HasValue) return Reject(emptyMessage);
            Spell spell = selection.Value;
            if (practice != null)
            {
                if (practice.Motor.Mana < spell.ManaCost) return Reject("Not enough practice mana.");
                if (!practice.PracticeSpell(spell,out var point))
                    return Reject(spell.Target == SpellTarget.Creature ? "Practice creature spells on a range disc." : "Select a point on the floor.");
                practice.Motor.SpendMana(spell.ManaCost);
                FinishCast(spell,point,spell.Area == SpellArea.Single,"Practice cast   /   "+spell.Effect);
                return true;
            }
            if (field.Forward(FieldTrial.Order.Spell, Code(spell))) return true;
            // Check before applying any effects and charge once, only if something changed.
            if (field.explorer.Mana < spell.ManaCost) return false;
            Vector3 player = field.explorer.transform.position;
            Vector3 center = player;
            FieldCreature anchor = null;
            if (spell.Target != SpellTarget.Self)
            {
                var view = field.explorer.View.transform;
                bool hit = Physics.Raycast(view.position, view.forward, out var contact, Reach,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                if (hit) anchor = contact.collider.GetComponentInParent<FieldCreature>();
                if (spell.Target == SpellTarget.Creature)
                {
                    if (!anchor || anchor.Health <= 0) return Reject($"Aim at a living creature within {Reach} m.");
                    center = anchor.transform.position;
                }
                else
                {
                    if (!hit || anchor || contact.normal.y < 0.5f) return Reject($"Aim at ground within {Reach} m.");
                    center = contact.point;
                }
            }

            bool single = spell.Area == SpellArea.Single;
            float radiusSquared = spell.Radius * spell.Radius;
            int count = 0;
            if (spell.Effect == SpellEffect.Mend &&
                (single ? spell.Target == SpellTarget.Self : (player - center).sqrMagnitude <= radiusSquared) &&
                field.Run.Heal(spell.HealthPoints)) count++;

            if (!single && spell.Effect == SpellEffect.Mend)
                foreach (var ally in field.Team)
                    if (ally && ally != field && ally.OnFoot &&
                        (ally.explorer.transform.position - center).sqrMagnitude <= radiusSquared &&
                        ally.Run.Heal(spell.HealthPoints)) count++;

            foreach (var creature in creatures)
            {
                if (creature.Health <= 0) continue;
                if (single ? creature != anchor : (creature.transform.position - center).sqrMagnitude > radiusSquared) continue;
                switch (spell.Effect)
                {
                    case SpellEffect.Ember: creature.TakeHit(spell.HealthPoints); break;
                    case SpellEffect.Frost: if (!creature.Freeze(spell.FreezeSeconds)) continue; break;
                    case SpellEffect.Mend: if (!creature.Heal(spell.HealthPoints)) continue; break;
                }
                count++;
            }
            if (count == 0) return Reject(spell.Effect == SpellEffect.Mend ? "No injured targets." : "No affected creatures in range.");
            field.explorer.SpendMana(spell.ManaCost);
            field.Signal(FieldTrial.Gesture.Cast);
            FinishCast(spell,center,single,$"{spell.Effect}   /   {count} affected");
            return true;
        }

        void FinishCast(Spell spell,Vector3 center,bool single,string message)
        {
            Cooldown = spell.Cooldown;
            LastCast = spell;
            Notify(message);
            CastNumber++;
            pulse ??= new SpellRing(field, practice != null ? practice.World : field.WorldRoot);
            pulseOrigin = center + Vector3.up * 0.18f;
            pulseRadius = single ? 0.85f : spell.Radius;
            pulseTime = 0.55f;
            pulse.Show(pulseOrigin, pulseRadius * 0.12f, spell.Effect);
        }
    }
}
