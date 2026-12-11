using UnityEngine;

namespace Polaris
{
    public sealed partial class FieldTrial
    {
        internal SporeGrove grove;
        SporeFall tumble;
        FallPose fall;
        internal bool Falling => fall!=null;
        internal bool Rising => fall!=null && fall.rise>0;
        Vector3 eyePosition, cameraBack, cameraTarget, cameraOffset;
        bool restoreLamp;
        Quaternion eyeRotation;

        internal void Launch(Vector3 point,Vector3 outward)
        {
            // The host calls this once per affected explorer. Landing and pose
            // replication never apply damage a second time.
            if (!CaseEquipped) Run.Inventory.Damage(Mathf.Clamp(rules.sporeIntegrityLoss,0,100));
            var away=Vector3.ProjectOnPlane(explorer.transform.position-point,Vector3.up).normalized;
            if (Vector3.Dot(away,outward)<.2f) away=(away+outward).normalized;
            if (away.sqrMagnitude<.1f) away=outward;
            explorer.SetFalling(true,proxy);
            tumble=new SporeFall(WorldRoot,explorer.transform,away);
            boardingRevision++;
            BeginFall(tumble.pose);
        }

        void BeginFall(FallPose pose)
        {
            fall=pose;
            InventoryOpen=false;
            if (Spells.Open) Spells.Cancel();
            if (!proxy)
            {
                var view=explorer.View.transform;
                eyePosition=view.localPosition;
                eyeRotation=view.localRotation;
                cameraBack=-explorer.transform.forward;
                cameraTarget=pose.waist;
                cameraOffset=Vector3.zero;
                restoreLamp=FlashlightOn;
                lighting.SetFlashlight(false);
            }
            RefreshControls();
        }

        void EndFall()
        {
            if (!Falling) return;
            tumble?.Dispose();
            tumble=null;
            fall=null;
            explorer.SetFalling(false,proxy);
            if (!proxy)
            {
                party.HideSelf();
                explorer.View.transform.SetLocalPositionAndRotation(eyePosition,eyeRotation);
                lighting.SetFlashlight(restoreLamp && OnFoot);
            }
            RefreshControls();
        }

        void AdvanceFall(float dt)
        {
            if (tumble==null) return;
            if (Run.Phase!=ExpeditionPhase.InField) { EndFall(); return; }
            bool done=tumble.Advance(dt);
            explorer.transform.position=tumble.Feet;
            if (done)
            {
                boardingRevision++;
                EndFall();
            }
        }

        // While airborne the host owns even the guest's position. The revision
        // change on recovery rejects delayed movement from before the launch.
        void MirrorFall(FallPose next,Vector3 position)
        {
            if (next==null && !Falling) return;
            if (!Falling)
            {
                explorer.SetFalling(true,false);
                BeginFall(next);
            }
            explorer.transform.position=position;
            if (next==null) EndFall();
            else fall=next;
        }

        void FollowFall()
        {
            if (Paused && !Shared) return;
            var view=explorer.View.transform;
            var focus=party.ShowSelf(fall);
            cameraTarget=Vector3.Lerp(cameraTarget,focus+Vector3.up*.32f,1-Mathf.Exp(-18*Time.deltaTime));
            var offset=cameraBack*3.8f+Vector3.up*1.75f;
            // A trunk may be directly behind the player at takeoff. Try a side
            // view or a higher angle before bringing the camera close.
            float best=-1;
            Vector3 chosen=offset;
            for (int i=0;i<4;i++)
            {
                var ray=i==3 ? Vector3.up*4+cameraBack*.6f :
                    Quaternion.AngleAxis(i==0 ? 0 : i==1 ? 65 : -65,Vector3.up)*offset;
                float distance=ray.magnitude;
                if (Physics.SphereCast(cameraTarget,.14f,ray.normalized,out var hit,distance,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    distance=Mathf.Max(.2f,hit.distance-.07f);
                float score=distance-i*.24f;
                if (score>best) { best=score; chosen=ray.normalized*distance; }
                if (i==0 && distance>2.2f) break;
            }
            cameraOffset=cameraOffset==Vector3.zero ? chosen :
                Vector3.Lerp(cameraOffset,chosen,1-Mathf.Exp(-10*Time.deltaTime));
            chosen=cameraOffset;
            if (Physics.SphereCast(cameraTarget,.14f,chosen.normalized,out var wall,chosen.magnitude,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                chosen=chosen.normalized*Mathf.Max(.2f,wall.distance-.07f);
            var pos=cameraTarget+chosen;
            var rotation=Quaternion.LookRotation(-chosen);
            float blend=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.75f,1,fall.rise));
            view.SetPositionAndRotation(Vector3.Lerp(pos,explorer.transform.TransformPoint(eyePosition),blend),
                Quaternion.Slerp(rotation,explorer.transform.rotation*eyeRotation,blend));
            if (blend>.72f) party.HideSelf();
        }

        internal sealed partial class Party
        {
            Avatar self;
            readonly FallPose[] receivedFalls={new(),new(),new(),new()};

            internal Vector3 ShowSelf(FallPose pose)
            {
                self ??= new Avatar(f,Guest ? Slot : 0);
                self.Set(f.explorer.transform.position,f.explorer.transform.eulerAngles.y,f.SelectedRole,
                    false,Vector3.forward,false,f.Weapon.Gear,default,pose);
                self.Animate();
                return self.Waist;
            }

            internal void HideSelf() => self?.Hide();

            sealed partial class Avatar
            {
                FallPose fallen;
                Transform[] joints;
                readonly Quaternion[] previous=new Quaternion[10];
                internal Vector3 Waist => torso.position;

                void PoseFall(float t)
                {
                    joints ??= new[] {torso,head,leftArm,leftElbow,rightArm,rightElbow,left,leftKnee,right,rightKnee};
                    torso.position=Vector3.Lerp(torso.position,fallen.waist,t);
                    for (int i=0;i<joints.Length;i++) previous[i]=joints[i].rotation;
                    for (int i=0;i<joints.Length;i++)
                        joints[i].rotation=Quaternion.Slerp(previous[i],fallen.rotation[i],t);
                    left.position=torso.TransformPoint(new(-.14f,-.02f,0));
                    right.position=torso.TransformPoint(new(.14f,-.02f,0));
                }
            }
        }
    }
}
