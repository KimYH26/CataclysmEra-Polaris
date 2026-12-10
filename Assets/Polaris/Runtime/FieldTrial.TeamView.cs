using UnityEngine;
using UnityEngine.Rendering;

namespace Polaris
{
    public sealed partial class FieldTrial
    {
        internal sealed partial class Party
        {
            internal static readonly Color[] Colors = {
                new Color(1f,0.72f,0.23f), new Color(0.22f,0.84f,1f),
                new Color(0.87f,0.55f,1f), new Color(0.44f,1f,0.55f)
            };
            internal bool Mate(int i, out Vector3 position)
            {
                var a = avatars[i];
                position = a?.Position ?? default;
                return a != null && a.Visible;
            }

            void ShowAvatar(int i,bool active,Vector3 p,float yaw,ExplorerRole role,bool lamp,Vector3 look,bool seated)
            {
                if (!active) { HideAvatar(i); return; }
                avatars[i] ??= new Avatar(f,i);
                avatars[i].Set(p,yaw,role,lamp,look,seated);
            }

            void HideAvatar(int i) => avatars[i]?.Hide();
            void ClearAvatars()
            {
                for (int i=0;i<4;i++)
                {
                    avatars[i]?.Remove();
                    avatars[i] = null;
                    pulses[i]?.Hide();
                }
            }

            void ShowPulse(int i,int spell,Vector3 center)
            {
                pulses[i] ??= new SpellRing(f,f.transform);
                pulses[i].Show(center,spell%3==0 ? 0.85f : spell%3==1 ? 4f : 9f,(SpellEffect)(spell/9));
                hidePulse[i] = Time.time + 0.45f;
            }

            void AnimateTeam()
            {
                for (int i=0;i<4;i++)
                {
                    avatars[i]?.Animate();
                    if (hidePulse[i] > 0 && Time.time >= hidePulse[i])
                    {
                        pulses[i]?.Hide();
                        hidePulse[i] = 0;
                    }
                }
            }

            sealed class Avatar
            {
                readonly Transform root, left, right, hood, leftArm, rightArm;
                readonly AudioSource sound;
                readonly Light light;
                readonly Material fabric;
                Vector3 goal;
                Quaternion turn;
                float stride;
                bool seated;
                internal bool Visible => root.gameObject.activeSelf;
                internal Vector3 Position => root.position;

                internal Avatar(FieldTrial f,int slot)
                {
                    root = new GameObject("Polaris P"+(slot+1)).transform;
                    root.SetParent(f.transform,false);
                    fabric = new Material(f.sampleCanister.GetComponent<Renderer>().sharedMaterial);
                    fabric.DisableKeyword("_EMISSION");
                    var slate = new Color(0.12f,0.19f,0.24f);
                    var coat = new Color(0.32f,0.42f,0.39f);
                    var trim = Colors[slot];
                    Transform Part(Transform parent,string name,PrimitiveType shape,Vector3 pos,Vector3 scale,Color color)
                    {
                        var piece = GameObject.CreatePrimitive(shape);
                        piece.name = name;
                        var collider = piece.GetComponent<Collider>();
                        collider.enabled = false;
                        Destroy(collider);
                        var t = piece.transform;
                        t.SetParent(parent,false); t.localPosition = pos; t.localScale = scale;
                        var renderer = piece.GetComponent<Renderer>();
                        renderer.sharedMaterial = fabric;
                        renderer.shadowCastingMode = ShadowCastingMode.Off;
                        var block = new MaterialPropertyBlock();
                        block.SetColor("_BaseColor",color); block.SetColor("_Color",color);
                        renderer.SetPropertyBlock(block);
                        return t;
                    }
                    Transform Leg(float side)
                    {
                        var pivot = new GameObject("Hip").transform;
                        pivot.SetParent(root,false); pivot.localPosition = new Vector3(side*0.14f,0.83f,0);
                        Part(pivot,"Leg",PrimitiveType.Cube,new(0,-0.33f,0),new(0.19f,0.67f,0.21f),coat);
                        Part(pivot,"Boot",PrimitiveType.Cube,new(0,-0.71f,0.04f),new(0.2f,0.23f,0.3f),slate);
                        return pivot;
                    }
                    left=Leg(-1); right=Leg(1);
                    Part(root,"Jacket",PrimitiveType.Capsule,new(0,1.13f,0),new(0.49f,0.39f,0.35f),coat);
                    Part(root,"Belt",PrimitiveType.Cube,new(0,0.89f,0),new(0.45f,0.1f,0.33f),slate);
                    Part(root,"Pack",PrimitiveType.Cube,new(0,1.14f,-0.22f),new(0.39f,0.48f,0.23f),slate);
                    Part(root,"Top flap",PrimitiveType.Cube,new(0,1.31f,-0.25f),new(0.41f,0.13f,0.21f),coat);
                    Part(root,"Team stripe",PrimitiveType.Cube,new(0,1.30f,-0.36f),new(0.32f,0.045f,0.016f),trim);
                    Part(root,"Outer pocket",PrimitiveType.Cube,new(0,1.06f,-0.35f),new(0.31f,0.19f,0.09f),coat);
                    Transform Arm(int side)
                    {
                        var arm = new GameObject("Shoulder").transform;
                        arm.SetParent(root,false); arm.localPosition=new(side*0.278f,1.34f,0);
                        Part(arm,"Sleeve",PrimitiveType.Capsule,new(0,-0.20f,0),new(0.16f,0.29f,0.18f),coat);
                        Part(arm,"Band",PrimitiveType.Cylinder,new(0,-0.10f,0),new(0.17f,0.035f,0.19f),trim);
                        Part(arm,"Glove",PrimitiveType.Cube,new(0,-0.49f,0.04f),new(0.14f,0.16f,0.16f),slate);
                        Part(root,"Harness",PrimitiveType.Cube,new(side*0.14f,1.19f,0.13f),new(0.055f,0.46f,0.075f),slate);
                        return arm;
                    }
                    leftArm=Arm(-1); rightArm=Arm(1);
                    Part(root,"Helmet",PrimitiveType.Sphere,new(0,1.625f,0),new(0.37f,0.4f,0.36f),slate);
                    Part(root,"Shell",PrimitiveType.Sphere,new(0,1.71f,0),new(0.42f,0.25f,0.43f),coat);
                    Part(root,"Helmet band",PrimitiveType.Cylinder,new(0,1.675f,0),new(0.415f,0.023f,0.435f),trim);
                    Part(root,"Visor",PrimitiveType.Cube,new(0,1.61f,0.15f),new(0.32f,0.11f,0.12f),new(0.10f,0.21f,0.26f));
                    Part(root,"Lamp",PrimitiveType.Cube,new(0,1.735f,0.211f),new(0.085f,0.06f,0.05f),Color.white);
                    hood=Part(root,"Mage collar",PrimitiveType.Cube,new(0,1.46f,0),new(0.61f,0.12f,0.42f),new(0.5f,0.29f,0.74f));
                    light=new GameObject("Head lamp").AddComponent<Light>();
                    light.transform.SetParent(root,false); light.transform.localPosition=new(0,1.74f,0.24f);
                    light.type=LightType.Spot; light.spotAngle=46; light.range=15; light.intensity=22;
                    light.shadows=LightShadows.None;
                    sound=root.gameObject.AddComponent<AudioSource>(); sound.spatialBlend=1; sound.minDistance=3; sound.maxDistance=38;
                    sound.rolloffMode=AudioRolloffMode.Linear;
                    Hide();
                }

                internal void Set(Vector3 p,float yaw,ExplorerRole role,bool lamp,Vector3 look,bool sitting)
                {
                    goal=p; turn=Quaternion.Euler(0,yaw,0);
                    if (!Visible || sitting || seated || (goal-root.position).sqrMagnitude>16) root.SetPositionAndRotation(goal,turn);
                    seated=sitting;
                    root.gameObject.SetActive(true);
                    hood.gameObject.SetActive(role==ExplorerRole.Mage);
                    light.enabled=lamp;
                    if (lamp && look.sqrMagnitude>0.1f) light.transform.rotation=Quaternion.LookRotation(look);
                }

                internal void Animate()
                {
                    if (!Visible) return;
                    float t=1-Mathf.Exp(-Time.deltaTime*20f);
                    Vector3 next=Vector3.Lerp(root.position,goal,t);
                    float distance=Vector3.Distance(root.position,next);
                    stride+=distance*4.3f;
                    float swing=25*Mathf.Sin(stride)*Mathf.Clamp01(distance/Mathf.Max(Time.deltaTime*3,0.001f));
                    left.localRotation=Quaternion.Euler(seated ? -65 : swing,0,0);
                    right.localRotation=Quaternion.Euler(seated ? -65 : -swing,0,0);
                    leftArm.localRotation=Quaternion.Euler(seated ? -45 : -swing-7,0,0);
                    rightArm.localRotation=Quaternion.Euler(seated ? -45 : swing-7,0,0);
                    root.SetPositionAndRotation(next,Quaternion.Slerp(root.rotation,turn,t));
                }
                internal void Play(AudioClip clip) => sound.PlayOneShot(clip);
                internal void Hide() => root.gameObject.SetActive(false);
                internal void Remove() { if (root) Destroy(root.gameObject); Destroy(fabric); }
            }
        }
    }
}
