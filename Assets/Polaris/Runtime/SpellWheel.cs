using UnityEngine;
using UnityEngine.UIElements;

namespace Polaris
{
    internal sealed class SpellWheel
    {
        readonly VisualElement root, overlay, dial;
        readonly Label status, path, detail, center, step;
        readonly VisualElement manaPanel, manaFill;
        readonly Label packMana, seatMana, wheelMana;
        readonly VisualElement quickSlot;
        readonly Label quickKey, quickSpell, quickState;
        readonly Label[] names = new Label[3], numbers = new Label[3];
        MageSpells spells;
        (SpellStep, SpellEffect, SpellTarget, int, int) previous;
        static readonly Color Mint = new Color(0.57f, 0.89f, 0.75f);
        static readonly Color Muted = new Color(0.5f, 0.59f, 0.61f);

        public SpellWheel(VisualElement root)
        {
            this.root = root;
            overlay = root.Q("spell-overlay");
            dial = root.Q("spell-dial");
            status = root.Q<Label>("spell-status");
            manaPanel = root.Q("mana-panel");
            manaFill = root.Q("mana-fill");
            packMana = root.Q<Label>("pack-mana");
            seatMana = root.Q<Label>("seat-mana");
            wheelMana = root.Q<Label>("spell-mana");
            quickSlot = root.Q("quick-slot");
            quickKey = root.Q<Label>("quick-key");
            quickSpell = root.Q<Label>("quick-spell");
            quickState = root.Q<Label>("quick-state");
            path = root.Q<Label>("spell-path");
            detail = root.Q<Label>("spell-detail");
            center = AddLabel();
            step = AddLabel();
            for (int i = 0; i < 3; i++)
            {
                names[i] = AddLabel();
                numbers[i] = AddLabel();
            }
            dial.generateVisualContent += Draw;
            dial.RegisterCallback<PointerMoveEvent>(Move);
            dial.RegisterCallback<PointerDownEvent>(Click);
            overlay.RegisterCallback<WheelEvent>(Scroll);
        }

        public void Detach()
        {
            dial.generateVisualContent -= Draw;
            dial.UnregisterCallback<PointerMoveEvent>(Move);
            dial.UnregisterCallback<PointerDownEvent>(Click);
            overlay.UnregisterCallback<WheelEvent>(Scroll);
            dial.Clear();
        }

        Label AddLabel()
        {
            var label = new Label { pickingMode = PickingMode.Ignore };
            dial.Add(label);
            return label;
        }

        static Vector2 Direction(float degrees)
        {
            float angle = degrees * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle));
        }

        int Sector(Vector2 point)
        {
            Vector2 delta = point - dial.contentRect.center;
            float radius = delta.magnitude / (dial.contentRect.width * 0.5f);
            if (radius < 0.35f) return spells.Highlight;
            if (radius < 0.4f || radius > 1f) return -1;
            float angle = Mathf.Repeat(Mathf.Atan2(delta.x, -delta.y) * Mathf.Rad2Deg + 60f, 360f);
            int index = (int)(angle / 120f);
            if (index != spells.Highlight && radius > 0.96f) return -1;
            return Mathf.Abs(angle % 120f - 60f) <= 58.5f ? index : -1;
        }

        void Move(PointerMoveEvent e) => spells.Hover(Sector(e.localPosition));
        void Click(PointerDownEvent e)
        {
            if (e.button != 0) return;
            spells.Choose(Sector(e.localPosition));
            if (spells.Open) spells.Hover(Sector(e.localPosition));
        }
        void Scroll(WheelEvent e) => spells.Cycle(System.Math.Sign(e.delta.y));

        string CastStatus(int required, int available, string ready) =>
            required > available ? $"Need {required - available} more mana" :
            spells.Cooldown > 0 ? $"Ready in {spells.Cooldown:0.0} s" : ready;

        void RenderQuickSlot(int available)
        {
            Spell? last = spells.LastCast;
            Color accent = last.HasValue ? SpellRing.ColorFor(last.Value.Effect) : Muted;
            quickSlot.style.borderLeftColor = accent;
            quickKey.style.backgroundColor = accent;
            quickKey.text = GameOptions.KeyName(GameAction.Repeat);
            quickSpell.text = last?.ToString() ?? "Empty";
            int cost = last?.ManaCost ?? 0;
            quickState.EnableInClassList("shortage", cost > available);
            string hint = last.HasValue ? $"{cost} MP    •    {CastStatus(cost, available, $"Press {GameOptions.KeyName(GameAction.Repeat)} to cast")}" :
                spells.Prepared.HasValue ? "[F]  Cast prepared spell" : "[Q]  Compose spell";
            hint=GameOptions.Hint(hint);
            quickState.text = spells.Message.Length > 0 ? hint + "\n" + spells.Message : hint;
        }

        void RenderMana(FieldTrial field)
        {
            var player = field.WalkingLobby ? field.Hall.Motor : field.explorer;
            int available = Mathf.FloorToInt(player.Mana);
            string amount = $"Mana   {available} / {player.MaxMana}";
            string rest = $"Rest  +{player.ManaPerRestSecond:0.##}/s";
            if (spells.Open)
            {
                // Rest continues while the dial is open, even when the selection stays unchanged.
                int cost = spells.Step == SpellStep.Area ? spells.Preview(spells.Highlight).ManaCost : 0;
                bool shortfall = cost > available;
                string preview = cost == 0 ? rest : shortfall ? $"Need {cost - available} more" : $"{available - cost} after cast";
                wheelMana.text = $"{amount}     /     {preview}";
                wheelMana.EnableInClassList("shortage", shortfall);
                return;
            }
            var label = field.Aboard ? seatMana : packMana;
            label.text = $"{amount}     •     {rest}";
            if (field.Aboard) return;
            if (!field.InventoryOpen) RenderQuickSlot(available);
            manaFill.style.width = Length.Percent(100f * player.Mana / Mathf.Max(1, player.MaxMana));
            int required = spells.Prepared?.ManaCost ?? 0;
            bool low = required > available;
            status.EnableInClassList("shortage", low);
            string cast = CastStatus(required, available, "[F]  Cast");
            string text = spells.Prepared.HasValue
                ? $"{spells.Prepared}    •    {required} MP\n{cast}      [Q]  Recompose"
                : "[Q]  Compose spell";
            text=GameOptions.Hint(text);
            status.text = spells.Message.Length > 0 ? text + "\n" + spells.Message : text;
        }

        public void Render(FieldTrial field)
        {
            bool lobby = field.WalkingLobby;
            spells = lobby ? field.Hall.Spells : field.Spells;
            bool mage = field.SelectedRole == ExplorerRole.Mage && (lobby || field.Run.Phase == ExpeditionPhase.InField);
            var visibility = mage ? DisplayStyle.Flex : DisplayStyle.None;
            manaPanel.style.display = packMana.style.display = seatMana.style.display = visibility;
            status.style.display = visibility;
            quickSlot.style.display = mage && !field.Paused && !field.Aboard && !field.InventoryOpen && !spells.Open
                ? DisplayStyle.Flex : DisplayStyle.None;
            if (mage && (!lobby || spells.Open)) RenderMana(field);
            overlay.style.display = spells.Open ? DisplayStyle.Flex : DisplayStyle.None;
            if (!spells.Open) { previous = default; return; }
            int size = Mathf.RoundToInt(Mathf.Clamp(Mathf.Min(root.layout.width * 0.8f, root.layout.height - 235), 220, 390));
            var key = (spells.Step, spells.Effect, spells.Target, spells.Highlight, size);
            if (key == previous) return;
            previous = key;
            dial.style.width = dial.style.height = size;
            path.text = spells.Step switch
            {
                SpellStep.Effect => "Effect    /    Target    /    Area",
                SpellStep.Target => $"{spells.Effect}    /    Target    /    Area",
                _ => $"{spells.Effect}    /    {spells.Target}    /    Area"
            };
            var origin = Vector2.one * (size * 0.5f);
            Place(step, origin + Vector2.down * size * 0.038f, size * 0.036f, Mint, $"0{(int)spells.Step}  /  03");
            Place(center, origin + Vector2.up * size * 0.026f, size * 0.059f, Color.white, spells.Step.ToString());
            for (int i = 0; i < 3; i++)
            {
                var point = origin + Direction(i * 120) * (size * 0.341f);
                bool enabled = spells.Enabled(i);
                string name = spells.Step switch
                {
                    SpellStep.Effect => ((SpellEffect)i).ToString(),
                    SpellStep.Target => ((SpellTarget)i).ToString(),
                    _ => spells.Preview(i).Size
                };
                string keyText = enabled ? $"[ {i + 1} ]" : "LOCKED";
                if (enabled && spells.Step == SpellStep.Area) keyText += $"   {spells.Preview(i).ManaCost} MP";
                Place(numbers[i], point + Vector2.down * size * 0.041f, size * 0.035f, Accent(i), keyText);
                Place(names[i], point + Vector2.up * size * 0.023f, size * 0.057f, enabled ? Color.white : Muted, name);
            }
            detail.text = Description(spells.Highlight);
            detail.style.color = Accent(spells.Highlight);
            dial.MarkDirtyRepaint();
        }

        static void Place(Label label, Vector2 p, float font, Color color, string text)
        {
            label.text = text;
            label.style.left = p.x;
            label.style.top = p.y;
            label.style.fontSize = font;
            label.style.color = color;
        }

        string Description(int i)
        {
            if (spells.Practising && spells.Step==SpellStep.Effect)
                return i==2 ? "Try restoring practice health. Your expedition stays unchanged." :
                    "Preview the ring, mana cost and cooldown in the lobby.";
            if (spells.Practising && spells.Step==SpellStep.Target && i==0)
                return "Use a range disc as the practice creature.";
            if (spells.Step == SpellStep.Effect)
                return i == 0 ? "Burn living creatures. You are safe inside the radius." :
                    i == 1 ? "Stop creatures in place and interrupt their attacks." :
                    "Restore health. Area healing also helps nearby creatures.";
            if (spells.Step == SpellStep.Target)
                return i == 0 ? $"Aim at a living creature within {MageSpells.Reach} m." :
                    i == 1 ? $"Center a radius on ground within {MageSpells.Reach} m." :
                    spells.Effect == SpellEffect.Mend ? "Heal yourself or everyone around you." :
                    "Affect creatures around you. Choose a radius next.";
            Spell spell = spells.Preview(i);
            return $"{spell.Power}    /    {(spell.Radius == 0 ? "One target" : spell.Size + " radius")}    /    {spell.Cooldown} s cooldown";
        }

        Color Accent(int i) => !spells.Enabled(i) ? Muted :
            SpellRing.ColorFor(spells.Step == SpellStep.Effect ? (SpellEffect)i : spells.Effect);

        static void Band(Painter2D pen, Vector2 center, float inner, float outer, float angle, float half, Color color)
        {
            const int segments = 64;
            pen.fillColor = color;
            pen.BeginPath();
            pen.MoveTo(center + Direction(angle - half) * outer);
            for (int i = 1; i <= segments; i++)
                pen.LineTo(center + Direction(angle - half + 2 * half * i / segments) * outer);
            for (int i = segments; i >= 0; i--)
                pen.LineTo(center + Direction(angle - half + 2 * half * i / segments) * inner);
            pen.ClosePath();
            pen.Fill();
        }

        void Draw(MeshGenerationContext context)
        {
            if (spells == null || !spells.Open) return;
            var pen = context.painter2D;
            Vector2 origin = dial.contentRect.center;
            float r = dial.contentRect.width * 0.5f;
            Color dark = new Color(0.045f, 0.105f, 0.14f);
            Band(pen, origin, 0, r * 0.35f, 0, 180, dark);
            Band(pen, origin, r * 0.34f, r * 0.35f, 0, 180, Mint);
            for (int i = 0; i < 3; i++)
            {
                Color accent = Accent(i);
                bool selected = i == spells.Highlight;
                float edge = selected ? 1f : 0.96f;
                Band(pen, origin, r * 0.40f, r * edge, i * 120, 58.5f, Color.Lerp(dark, accent, selected ? 0.30f : 0.075f));
                Band(pen, origin, r * (edge - (selected ? 0.039f : 0.013f)), r * edge, i * 120, 58.5f, accent);
                if (selected) Band(pen, origin, r * 0.40f, r * 0.413f, i * 120, 58.5f, accent);
            }
        }
    }
}
