using UnityEngine;
using UnityEngine.UIElements;

namespace Polaris
{
    internal enum ItemMark { Field, Wisp, Nova, Health, Mana, Supply, Case, Earth, Stone, Plant, Resin, Tissue, Lamp }

    // UI Toolkit caches the geometry until the represented item changes.
    internal sealed class ItemIcon : VisualElement
    {
        ItemMark mark;
        internal ItemMark Mark
        {
            get => mark;
            set { if (mark != value) { mark = value; MarkDirtyRepaint(); } }
        }

        internal static ItemMark For(FieldGear gear) => gear switch
        {
            FieldGear.Wisp => ItemMark.Wisp,
            FieldGear.Nova => ItemMark.Nova,
            _ => ItemMark.Field
        };

        internal static ItemMark Sample(string id)
        {
            if (id.StartsWith("creature-tissue") || id == "listener-tissue") return ItemMark.Tissue;
            return id switch
            {
                "west-soil" or "rim-11" or "rim-13" => ItemMark.Earth,
                "east-rock" or "outer-1" or "outer-3" or "rim-7" or "rim-8" => ItemMark.Stone,
                "outer-2" or "rim-9" or "rim-10" or "rim-12" => ItemMark.Plant,
                "outer-0" or "rim-6" => ItemMark.Resin,
                _ => ItemMark.Case
            };
        }

        internal ItemIcon(ItemMark kind)
        {
            mark = kind;
            pickingMode = PickingMode.Ignore;
            AddToClassList("item-icon");
            if (kind == ItemMark.Field || kind == ItemMark.Wisp || kind == ItemMark.Nova)
                AddToClassList("gear-icon");
            generateVisualContent += context => Draw(context.painter2D);
        }

        internal static ItemIcon Attach(VisualElement row, string id, ItemMark kind)
        {
            var icon = row.Q<ItemIcon>(id);
            if (icon == null)
            {
                icon = new ItemIcon(kind) { name = id };
                row.Insert(0,icon);
            }
            return icon;
        }

        static readonly Color Ink = new Color32(17,32,42,255);
        static readonly Color White = new Color32(235,249,240,255);
        static readonly Color Mint = new Color32(104,231,201,255);
        static readonly Color Gold = new Color32(253,192,90,255);
        static readonly Color Blue = new Color32(103,185,255,255);
        static readonly Color Rose = new Color32(255,104,124,255);
        static readonly Color Violet = new Color32(197,126,255,255);

        static void Shape(Painter2D p, Color color, params Vector2[] points)
        {
            p.fillColor = color;
            p.BeginPath();
            p.MoveTo(points[0]);
            for (int i=1;i<points.Length;i++) p.LineTo(points[i]);
            p.ClosePath();
            p.Fill();
        }

        static void Box(Painter2D p, Color c, float x, float y, float w, float h) =>
            Shape(p,c,new(x,y),new(x+w,y),new(x+w,y+h),new(x,y+h));

        static void Gem(Painter2D p, Color tint, float x, float y, float w, float h)
        {
            Shape(p,tint,new(x,y-h),new(x+w,y),new(x,y+h),new(x-w,y));
            Shape(p,White,new(x,y-h),new(x-1,y),new(x-w,y));
            Shape(p,Color.Lerp(tint,Ink,.45f),new(x+w,y),new(x-1,y),new(x,y+h));
        }

        void Draw(Painter2D p)
        {
            switch (mark)
            {
                case ItemMark.Field:
                case ItemMark.Wisp:
                case ItemMark.Nova:
                    FieldArt.Draw(p,mark,contentRect);
                    break;
                case ItemMark.Health:
                case ItemMark.Mana:
                    bool hp = mark == ItemMark.Health;
                    Box(p,Gold,12,3,8,4);
                    Shape(p,White,new(11,7),new(21,7),new(21,11),new(26,15),new(26,26),new(23,29),new(9,29),new(6,26),new(6,15),new(11,11));
                    Box(p,Ink,13,9,6,3);
                    Box(p,hp ? Rose : Blue,8,15,16,12);
                    if (hp) { Box(p,Ink,14.5f,16,3,10); Box(p,Ink,11,19.5f,10,3); }
                    else Gem(p,Ink,16,21,4,5);
                    break;
                case ItemMark.Supply:
                    Box(p,Gold,4,9,24,17);
                    Box(p,White,3,6,26,5);
                    Box(p,Ink,4,12,24,2);
                    for (int i=0;i<3;i++) Box(p,Ink,10+i*5,16,3,7);
                    break;
                case ItemMark.Lamp:
                    Shape(p,Gold,new(16,9),new(27,2),new(30,13),new(22,16));
                    Shape(p,White,new(4,23),new(13,14),new(13,10),new(23,20),new(19,20),new(10,29));
                    break;
                case ItemMark.Plant:
                    Shape(p,Mint,new(15,26),new(15,12),new(22,5),new(29,4),new(26,16),new(18,21),new(18,28));
                    Shape(p,new Color32(166,205,92,255),new(14,23),new(5,19),new(3,10),new(11,12),new(14,16));
                    Shape(p,Ink,new(17,21),new(24,10),new(18,16));
                    break;
                case ItemMark.Stone:
                    Gem(p,Blue,13,15,8,13);
                    Gem(p,Violet,23,20,5,8);
                    break;
                case ItemMark.Resin:
                    Gem(p,Gold,16,17,10,13);
                    Gem(p,White,23,7,3,4);
                    break;
                case ItemMark.Tissue:
                    Shape(p,Rose,new(4,18),new(9,7),new(23,5),new(29,14),new(21,26),new(9,27));
                    Shape(p,White,new(7,20),new(13,11),new(22,9),new(15,14));
                    Shape(p,Ink,new(12,23),new(22,13),new(24,15),new(17,22));
                    break;
                case ItemMark.Earth:
                    Shape(p,Gold,new(4,10),new(15,4),new(28,10),new(16,16));
                    for (int y=13;y<=19;y+=6)
                        Shape(p,y==13 ? White : Gold,new(4,y),new(16,y+6),new(28,y),new(28,y+4),new(16,y+10),new(4,y+4));
                    break;
                default:
                    Box(p,White,8,6,16,22);
                    Box(p,Blue,6,4,20,5);
                    Box(p,Ink,10,12,12,13);
                    Gem(p,Mint,16,18,5,6);
                    break;
            }
        }
    }
}
