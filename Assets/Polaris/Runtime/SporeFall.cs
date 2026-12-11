using System.IO;
using UnityEngine;

namespace Polaris
{
    // World rotations in avatar order: jacket, helmet, left/right upper and
    // lower arms, then left/right thighs and shins. The jacket pivots at the waist.
    internal sealed class FallPose
    {
        internal Vector3 waist;
        internal readonly Quaternion[] rotation=new Quaternion[10];
        internal float rise;

        internal void Write(BinaryWriter w)
        {
            w.Point(waist);
            w.Write((byte)Mathf.RoundToInt(rise*255));
            foreach (var q in rotation)
            {
                w.Write((short)(q.x*32767)); w.Write((short)(q.y*32767));
                w.Write((short)(q.z*32767)); w.Write((short)(q.w*32767));
            }
        }

        internal void Read(BinaryReader r)
        {
            waist=r.Point();
            rise=r.ReadByte()/255f;
            for (int i=0;i<rotation.Length;i++)
                rotation[i]=new Quaternion(r.ReadInt16()/32767f,r.ReadInt16()/32767f,
                    r.ReadInt16()/32767f,r.ReadInt16()/32767f).normalized;
        }
    }

    // Only the host (or solo game) simulates joints. Visual avatars have no
    // colliders, and remote clients interpolate the same pose without resimulation.
    internal sealed class SporeFall
    {
        const int World=Physics.DefaultRaycastLayers;
        readonly Transform rig;
        readonly Rigidbody[] bones=new Rigidbody[10];
        readonly Collider[] shapes=new Collider[10];
        readonly Quaternion facing;
        readonly Vector3 origin;
        readonly FallPose landed=new();
        internal readonly FallPose pose=new();
        internal Vector3 Feet { get; private set; }
        float elapsed,contact,recovery;
        bool rising,paused;

        internal SporeFall(Transform parent,Transform player,Vector3 away)
        {
            origin=Feet=player.position;
            facing=Quaternion.Euler(0,player.eulerAngles.y,0);
            rig=new GameObject("Airborne explorer physics").transform;
            rig.SetParent(parent,false);
            Bone(0,-1,new(0,.85f,0),new(0,.29f,0),.69f,.235f,10,0);
            Bone(1,0,new(0,1.50f,0),new(0,.13f,0),.42f,.19f,2,32);
            for (int s=0;s<2;s++)
            {
                float side=s==0 ? -1 : 1;
                int arm=2+2*s,leg=6+2*s;
                Bone(arm,0,new(side*.278f,1.34f,0),new(0,-.11f,0),.31f,.085f,1.3f,90);
                Bone(arm+1,arm,new(side*.278f,1.10f,0),new(0,-.14f,0),.33f,.075f,1,12,-115,5);
                Bone(leg,0,new(side*.14f,.83f,0),new(0,-.17f,0),.41f,.105f,3,46);
                Bone(leg+1,leg,new(side*.14f,.47f,0),new(0,-.22f,0),.47f,.10f,2,8,-5,105);
            }
            Vector3 spin=Vector3.Cross(Vector3.up,away)*4.1f+Vector3.up*1.3f;
            for (int i=0;i<bones.Length;i++)
            {
                for (int j=0;j<i;j++) Physics.IgnoreCollision(shapes[i],shapes[j]);
                var rb=bones[i];
                rb.linearVelocity=away*13f+Vector3.up*7.2f+Vector3.Cross(spin,rb.worldCenterOfMass-bones[0].worldCenterOfMass);
                var flail=i switch {
                    2=>new Vector3(-2,0,-5), 4=>new Vector3(3,0,5),
                    6=>new Vector3(-3,0,-1), 8=>new Vector3(2,0,1),
                    7 or 9=>new Vector3(4,0,0), _=>Vector3.zero
                };
                rb.angularVelocity=spin+facing*flail;
            }
            Capture();
        }

        void Bone(int i,int parent,Vector3 pivot,Vector3 center,float height,float radius,float mass,
            float swing,float min=-38,float max=38)
        {
            var obj=new GameObject("Joint "+i);
            obj.layer=2; // Ignore Raycast: the camera and landing probes must ignore the falling body.
            obj.transform.SetParent(rig,false);
            obj.transform.SetPositionAndRotation(origin+facing*pivot,facing);
            var shape=obj.AddComponent<CapsuleCollider>();
            shape.center=center; shape.radius=radius; shape.height=height;
            shapes[i]=shape;
            var rb=bones[i]=obj.AddComponent<Rigidbody>();
            rb.mass=mass;
            rb.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
            rb.solverIterations=12;
            rb.solverVelocityIterations=4;
            rb.angularDamping=.52f;
            if (parent<0) return;
            var joint=obj.AddComponent<CharacterJoint>();
            joint.connectedBody=bones[parent];
            joint.anchor=Vector3.zero;
            joint.autoConfigureConnectedAnchor=false;
            joint.connectedAnchor=bones[parent].transform.InverseTransformPoint(obj.transform.position);
            joint.axis=Vector3.right; joint.swingAxis=Vector3.up;
            joint.lowTwistLimit=new SoftJointLimit {limit=min};
            joint.highTwistLimit=new SoftJointLimit {limit=max};
            joint.swing1Limit=new SoftJointLimit {limit=swing};
            joint.swing2Limit=new SoftJointLimit {limit=swing};
            joint.enableProjection=true;
            joint.projectionDistance=.06f;
        }

        readonly Vector3[] speed=new Vector3[10],spin=new Vector3[10];
        internal void Pause(bool value)
        {
            if (rising || paused==value) return;
            paused=value;
            for (int i=0;i<bones.Length;i++)
            {
                var rb=bones[i];
                if (value)
                {
                    speed[i]=rb.linearVelocity; spin[i]=rb.angularVelocity;
                    rb.collisionDetectionMode=CollisionDetectionMode.Discrete;
                    rb.isKinematic=true;
                }
                else
                {
                    rb.isKinematic=false;
                    rb.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
                    rb.linearVelocity=speed[i]; rb.angularVelocity=spin[i];
                }
            }
        }

        void Capture()
        {
            pose.waist=bones[0].position;
            for (int i=0;i<bones.Length;i++) pose.rotation[i]=bones[i].rotation;
        }

        bool Supported()
        {
            if (bones[0].linearVelocity.y>1.6f) return false;
            for (int i=0;i<bones.Length;i++)
            {
                var bounds=shapes[i].bounds;
                if (Physics.Raycast(bounds.center,Vector3.down,out var hit,bounds.extents.y+.09f,World,
                    QueryTriggerInteraction.Ignore) && hit.normal.y>.55f) return true;
            }
            return false;
        }

        static bool StandAt(Vector3 near,out Vector3 feet)
        {
            feet=default;
            if (Mathf.Abs(near.x)>88 || Mathf.Abs(near.z-3)>103) return false;
            if (!Physics.Raycast(near+Vector3.up*1.45f,Vector3.down,out var hit,4.5f,World,
                QueryTriggerInteraction.Ignore) || hit.normal.y<.71f) return false;
            feet=hit.point+Vector3.up*.045f;
            return !Physics.CheckCapsule(feet+Vector3.up*.38f,feet+Vector3.up*1.47f,.325f,World,
                QueryTriggerInteraction.Ignore);
        }

        Vector3 StandingSpace()
        {
            if (StandAt(pose.waist,out var feet)) return feet;
            for (int ring=1;ring<=6;ring++)
                for (int j=0;j<12;j++)
                {
                    float a=j*Mathf.PI/6;
                    var p=pose.waist+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*(ring*.45f);
                    if (StandAt(p,out feet)) return feet;
                }
            return origin;
        }

        internal bool Advance(float dt)
        {
            if (paused) return false;
            if (!rising)
            {
                elapsed+=dt;
                Capture();
                Feet=pose.waist-Vector3.up*.45f;
                contact=elapsed>.26f && Supported() ? contact+dt : 0;
                if (contact<.28f && elapsed<7 && pose.waist.y>-9) return false;
                Feet=StandingSpace();
                landed.waist=Vector3.Distance(Feet,pose.waist)>4 ? Feet+Vector3.up*.32f : pose.waist;
                System.Array.Copy(pose.rotation,landed.rotation,bones.Length);
                rising=true;
                Dispose();
            }
            recovery+=dt;
            // Roll into a crouch before straightening. Keep the boots above the
            // landing plane even when the original tumble ended upside down.
            float t=pose.rise=Mathf.Clamp01(recovery/1.12f);
            float fold=Mathf.SmoothStep(0,1,t/.56f);
            float stand=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.50f,1,t));
            pose.waist=Vector3.Lerp(landed.waist,Feet+Vector3.up*Mathf.Lerp(.51f,.85f,stand),fold);
            for (int i=0;i<bones.Length;i++)
            {
                float bend=i switch { 0=>42, 1=>12, 6 or 8=>-62, 7 or 9=>51, 2 or 4=>-13, _=>-34 };
                var upright=facing*Quaternion.Euler(bend*(1-stand),0,0);
                pose.rotation[i]=Quaternion.Slerp(landed.rotation[i],upright,fold);
            }
            for (int i=6;i<=8;i+=2)
            {
                var hip=pose.rotation[0]*new Vector3(i==6 ? -.14f : .14f,-.02f,0);
                var knee=hip+pose.rotation[i]*(Vector3.down*.36f);
                var boot=knee+pose.rotation[i+1]*new Vector3(0,-.45f,.04f);
                pose.waist.y=Mathf.Max(pose.waist.y,Feet.y-Mathf.Min(knee.y-.09f,boot.y));
            }
            return t>=1;
        }

        internal void Dispose()
        {
            if (!rig) return;
            rig.gameObject.SetActive(false);
            Object.Destroy(rig.gameObject);
        }
    }
}
