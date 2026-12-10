using UnityEngine;

namespace Polaris
{
    // One visible bottle represents a pile of the same kind at this location.
    internal sealed class TonicPickup
    {
        readonly GameObject bottle;
        public TonicStack Stock { get; }
        public Vector3 Ground { get; }
        public int Count { get; set; }

        public TonicPickup(TonicStack stock, bool health, Vector3 ground, Transform parent, Material material)
        {
            Stock = stock;
            Ground = ground;
            bottle = new GameObject(health ? "Dropped health tonic" : "Dropped mana tonic");
            bottle.transform.SetParent(parent, false);
            bottle.transform.position = ground;
            Color liquid = health ? new Color(1f, 0.24f, 0.13f) : new Color(0.12f, 0.53f, 1f);
            Color cap = new Color(0.13f, 0.18f, 0.22f);
            Part("Bottle", PrimitiveType.Cylinder, 0.14f, new Vector3(0.22f, 0.14f, 0.22f), liquid);
            Part("Band", PrimitiveType.Cylinder, 0.18f, new Vector3(0.225f, 0.019f, 0.225f), Color.white);
            Part("Neck", PrimitiveType.Cylinder, 0.3f, new Vector3(0.12f, 0.03f, 0.12f), liquid);
            Part("Cap", PrimitiveType.Cylinder, 0.345f, new Vector3(0.15f, 0.02f, 0.15f), cap);
            if (health)
                Part("Cross", PrimitiveType.Cube, 0.18f, new Vector3(0.038f, 0.15f, 0.225f), Color.white);
            else
                Part("Second band", PrimitiveType.Cylinder, 0.1f, new Vector3(0.225f, 0.012f, 0.225f), Color.white);

            void Part(string name, PrimitiveType shape, float height, Vector3 scale, Color color)
            {
                var part = GameObject.CreatePrimitive(shape);
                part.name = name;
                part.GetComponent<Collider>().enabled = false;
                part.transform.SetParent(bottle.transform, false);
                part.transform.localPosition = Vector3.up * height;
                part.transform.localScale = scale;
                var renderer = part.GetComponent<Renderer>();
                renderer.sharedMaterial = material;
                var tint = new MaterialPropertyBlock();
                tint.SetColor("_BaseColor", color);
                tint.SetColor("_EmissionColor", color * 0.35f);
                renderer.SetPropertyBlock(tint);
            }
        }

        public void Remove()
        {
            bottle.SetActive(false);
            Object.Destroy(bottle);
        }
    }
}
