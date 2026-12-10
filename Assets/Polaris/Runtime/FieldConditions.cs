using UnityEngine;
using UnityEngine.UIElements;

namespace Polaris
{
    // The same silhouette identifies a warning in the field and its explanation in the pack.
    sealed class FieldConditions
    {
        readonly VisualElement icons, details;
        readonly Warning heavy, bleeding, exposure, fatigue, health;

        public FieldConditions(VisualElement root)
        {
            icons = root.Q("condition-icons");
            details = root.Q("condition-details");
            heavy = new Warning(this, "heavy", Backpack);
            bleeding = new Warning(this, "bleeding", Drop);
            exposure = new Warning(this, "exposure", Triangle);
            fatigue = new Warning(this, "fatigue", Bolt);
            health = new Warning(this, "health", Heart);
        }

        public void Detach()
        {
            icons.Clear();
            details.Clear();
        }

        public void Render(FieldTrial field)
        {
            var run = field.Run;
            var player = field.explorer;
            heavy.Show(run.Inventory.LoadFraction >= FieldInventory.HeavyFraction, "Heavy load. Lighten the pack to sprint.");
            health.Show(run.Health <= run.MaxHealth * 0.25f, "Low health. Use a health tonic or seek healing.");
            exposure.Show(field.Exposed, "Exposure. Leave the amber ground.");
            fatigue.Show(player.Exhausted || player.Fatigue > FieldExplorer.SlowdownStarts,
                player.Exhausted ? "Exhausted. Rest to recover sprint." : "Fatigue is slowing movement.");
            int seconds = Mathf.CeilToInt(run.BleedingSeconds);
            bleeding.Show(seconds > 0, field.InventoryOpen && seconds > 0
                ? $"Bleeding   •   {seconds} s. Healing clears it early. No ongoing damage." : null);
        }

        sealed class Warning
        {
            readonly VisualElement icon, row;
            readonly Label description;

            public Warning(FieldConditions owner, string id, System.Action<Painter2D> draw)
            {
                VisualElement MakeIcon()
                {
                    var element = new VisualElement { pickingMode = PickingMode.Ignore };
                    element.AddToClassList("condition-icon");
                    element.generateVisualContent += context => draw(context.painter2D);
                    return element;
                }

                icon = MakeIcon();
                icon.name = "condition-" + id;
                owner.icons.Add(icon);
                row = new VisualElement();
                row.AddToClassList("condition-row");
                row.Add(MakeIcon());
                description = new Label();
                row.Add(description);
                owner.details.Add(row);
                icon.style.display = row.style.display = DisplayStyle.None;
            }

            public void Show(bool active, string text)
            {
                var display = active ? DisplayStyle.Flex : DisplayStyle.None;
                if (icon.style.display.value != display)
                    icon.style.display = row.style.display = display;
                if (active && text != null) description.text = text;
            }
        }

        static readonly Color Amber = new Color32(255, 198, 95, 255);
        static readonly Color Red = new Color32(255, 97, 107, 255);
        static readonly Color Ink = new Color32(18, 30, 37, 255);

        static void Polygon(Painter2D p, Color color, params Vector2[] points)
        {
            p.fillColor = color;
            p.BeginPath();
            p.MoveTo(points[0]);
            for (int i = 1; i < points.Length; ++i) p.LineTo(points[i]);
            p.ClosePath();
            p.Fill();
        }

        static void Backpack(Painter2D p)
        {
            Polygon(p, Amber, new(8,27), new(8,14), new(12,10), new(13,10), new(13,6),
                new(21,6), new(21,10), new(22,10), new(26,14), new(26,27));
            Polygon(p, Ink, new(15,8), new(19,8), new(19,10), new(15,10));
            Polygon(p, Ink, new(11,17), new(23,17), new(23,24), new(21,24), new(21,19), new(13,19), new(13,24), new(11,24));
        }

        static void Drop(Painter2D p)
        {
            p.fillColor = Red;
            p.BeginPath();
            p.MoveTo(new(17,5));
            p.BezierCurveTo(new(15,10), new(8,15), new(9,21));
            p.BezierCurveTo(new(10,31), new(24,31), new(25,21));
            p.BezierCurveTo(new(26,15), new(19,10), new(17,5));
            p.ClosePath();
            p.Fill();
            Polygon(p, Ink, new(12,19), new(14,22), new(17,25), new(13,24));
        }

        static void Triangle(Painter2D p)
        {
            Polygon(p, Amber, new(17,6), new(29,27), new(5,27));
            Polygon(p, Ink, new(15.5f,14), new(18.5f,14), new(18,20), new(16,20));
            Polygon(p, Ink, new(15.5f,22), new(18.5f,22), new(18.5f,25), new(15.5f,25));
        }

        static void Bolt(Painter2D p) =>
            Polygon(p, Amber, new(18,6), new(8,19), new(16,19), new(13,29), new(26,14), new(18,14), new(22,6));

        static void Heart(Painter2D p)
        {
            p.fillColor = Red;
            p.BeginPath();
            p.MoveTo(new(17,28));
            p.BezierCurveTo(new(12,23), new(3,17), new(7,11));
            p.BezierCurveTo(new(9,7), new(14,7), new(17,11));
            p.BezierCurveTo(new(20,7), new(25,7), new(27,11));
            p.BezierCurveTo(new(31,17), new(22,23), new(17,28));
            p.ClosePath();
            p.Fill();
        }
    }
}
