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

            void ShowAvatar(int i,bool active,Vector3 p,float yaw,ExplorerRole role,bool lamp,Vector3 look,bool seated,
                FieldGear gear,TeamMotion motion,FallPose fall)
            {
                if (!active) { HideAvatar(i); return; }
                avatars[i] ??= new Avatar(f,i);
                avatars[i].Set(p,yaw,role,lamp,look,seated,gear,motion,fall);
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

            sealed partial class Avatar
            {
                readonly Transform root, left, right, hood, leftArm, rightArm;
                readonly AudioSource sound;
                readonly Light light;
                readonly Material fabric;
                readonly Transform carry;
                readonly MeshRenderer original;
                readonly FieldModel variants;
                readonly ExplorerArms arms;
                readonly Color team;
                FieldGear? displayed;
                float pitch;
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
                    Transform Pivot(Transform parent,string name,Vector3 position)
                    {
                        var pivot=new GameObject(name).transform;
                        pivot.SetParent(parent,false);
                        pivot.localPosition=position;
                        return pivot;
                    }
                    Transform Leg(float side,out Transform knee)
                    {
                        var hip=Pivot(root,"Hip",new(side*.14f,.83f,0));
                        Part(hip,"Thigh",PrimitiveType.Cube,new(0,-.18f,0),new(.19f,.39f,.21f),coat);
                        knee=Pivot(hip,"Knee",new(0,-.36f,0));
                        Part(knee,"Shin",PrimitiveType.Cube,new(0,-.16f,0),new(.18f,.36f,.19f),coat);
                        Part(knee,"Boot",PrimitiveType.Cube,new(0,-.35f,.04f),new(.2f,.23f,.3f),slate);
                        return hip;
                    }
                    left=Leg(-1,out leftKnee); right=Leg(1,out rightKnee);
                    torso=Pivot(root,"Torso",new(0,.85f,0));
                    head=Pivot(torso,"Head",new(0,.65f,0));
                    Part(torso,"Jacket",PrimitiveType.Capsule,new(0,.28f,0),new(.49f,.39f,.35f),coat);
                    Part(torso,"Belt",PrimitiveType.Cube,new(0,.04f,0),new(.45f,.1f,.33f),slate);
                    Part(torso,"Pack",PrimitiveType.Cube,new(0,.29f,-.22f),new(.39f,.48f,.23f),slate);
                    Part(torso,"Top flap",PrimitiveType.Cube,new(0,.46f,-.25f),new(.41f,.13f,.21f),coat);
                    Part(torso,"Team stripe",PrimitiveType.Cube,new(0,.45f,-.36f),new(.32f,.045f,.016f),trim);
                    Part(torso,"Outer pocket",PrimitiveType.Cube,new(0,.21f,-.35f),new(.31f,.19f,.09f),coat);
                    Transform Arm(int side,out Transform elbow)
                    {
                        var arm=Pivot(torso,"Shoulder",new(side*.278f,.49f,0));
                        Part(arm,"Sleeve",PrimitiveType.Capsule,new(0,-.10f,0),new(.16f,.19f,.18f),coat);
                        Part(arm,"Band",PrimitiveType.Cylinder,new(0,-.10f,0),new(.17f,.035f,.19f),trim);
                        elbow=Pivot(arm,"Elbow",new(0,-.24f,0));
                        Part(elbow,"Cuff",PrimitiveType.Capsule,new(0,-.09f,0),new(.15f,.16f,.16f),coat);
                        Part(elbow,"Glove",PrimitiveType.Cube,new(0,-.25f,.04f),new(.14f,.16f,.16f),slate);
                        Part(torso,"Harness",PrimitiveType.Cube,new(side*.14f,.34f,.13f),new(.055f,.46f,.075f),slate);
                        return arm;
                    }
                    leftArm=Arm(-1,out leftElbow); rightArm=Arm(1,out rightElbow);
                    bottle=Part(rightElbow,"Tonic",PrimitiveType.Cylinder,new(0,-.34f,.045f),new(.088f,.076f,.088f),trim);
                    // Remote avatars only need artwork. Never clone the local controller or effects.
                    team=trim;
                    carry=Pivot(torso,"Carried outfit",new(0,.45f,.10f));
                    var prop=new GameObject("Team gear",typeof(MeshFilter),typeof(MeshRenderer));
                    prop.transform.SetParent(carry,false);
                    prop.transform.SetLocalPositionAndRotation(new(.18f,-.06f,.11f),Quaternion.Euler(9,-48,0));
                    var source=f.rules.issuedCarbine.Artwork;
                    prop.GetComponent<MeshFilter>().sharedMesh=source.GetComponent<MeshFilter>().sharedMesh;
                    original=prop.GetComponent<MeshRenderer>();
                    original.sharedMaterials=source.GetComponent<MeshRenderer>().sharedMaterials;
                    original.shadowCastingMode=ShadowCastingMode.Off;
                    variants=new FieldModel(prop.transform);
                    arms=new ExplorerArms(carry);
                    Part(head,"Helmet",PrimitiveType.Sphere,new(0,.125f,0),new(0.37f,0.4f,0.36f),slate);
                    Part(head,"Shell",PrimitiveType.Sphere,new(0,.21f,0),new(0.42f,0.25f,0.43f),coat);
                    Part(head,"Helmet band",PrimitiveType.Cylinder,new(0,.175f,0),new(0.415f,0.023f,0.435f),trim);
                    Part(head,"Visor",PrimitiveType.Cube,new(0,.11f,0.15f),new(0.32f,0.11f,0.12f),new(0.10f,0.21f,0.26f));
                    Part(head,"Lamp",PrimitiveType.Cube,new(0,.235f,0.211f),new(0.085f,0.06f,0.05f),Color.white);
                    hood=Part(torso,"Mage collar",PrimitiveType.Cube,new(0,.61f,0),new(0.61f,0.12f,0.42f),new(0.5f,0.29f,0.74f));
                    light=new GameObject("Head lamp").AddComponent<Light>();
                    light.transform.SetParent(head,false); light.transform.localPosition=new(0,.24f,0.24f);
                    light.type=LightType.Spot; light.spotAngle=46; light.range=15; light.intensity=22;
                    light.shadows=LightShadows.None;
                    sound=root.gameObject.AddComponent<AudioSource>(); sound.spatialBlend=1; sound.minDistance=3; sound.maxDistance=38;
                    sound.rolloffMode=AudioRolloffMode.Linear;
                    Hide();
                }

                internal void Set(Vector3 p,float yaw,ExplorerRole role,bool lamp,Vector3 look,bool sitting,
                    FieldGear gear,TeamMotion next,FallPose fall)
                {
                    goal=p; turn=Quaternion.Euler(0,yaw,0);
                    bool snap=!Visible || sitting!=seated || (fallen==null)!=(fall==null) || (goal-root.position).sqrMagnitude>16;
                    fallen=fall;
                    if (snap || sitting) root.SetPositionAndRotation(goal,turn);
                    seated=sitting;
                    if (displayed != gear)
                    {
                        original.enabled=gear==FieldGear.Carbine;
                        variants.Show(gear);
                        arms.Dress(gear,team,original.transform);
                        displayed=gear;
                    }
                    gaze=look;
                    pitch=-Mathf.Asin(Mathf.Clamp(look.y,-1,1))*Mathf.Rad2Deg*.68f;
                    ReceiveMotion(next,snap);
                    if (snap && fallen!=null) PoseFall(1);
                    root.gameObject.SetActive(true);
                    hood.gameObject.SetActive(role==ExplorerRole.Mage);
                    light.enabled=lamp && fallen==null;
                }
                internal void Play(AudioClip clip) => sound.PlayOneShot(clip,GameOptions.EffectsGain);
                internal void Hide() => root.gameObject.SetActive(false);
                internal void Remove()
                {
                    arms.Dispose();
                    variants.Dispose();
                    if (root) Destroy(root.gameObject);
                    Destroy(fabric);
                }
            }
        }
    }
}
