using UnityEngine;
using UnityEngine.UIElements;

namespace Polaris
{
    internal sealed class FieldMap
    {
        readonly VisualElement atlas, surface;
        readonly Label status;
        Label player;
        int revision = -1;

        public FieldMap(VisualElement root)
        {
            atlas = root.Q("atlas");
            surface = root.Q("map-surface");
            status = root.Q<Label>("map-status");
        }

        public void Render(FieldTrial field, bool open)
        {
            atlas.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            if (!open)
            {
                revision = -1;
                return;
            }
            var screen = atlas.parent.layout;
            float size = Mathf.Min(432f, Mathf.Min(screen.width * 0.39f, screen.height * 0.56f));
            if (size > 0)
            {
                surface.style.width = size;
                surface.style.height = size;
            }
            if (revision != field.Run.Inventory.Revision)
            {
                revision = field.Run.Inventory.Revision;
                surface.Clear();
                surface.style.backgroundImage = new StyleBackground(field.fieldMap);
                foreach (var pickup in field.Pickups)
                    if (pickup.Available) Pin("+", "specimen", pickup.Position);
                foreach (var site in field.surveySites)
                    Pin(field.Surveyed(site) ? "OK" : "T", "station", site.position);
                foreach (var truck in field.transports)
                    Pin(truck.direction.Substring(0, 1), "transport", truck.transform.position);
                player = Pin("^", "you", field.explorer.transform.position);
            }
            var explorer = field.explorer.transform;
            Position(player, explorer.position);
            player.style.rotate = new Rotate(Angle.Degrees(explorer.eulerAngles.y));
            status.text = $"^  You      Health  {field.Run.Health:0.##}      Survey  {field.SurveyCount}/{field.surveySites.Length}";
        }

        Label Pin(string text, string kind, Vector3 position)
        {
            var pin = new Label(text);
            pin.AddToClassList("pin");
            pin.AddToClassList(kind);
            Position(pin, position);
            surface.Add(pin);
            return pin;
        }

        // The square north-up chart spans 104 metres, centred on the basin at (0, 3).
        static void Position(Label pin, Vector3 position)
        {
            pin.style.left = Length.Percent(50f + position.x * 100f / 104f);
            pin.style.top = Length.Percent(50f - (position.z - 3f) * 100f / 104f);
        }
    }
}
