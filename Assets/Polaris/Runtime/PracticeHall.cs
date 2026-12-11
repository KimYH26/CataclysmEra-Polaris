using System;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace Polaris
{
    // The hall borrows only the camera. Reports, carried items and the camp save stay untouched.
    internal sealed partial class PracticeHall : IDisposable
    {
        internal enum Drill { Idle, Gallery, Survey, Return, RangeResult, RecoveryResult }
        internal static readonly Vector3 Origin = new(0,600,0);
        internal static readonly Vector3 Range = new(-8,0,4), Sample = new(8,0,4),
            Scanner = new(13,1,16), Shuttle = new(4,0,17), Desk = new(0,0,2.6f);
        internal static readonly Vector3[] Boards = {
            new(-13,2,14), new(-10.5f,3.6f,14), new(-8,1.65f,14),
            new(-5.5f,3.6f,14), new(-3,2,14)
        };
        internal sealed class Records
        {
            internal int hits, integrity;
            internal float time;
        }

        readonly Records best;
        readonly Transform root, walker, previousParent;
        readonly Vector3 previousPosition;
        readonly Quaternion previousRotation;
        readonly Camera camera;
        readonly float previousFar, previousFov;
        readonly CharacterController body;
        readonly HallArt art;
        readonly AudioSource sound;
        readonly AudioClip chime;
        float feedbackTime, exposure;
        string feedback = "";
        bool suspended;
        int sequence;
        internal Drill Stage { get; private set; }
        internal int Hits { get; private set; }
        internal int Attempts { get; private set; }
        internal int Target { get; private set; } = -1;
        internal int Integrity { get; private set; }
        internal float Seconds { get; private set; }
        internal Vector3 Position => walker.localPosition;
        internal float Yaw => walker.eulerAngles.y;
        internal bool Suspended => suspended;
        internal bool InHazard => Mathf.Abs(Position.x-9.5f)<4.5f && Mathf.Abs(Position.z-9)<1.6f && Position.y<.55f;
        bool Carrying => Stage==Drill.Survey || Stage==Drill.Return;
        bool Near(Vector3 place) => (Position-place).sqrMagnitude<2.5f*2.5f;
        bool AtDesk => Near(Desk);
        bool AtRange => Position.x < -1 && Position.z >= 0 && Position.z < 6.5f;

        internal PracticeHall(FieldTrial field, Records records, int slot)
        {
            owner=field;
            var view=field.explorer.View;
            best=records;
            camera=view;
            previousParent=view.transform.parent;
            previousPosition=view.transform.localPosition;
            previousRotation=view.transform.localRotation;
            previousFar=view.farClipPlane;
            previousFov=view.fieldOfView;
            root=new GameObject("Polaris training hall").transform;
            root.position=Origin;
            art=new HallArt(root);
            walker=new GameObject("Practice visitor").transform;
            walker.SetParent(root,false);
            body=walker.gameObject.AddComponent<CharacterController>();
            body.height=1.8f; body.radius=.3f; body.center=Vector3.up*.9f;
            body.stepOffset=.34f; body.minMoveDistance=0;
            view.transform.SetParent(walker,false);
            view.transform.localPosition=Vector3.up*1.6f;
            view.farClipPlane=60; view.fieldOfView=67;
            CreateKit();
            Place(Spawn(slot));
            sound=walker.gameObject.AddComponent<AudioSource>();
            chime=AudioClip.Create("Training console",3600,1,24000,false);
            var wave=new float[chime.samples];
            for(int i=0;i<wave.Length;i++)
                wave[i]=.16f*Mathf.Sin(i*.14f)*Mathf.Min(1,i/80f)*Mathf.Pow(1-i/(float)wave.Length,2);
            chime.SetData(wave,0);
        }

        static Vector3 Spawn(int slot) => new((slot==0?0:slot==1?-1:slot==2?1:2)*.95f,.05f,-5.04f);

        internal void AssignSlot(int slot)
        {
            Restock();
            if ((Position-Spawn(0)).sqrMagnitude<.2f) Place(Spawn(slot),Yaw);
        }

        internal void Place(Vector3 p, float yaw=0)
        {
            Motor.ResetMovement();
            body.enabled=false;
            walker.localPosition=p;
            walker.localRotation=Quaternion.Euler(0,yaw,0);
            camera.transform.localRotation=Quaternion.identity;
            body.enabled=true;
        }

        internal void Suspend()
        {
            suspended=true;
            if(Spells.Open) Spells.Cancel();
            RefreshHands();
        }

        internal void Resume()
        {
            suspended=false;
            if(PlanChanged()) Restock();
            RefreshHands();
        }

        // Open the departure panel in place, including during a drill.
        internal bool InputFrame(Keyboard keys, Mouse mouse, float dt)
        {
            if(Spells.Open)
            {
                if(GameOptions.Press(GameAction.Map,keys,mouse,pointerMenu:true) || keys.lKey.wasPressedThisFrame) return true;
                ReadWheel(keys,mouse,dt);
                return false;
            }
            if(GameOptions.Press(GameAction.Map,keys,mouse) || keys.escapeKey.wasPressedThisFrame || keys.lKey.wasPressedThisFrame ||
               keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame) return true;
            if(suspended)
            {
                if(mouse!=null && mouse.leftButton.wasPressedThisFrame) Resume();
                return false;
            }
            Motor.ReadMovement(keys,mouse);
            if(Position.y < -2) Place(new Vector3(0,.1f,-3));
            Advance(dt);
            if(GameOptions.Press(GameAction.ResetDrill,keys,mouse)) Reset();
            if(GameOptions.Press(GameAction.Interact,keys,mouse)) return Interact();
            ReadKit(keys,mouse,dt);
            return false;
        }

        internal void Move(Vector3 direction,bool sprint,bool jump,float dt)
        {
            Motor.Move(new Vector2(direction.x,direction.z),Vector2.zero,sprint,dt,jump);
            if(Position.y < -2) Place(new Vector3(0,.1f,-3));
        }

        string Bearing(Vector3 point)
        {
            var delta=walker.InverseTransformDirection(point-Position);
            float angle=Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg;
            string direction=Mathf.Abs(angle)<22 ? "ahead" : Mathf.Abs(angle)>145 ? "behind" :
                angle<0 ? "left" : "right";
            return $"{delta.magnitude:0} m {direction}";
        }

        void Notify(string message,float pitchValue)
        {
            feedback=message; feedbackTime=1.1f;
            sound.pitch=pitchValue; sound.PlayOneShot(chime,GameOptions.EffectsGain);
        }

        internal void Reset()
        {
            Stage=Drill.Idle; Target=-1;
            Hits=Attempts=Integrity=0;
            Seconds=feedbackTime=exposure=0;
            art.Show(-1,false,false);
        }

        internal bool Interact()
        {
            if(AtDesk) return true;
            if(Near(Range) && !Carrying)
            {
                Reset();
                Place(new Vector3(-8,.05f,3.1f));
                Stage=Drill.Gallery;
                NextBoard();
                Notify("Match the amber light",1);
            }
            else if(Near(Sample) && !Carrying && Stage!=Drill.Gallery)
            {
                Reset(); Stage=Drill.Survey; Integrity=100;
                Notify("Practice sample collected",1.1f);
            }
            else if(Stage==Drill.Survey && Near(Scanner) && Position.y>.7f)
            {
                Stage=Drill.Return;
                Notify("Survey logged",1.35f);
            }
            else if(Stage==Drill.Return && Near(Shuttle))
            {
                Stage=Drill.RecoveryResult;
                if(best.time==0 || Integrity>best.integrity || (Integrity==best.integrity && Seconds<best.time))
                {
                    best.integrity=Integrity; best.time=Seconds;
                }
                Notify("Recovery complete",1.65f);
            }
            art.Show(Target,Carrying,Stage==Drill.Return);
            return false;
        }

        void NextBoard()
        {
            // Keep the sequence local so practice never changes expedition randomness.
            sequence=(sequence*41+17)%997;
            Target=Target<0 ? sequence%Boards.Length : (Target+1+sequence%(Boards.Length-1))%Boards.Length;
            art.Show(Target,false,false);
        }

        void RecordImpact(Vector3 end)
        {
            Signal(FieldTrial.Gesture.Pulse);
            if(Stage!=Drill.Gallery || !AtRange) return;
            Attempts++;
            Vector3 delta=end-Origin-Boards[Target];
            bool match=Mathf.Abs(delta.z)<.16f && delta.x*delta.x+delta.y*delta.y<=.81f*.81f;
            art.Trace(camera.transform.TransformPoint(.23f,-.19f,.48f),end,match);
            if(match)
            {
                Hits++; NextBoard();
                Notify("Hit   +1",1.25f);
            }
            else Notify("Miss",.6f);
        }

        internal void Advance(float dt)
        {
            Spells.Advance(dt);
            Pack.HealthTonics.Advance(dt);
            Pack.ManaTonics.Advance(dt);
            feedbackTime-=dt;
            art.Tick(dt,camera.transform);
            if(Stage==Drill.Gallery)
            {
                Seconds+=dt;
                if(Seconds>=30 || !AtRange)
                {
                    Seconds=Mathf.Min(30,Seconds);
                    best.hits=Mathf.Max(best.hits,Hits);
                    Stage=Drill.RangeResult; Target=-1;
                    art.Show(-1,false,false);
                    Notify("Round complete",1.6f);
                }
            }
            else if(Carrying)
            {
                Seconds+=dt;
                if(!InHazard) { exposure=0; return; }
                exposure-=dt;
                while(exposure<=0)
                {
                    exposure+=1;
                    Integrity=Mathf.Max(0,Integrity-20);
                    if(Trial.Health>1) Trial.ApplyDamage(Mathf.Min(20,Mathf.FloorToInt(Trial.Health-1)));
                    Notify("Exposure   /   Sample integrity "+Integrity+"%",.62f);
                }
            }
        }

        internal string Status => Stage switch
        {
            Drill.Gallery => $"01   /   RANGE      {Mathf.CeilToInt(30-Seconds)} s      {Hits} / {Attempts} hits",
            Drill.Survey or Drill.Return => $"02   /   RECOVERY      {Seconds:0.0} s      Sample   {Integrity}%",
            Drill.RangeResult => $"RANGE RESULT      {Hits} / {Attempts} hits      {(Attempts==0?0:100*Hits/Attempts)}% accuracy      Best   {best.hits}",
            Drill.RecoveryResult => $"RECOVERED      {Integrity}%   /   {Seconds:0.0} s      Best   {best.integrity}%   /   {best.time:0.0} s",
            _ => "CAMP POLARIS    /    EXPEDITION LOBBY"
        };
        internal string Prompt
        {
            get
            {
                if(suspended) return "Click to resume";
                if(AtDesk) return "[E]   Set up expedition and deploy";
                if(Stage==Drill.Gallery) return "[LMB] Fire at the lit disc     /     [E] at console to restart     /     [Backspace] Reset";
                if(Stage==Drill.Survey)
                    return Near(Scanner) && Position.y>.7f ? "[E]   Log survey" :
                        $"B   Survey platform   /   {Bearing(Scanner)}     •     Avoid amber flooring     [Backspace] Reset";
                if(Stage==Drill.Return) return Near(Shuttle) ? "[E]   Extract practice sample" :
                    $"C   Green transport   /   {Bearing(Shuttle)}     [Backspace] Reset";
                if(Near(Range)) return "[E]   Start light range   /   30 seconds";
                if(Near(Sample)) return "[E]   Collect a practice sample and begin recovery";
                return $"01   Light range   /   {Bearing(Range)}    •    02   Mock expedition   /   {Bearing(Sample)}    •    [E] Interact";
            }
        }
        internal string Feedback => feedbackTime>0 ? feedback : "";
        internal string RecordsText => $"Best range   {best.hits}     /     Best recovery   "+
            (best.time>0 ? $"{best.integrity}% in {best.time:0.0} s" : "—");

        public void Dispose()
        {
            if(Motor) Motor.ResetCameraMotion();
            if(Gear)
            {
                Gear.gameObject.SetActive(false);
                Object.Destroy(Gear.gameObject);
            }
            if(camera)
            {
                camera.transform.SetParent(previousParent,false);
                camera.transform.SetLocalPositionAndRotation(previousPosition,previousRotation);
                camera.farClipPlane=previousFar; camera.fieldOfView=previousFov;
            }
            if(root) root.gameObject.SetActive(false);
            art.Dispose();
            Object.Destroy(chime);
            if(root) Object.Destroy(root.gameObject);
        }
    }
}
