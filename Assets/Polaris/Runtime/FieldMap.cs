using UnityEngine;
using UnityEngine.UIElements;

namespace Polaris
{
    internal sealed class FieldMap
    {
        readonly VisualElement atlas, surface;
        readonly Label status;
        Label player;
        readonly Label[] mates = new Label[4];
        readonly VisualElement[] leaders = new VisualElement[4];
        readonly Vector2[] occupied = new Vector2[4];
        float nextRefresh;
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
            if (revision != field.Run.Inventory.Revision || (field.Shared && Time.unscaledTime >= nextRefresh))
            {
                nextRefresh = Time.unscaledTime + 0.4f;
                revision = field.Run.Inventory.Revision;
                surface.Clear();
                surface.style.backgroundImage = new StyleBackground(field.fieldMap);
                foreach (var pickup in field.Pickups)
                    if (pickup.Available) Pin("+", "specimen", pickup.Position);
                foreach (var site in field.surveySites)
                    Pin(field.Surveyed(site) ? "OK" : "T", "station", site.position);
                foreach (var truck in field.transports)
                    if (!truck.Moving) Pin(truck.direction.Substring(0, 1), "transport", truck.transform.position);
                if (field.Shared)
                {
                    for (int i=0;i<4;i++)
                    {
                        var line = leaders[i] = new VisualElement();
                        line.style.position = UnityEngine.UIElements.Position.Absolute;
                        line.style.height = 2;
                        line.style.backgroundColor = FieldTrial.Party.Colors[i];
                        surface.Add(line);
                    }
                    for (int i=0;i<4;i++)
                    {
                        mates[i] = Pin((i+1).ToString(),"mate",Vector3.zero);
                        mates[i].style.backgroundColor = FieldTrial.Party.Colors[i];
                        mates[i].style.color = Color.black;
                    }
                }
                player = Pin("^", "you", field.explorer.transform.position);
            }
            if (field.Shared)
            {
                // Keep adjacent squad numbers legible when several players share a clearing.
                float sizePx = size > 0 ? size : 400;
                Vector2 Pixel(Vector3 p) => new(p.x * sizePx / 208f, -p.z * sizePx / 208f);
                occupied[0] = Pixel(field.explorer.transform.position);
                int count = 1;
                for (int i=0;i<4;i++)
                {
                    bool visible = field.party.Mate(i,out var at);
                    mates[i].style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                    var line = leaders[i].style;
                    line.display = DisplayStyle.None;
                    if (!visible) continue;
                    Vector2 origin = Pixel(at), point = origin;
                    for (int attempt=0;attempt<16;attempt++)
                    {
                        bool overlaps = false;
                        for (int j=0;j<count;j++) overlaps |= (occupied[j]-point).sqrMagnitude < 20*20;
                        if (!overlaps) break;
                        float angle = (i+attempt)*Mathf.PI/4;
                        point = origin + new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*(22+22*(attempt/8));
                    }
                    Vector2 delta = point-origin;
                    if (delta.sqrMagnitude > 1)
                    {
                        line.display = DisplayStyle.Flex;
                        line.width = delta.magnitude;
                        line.left = sizePx/2 + origin.x + (delta.x-delta.magnitude)/2;
                        line.top = sizePx/2 + origin.y + 3*sizePx/208f + delta.y/2 - 1;
                        line.rotate = new Rotate(Angle.Degrees(Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg));
                    }
                    occupied[count++] = point;
                    Position(mates[i],new Vector3(point.x*208f/sizePx,0,-point.y*208f/sizePx));
                }
            }
            var explorer = field.explorer.transform;
            Position(player, explorer.position);
            player.style.rotate = new Rotate(Angle.Degrees(explorer.eulerAngles.y));
            status.text = $"^  You      Health  {field.Run.Health:0.##}      Survey  {field.SurveyCount}/{field.surveySites.Length}";
            if (field.Shared) status.text += $"     /     You are P{field.party.Slot+1}";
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

        // The square north-up chart spans 208 metres, centred on the basin at (0, 3).
        static void Position(Label pin, Vector3 position)
        {
            pin.style.left = Length.Percent(50f + position.x * 100f / 208f);
            pin.style.top = Length.Percent(50f - (position.z - 3f) * 100f / 208f);
        }
    }
}
