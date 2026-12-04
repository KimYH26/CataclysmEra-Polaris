using UnityEngine;

namespace Polaris
{
    // A case belongs to one expedition. Its contents never occupy sample slots.
    internal sealed class AmmoPickup
    {
        readonly GameObject box;
        public Vector3 Ground { get; }
        public int Count { get; set; }

        public AmmoPickup(Vector3 ground, Transform parent, Material material)
        {
            Ground = ground;
            box = MakePart("Reserve ammo", parent, material, new Color(1f, 0.65f, 0.12f));
            box.transform.position = ground + Vector3.up * 0.12f;
            box.transform.localScale = new Vector3(0.46f, 0.24f, 0.32f);
            var band = MakePart("Case band", box.transform, material, new Color(0.09f, 0.15f, 0.18f));
            band.transform.localPosition = Vector3.zero;
            band.transform.localScale = new Vector3(0.24f, 1.04f, 1.04f);
        }

        static GameObject MakePart(string name, Transform parent, Material material, Color color)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.GetComponent<Collider>().enabled = false;
            var renderer = part.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            var tint = new MaterialPropertyBlock();
            tint.SetColor("_BaseColor", color);
            tint.SetColor("_EmissionColor", color * 0.35f);
            renderer.SetPropertyBlock(tint);
            return part;
        }

        public void Remove()
        {
            box.SetActive(false);
            Object.Destroy(box);
        }
    }
}
