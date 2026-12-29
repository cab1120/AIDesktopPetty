// DAPS D/P15. Unity 2021.3. Run once after the primary animation.
// Only the 15 secondary bones in Names are ever written. Units below are metres and radians.
using System;
using UnityEngine;

namespace Daps15
{
    [DisallowMultipleComponent, DefaultExecutionOrder(1600)]
    public sealed class D14Motion : MonoBehaviour
    {
        [Header("Live motion")]
        public bool autoSimulate = true;
        [Range(0,1)] public float master = 1;
        [Range(0,1)] public float pony = 1, tail = 1, locks = 1, ears = 1, skirt = 1, moon = 1;
        [Header("Spring response")]
        [Range(.5f,1.5f)] public float speed = 1;
        [Range(.6f,1.5f)] public float damping = 1;
        [Range(0,2)] public float inertia = 1;
        [Range(0,10)] public float earLimit = 7;
        [Header("Thigh support and avoidance")]
        [Range(0,1)] public float thighFollow = .71f;
        [Range(0,.31f)] public float skirtDrop = .302f;
        [Range(.6f,1.3f)] public float clearance = 1;
        public bool collisions = true;

        static readonly string[] Names = {
            "Pony1","Pony2","Pony3","Pony4","Tail1","Tail2","Tail3","Tail4",
            "Lock.L","Lock.R","Ear.L","Ear.R","Skirt.L","Skirt.R","Moon"
        };
        // Frequency (rad/s), damping ratio, angular travel (degrees), acceleration gain.
        static readonly Vector4[] Spring = {
            new Vector4(23,.86f,0,.26f), new Vector4(19,.76f,6,.36f),
            new Vector4(16,.70f,8,.38f), new Vector4(13,.67f,10,.37f),
            new Vector4(22,.78f,5,.38f), new Vector4(18,.72f,7,.34f),
            new Vector4(16,.69f,9,.28f), new Vector4(14,.66f,10,.25f),
            new Vector4(29,.83f,2,.25f), new Vector4(29,.83f,2,.25f),
            new Vector4(19,.57f,7,1.24f), new Vector4(19,.57f,7,1.24f),
            new Vector4(23,.81f,15,.66f), new Vector4(23,.81f,15,.66f),
            new Vector4(23,.58f,32,.52f)
        };
        const int Count = 15;
        [SerializeField,HideInInspector] Transform[] bones;
        [SerializeField,HideInInspector] Transform hips, chest, neck, head, thighL, thighR, kneeL, kneeR, footL, footR;
        [SerializeField,HideInInspector] Quaternion[] bind;
        [SerializeField,HideInInspector] Transform armL,armR,elbowL,elbowR,handL,handR;
        [SerializeField,HideInInspector] Vector3[] localTip;
        [SerializeField,HideInInspector] Quaternion legL, legR, shinR;
        [SerializeField,HideInInspector] Vector3 headBack, headHinge, chestBack, chestPitch, hipsPitch, hipsHinge;
        struct Track
        {
            internal Vector3 offset, velocity, lastPos, lastSpeed, force, axis;
            internal float extraDegrees;
        }
        readonly Track[] state = new Track[Count];
        bool sampled;
        float previousDt;
        Vector3 previousHips;
        public int LastContacts { get; private set; }
        public int BindingCount {
            get {
                int n = 0;
                if (bones != null) for (int i=0; i<bones.Length; i++) if (bones[i]) n++;
                return n;
            }
        }
        public bool Ready => bones != null && bones.Length == Count && BindingCount == Count &&
            localTip != null && localTip.Length == Count && bind != null && bind.Length == Count &&
            hips && chest && head && neck && thighL && thighR && kneeL && kneeR && footL && footR &&
            armL && armR && elbowL && elbowR && handL && handR;

        public float GetOffsetDegrees(string boneName) {
            int i = Array.IndexOf(Names,boneName);
            return i >= 0 ? state[i].extraDegrees : 0;
        }

        static Transform Find(Transform[] list, string name)
        {
            foreach (Transform t in list) if (t.name == name) return t;
            // Some FBX importers normalise punctuation.
            string safe = name.Replace('.','_');
            foreach (Transform t in list) if (t.name == safe) return t;
            return null;
        }
        void OnEnable() { if (Ready) ResetMotion(); else Rebind(); }
        void OnDisable() { ResetMotion(); }
        void LateUpdate() { if (autoSimulate && Time.deltaTime > 0) Step(Time.deltaTime); }

        // Capture in the imported bind pose before starting the Animator. Prefabs store these references.
        [ContextMenu("Capture secondary bind pose")]
        public void Rebind()
        {
            ResetMotion();fingerReady=false;
            Transform[] all = GetComponentsInChildren<Transform>(true);
            hips = Find(all,"J_Bip_C_Hips"); chest = Find(all,"J_Bip_C_UpperChest");
            neck = Find(all,"J_Bip_C_Neck"); head = Find(all,"J_Bip_C_Head");
            thighL = Find(all,"J_Bip_L_UpperLeg"); thighR = Find(all,"J_Bip_R_UpperLeg");
            kneeL = Find(all,"J_Bip_L_LowerLeg"); kneeR = Find(all,"J_Bip_R_LowerLeg");
            footL = Find(all,"J_Bip_L_Foot"); footR = Find(all,"J_Bip_R_Foot");
            armL = Find(all,"J_Bip_L_UpperArm"); armR = Find(all,"J_Bip_R_UpperArm");
            elbowL = Find(all,"J_Bip_L_LowerArm"); elbowR = Find(all,"J_Bip_R_LowerArm");
            handL = Find(all,"J_Bip_L_Hand"); handR = Find(all,"J_Bip_R_Hand");
            bones = new Transform[Count]; bind = new Quaternion[Count]; localTip = new Vector3[Count];
            for (int i=0;i<Count;i++) {
                bones[i]=Find(all,Names[i]);
                if (bones[i]) bind[i] = bones[i].localRotation;
            }
            if (!Ready) return;
            Vector3 left = (bones[10].position-bones[11].position).normalized;
            Vector3 up = Vector3.ProjectOnPlane(head.position-hips.position,left).normalized;
            if (Vector3.Dot(up, transform.up) > .98f) up=transform.up;
            Vector3 back = Vector3.Cross(left,up).normalized;
            if (Vector3.Dot(back,bones[1].position-head.position)<0) back=-back;
            // Axial vectors from geometric landmarks survive handedness and FBX bone-roll conversion.
            Vector3 pitch = Vector3.Cross(-up,back).normalized; // down -> back
            Vector3 hinge = Vector3.Cross(up,left).normalized;  // down -> anatomical right
            headBack = Quaternion.Inverse(head.rotation)*back;
            headHinge = Quaternion.Inverse(head.rotation)*hinge;
            chestBack = Quaternion.Inverse(chest.rotation)*back;
            chestPitch = Quaternion.Inverse(chest.rotation)*pitch;
            hipsPitch = Quaternion.Inverse(hips.rotation)*pitch;
            hipsHinge = Quaternion.Inverse(hips.rotation)*hinge;
            legL = Quaternion.Inverse(hips.rotation)*thighL.rotation;
            legR = Quaternion.Inverse(hips.rotation)*thighR.rotation;
            shinR = Quaternion.Inverse(thighR.rotation)*kneeR.rotation;
            // Terminal lengths from the P11 bind cage. Intermediate joints use their actual child.
            float scale = Scale();
            for (int i=0;i<Count;i++) {
                float sign = i%2==0 ? 1f : -1f;
                Vector3 tip;
                if (i==4) tip=-left*.104f+back*.110f-up*.086f;
                else if (i<8 && i%4!=3) tip=(bones[i+1].position-bones[i].position)/scale;
                else if (i==3) tip=-up*.195f;
                else if (i==7) tip=left*.056f - back*.032f - up*.164f;
                else if (i<10) tip=left*(sign*.011f)-back*.074f-up*.222f;
                else if (i<12) tip=left*(sign*.049f)+back*.018f+up*.124f;
                else if (i<14) tip=-up*.233f;
                else tip=left*.00086f-back*.00028f-up*.01256f;
                localTip[i] = Quaternion.Inverse(bones[i].rotation)*tip;
            }
        }

        public void ResetMotion()
        {
            if (bones != null && bind != null)
                for (int i=0; i<Math.Min(bones.Length,bind.Length);i++)
                    if (bones[i]) bones[i].localRotation=bind[i];
            Array.Clear(state,0,state.Length);
            Array.Clear(chain,0,chain.Length);
            sampled=false; previousDt=0; ClearContacts();
        }
        float Scale() => Mathf.Max(1e-4f,Vector3.Distance(bones[10].position,bones[11].position)/.202f);
        float Weight(int i) => Mathf.Clamp01(master) * Mathf.Clamp01(
            i<4 ? pony : i<8 ? tail : i<10 ? locks : i<12 ? ears : i<14 ? skirt : moon);
        static float Ease(float x) { x=Mathf.Clamp01(x); return x*x*(3-2*x); }
        static float Twist(Quaternion q,Vector3 axis)
        {
            float d = q.x*axis.x+q.y*axis.y+q.z*axis.z;
            return Mathf.DeltaAngle(0, 2*Mathf.Rad2Deg*Mathf.Atan2(d,q.w))*Mathf.Deg2Rad;
        }
        static Quaternion Rad(float angle,Vector3 axis) => Quaternion.AngleAxis(angle*Mathf.Rad2Deg,axis);
        static Quaternion Swing(Vector3 radians) {
            float m=radians.magnitude;
            return m>1e-7f ? Rad(m,radians/m) : Quaternion.identity;
        }
        // Extra clearance includes the garment or hair envelope, not only the limb.
        // These are rotating bone proxies, not a triangle-level cloth solver.
        const int Torso=0, Collar=1, Upper=2, Forearm=3, Thigh=4, Shin=5, Palm=6, Finger=7;
        struct Capsule {
            public Vector3 a,span;
            public float invLen2;
            public int kind;
        }
        readonly Capsule[] volumes=new Capsule[18];
        // Cache finger transforms once. Do not depend on Mesh.isReadable or an active Animator.
        readonly Transform[] finger=new Transform[10];
        bool fingerReady;
        Vector3 chestFront,chestRight,chestUp,collarOrigin;
        float units,dropL,dropR;
        void BindHands() {
            for(int j=0;j<2;j++) {
                var all=(j==0?handL:handR).GetComponentsInChildren<Transform>(true);
                string prefix=j==0?"J_Bip_L_":"J_Bip_R_";
                finger[5*j]=Find(all,prefix+"Middle1");
                finger[5*j+1]=Find(all,prefix+"Middle3");
                finger[5*j+2]=Find(all,prefix+"Index1");
                finger[5*j+3]=Find(all,prefix+"Index3");
                finger[5*j+4]=Find(all,prefix+"Thumb3");
            }
            fingerReady=true;
        }
        void HandVolumes(int j,Transform hand,Transform elbow) {
            int f=5*j, k=10+4*j;
            Vector3 a=hand.position;
            Vector3 b=finger[f]?finger[f].position:a+(a-elbow.position).normalized*(units*.083f);
            Vector3 c=finger[f+1]?finger[f+1].position:b+(b-a)*.65f;
            Vector3 d=finger[f+2]?finger[f+2].position:b;
            Vector3 e=finger[f+3]?finger[f+3].position:c;
            Vector3 g=finger[f+4]?finger[f+4].position:b;
            Segment(k,Palm,a,b);
            Segment(k+1,Finger,b,c+(c-b)*.19f);
            Segment(k+2,Finger,d,e+(e-d)*.19f);
            Segment(k+3,Finger,a,g);
        }
        public int LastPony4Contacts {get;private set;}
        public int LastArmContacts {get;private set;}
        public int LastThighContacts {get;private set;}
        public int LastProbes {get;private set;}
        public float LastDepthBeforeMM {get;private set;}
        public float LastDepthAfterMM {get;private set;}
        // Slot 0 pony, 1 tail, 2 side locks. Keep the actual collider and the
        // bone at the peak separately before/after; the two peaks may differ.
        public struct ProxyPeak {
            public string bone,collider;
            public float mm;
        }
        static readonly string[] ColliderLabels={
            "Torso","Collar","UpperArm.L","UpperArm.R","Forearm.L","Forearm.R",
            "Thigh.L","Thigh.R","Shin.L","Shin.R",
            "Palm.L","Middle.L","Index.L","Thumb.L","Palm.R","Middle.R","Index.R","Thumb.R","SailorFold"
        };
        readonly ProxyPeak[] peaks=new ProxyPeak[6];
        public ProxyPeak Peak(int group,bool after) => peaks[group*2+(after?1:0)];
        void Record(int i,float mm,int obstacle,bool after) {
            if(obstacle<0 || mm<=0)return;
            int group=i<4?0:i<8?1:2;
            ref ProxyPeak p=ref peaks[group*2+(after?1:0)];
            if(mm<=p.mm)return;
            p.mm=mm;p.bone=Names[i];p.collider=ColliderLabels[obstacle];
        }
        void ClearContacts() {
            Array.Clear(peaks,0,peaks.Length);
            LastContacts=LastPony4Contacts=LastArmContacts=LastThighContacts=LastProbes=0;
            LastDepthBeforeMM=LastDepthAfterMM=0;
        }
        void CapsuleAt(int index, int kind, Transform a, Transform b) {
            Segment(index,kind,a.position,b.position);
        }
        void Segment(int index,int kind,Vector3 a,Vector3 b) {
            ref Capsule c=ref volumes[index];
            c.kind=kind; c.a=a; c.span=b-a;
            c.invLen2=1f/Mathf.Max(1e-10f,c.span.sqrMagnitude);
        }
        void ReadVolumes() {
            CapsuleAt(0,Torso,hips,neck); CapsuleAt(1,Collar,chest,neck);
            CapsuleAt(2,Upper,armL,elbowL); CapsuleAt(3,Upper,armR,elbowR);
            CapsuleAt(4,Forearm,elbowL,handL); CapsuleAt(5,Forearm,elbowR,handR);
            CapsuleAt(6,Thigh,thighL,kneeL); CapsuleAt(7,Thigh,thighR,kneeR);
            CapsuleAt(8,Shin,kneeL,footL); CapsuleAt(9,Shin,kneeR,footR);
            if(!fingerReady) BindHands();
            units=Scale(); collarOrigin=chest.position;
            chestFront=-(chest.rotation*chestBack);
            chestRight=(armR.position-armL.position).normalized;
            chestUp=Vector3.Cross(chestFront,chestRight).normalized;
            dropL=Ease((Vector3.Dot((armL.position-elbowL.position).normalized,transform.up)-.16f)/.58f);
            dropR=Ease((Vector3.Dot((armR.position-elbowR.position).normalized,transform.up)-.16f)/.58f);
            HandVolumes(0,handL,elbowL); HandVolumes(1,handR,elbowR);
        }
        static float Radius(int i,int kind) {
            switch (kind) {
                case Torso: return i<=2?.190f:i==3?.175f:0;
                case Collar: return i>=8?.153f:0;
                case Palm: return i>=8?.061f:0;
                case Finger: return i>=8?.041f:0;
                case Upper: return i<=3?.125f:i>=8?.085f:0;
                case Forearm: return i<=3?.110f:i>=8?.078f:.100f;
                case Thigh: return i==3?.155f:i>=5 && i<8?.160f:0;
                case Shin: return i>=5 && i<8?(i==5?.165f:.150f):0;
                default: return 0;
            }
        }
        // Project the deepest contact, then re-evaluate against every nearby capsule.
        // A midpoint test prevents a narrow forearm from passing between pony tips.
        float Depth(int i,Vector3 root,Vector3 axis,float margin,bool count,
            out int hit,out Vector3 point,out Vector3 normal) {
            float deepest=0;
            hit=-1; point=normal=Vector3.zero;
            for(int k=0;k<volumes.Length;k++) {
                ref Capsule c=ref volumes[k];
                float radius=Radius(i,c.kind)*margin;
                if (radius<=0) continue;
                int samples=i>=8?(c.kind==Collar?1:c.kind==Upper?3:5):i<=3 || (i<8 && c.kind==Thigh)?2:1;
                for(int p=0;p<samples;p++) {
                    if(count) LastProbes++;
                    Vector3 r=axis*(i>=8?(p==0?1f:p==1?.77f:p==2?.55f:p==3?.40f:.89f):p==0?1f:.55f);
                    Vector3 fromA=root+r-c.a;
                    Vector3 d=fromA-c.span*Mathf.Clamp01(Vector3.Dot(fromA,c.span)*c.invLen2);
                    if (d.sqrMagnitude>=radius*radius) continue;
                    float dist=d.magnitude;
                    float depth=radius-dist;
                    if (depth<=deepest) continue;
                    deepest=depth; hit=k;
                    Vector3 n=dist>1e-7f?d/dist:chest.rotation*chestBack;
                    point=root+r; normal=n;
                }
            }
            if(i>=8) {
                // A folded shoulder flap is a sloping front surface. Its width
                // tapers toward the sleeve, so a lock may slide around the corner.
                float drop=i==8?dropL:dropR;
                for(int j=0;j<3;j++) {
                    if(count)LastProbes++;
                    Vector3 v=root+axis*(1f-.2f*j),u=(v-collarOrigin)/units;
                    float lateral=Mathf.Abs(Vector3.Dot(u,chestRight));
                    float height=Vector3.Dot(u,chestUp);
                    float extent=1f-Ease((lateral-.115f)/.077f);
                    float active=extent*(1f-Ease((height-.13f)/.058f))*Ease((height+.1f)/.092f);
                    float front=.116f+drop*(i==8?.016f:.036f)-.46f*Mathf.Max(0f,height-.012f);
                    float d=active*front*units-Vector3.Dot(v-collarOrigin,chestFront);
                    if(active>.001f && d>deepest) {
                        deepest=d;hit=18;point=v;normal=chestFront;
                    }
                }
            }
            return deepest;
        }
        // Share a deep contact over all movable ancestors of its probe. Only the
        // endpoint Jacobian is needed: d(normal distance)/d(angle) = lever x normal.
        // The persisted correction is separate from the spring (no velocity feedback).
        struct Link {
            public Vector3 origin,axis,pivot,gradient;
            public Vector3 previous,trial,best;
        }
        readonly Link[] chain=new Link[10];
        void Observe(int i,float depth,float scale,int obstacle) {
            Record(i,depth*1000f/scale,obstacle,false);
            LastDepthBeforeMM=Mathf.Max(LastDepthBeforeMM,depth*1000f/scale);
            if(depth<=.0001f*scale) return;
            int kind=obstacle==18?Collar:volumes[obstacle].kind;
            LastContacts++;
            if(i==3) LastPony4Contacts++;
            if(kind==Upper || kind==Forearm || kind==Palm || kind==Finger) LastArmContacts++;
            if(kind==Thigh) LastThighContacts++;
        }
        float Query(int first,int last,float margin,float scale,bool record,
            out int contact,out Vector3 point,out Vector3 normal) {
            float peak=0; contact=-1; point=normal=Vector3.zero;
            Quaternion total=Quaternion.identity;
            for(int j=first;j<=last;j++) {
                ref Link b=ref chain[j];
                b.pivot=j==first?b.origin:chain[j-1].pivot+total*(b.origin-chain[j-1].origin);
                total=Swing(b.trial)*total;
                // Tail1 is a lever, not a free endpoint. Keep all existing probes.
                if(j==4)continue;
                float d=Depth(j,b.pivot,total*b.axis,margin,record,out var obstacle,out var p,out var n);
                if(record) Observe(j,d,scale,obstacle);
                if(d>peak){peak=d;contact=j;point=p;normal=n;}
            }
            return peak;
        }
        // Anticipate a rising hand before the lower lock is trapped on its inner side.
        // This is based on the pose alone (also valid for arbitrary Humanoid motion).
        float HandNear(int i,Vector3 root,Vector3 axis) {
            float min=.24f*units;
            int k=i==8?10:14;
            for(int n=10;n<18;n++) {
                ref Capsule c=ref volumes[n];
                for(int s=0;s<4;s++) {
                    Vector3 v=root+axis*(.36f+.21f*s)-c.a;
                    float d=(v-c.span*Mathf.Clamp01(Vector3.Dot(v,c.span)*c.invLen2)).magnitude;
                    min=Mathf.Min(min,d+((n<k||n>=k+4)?.038f*units:0));
                }
            }
            return Ease((.183f-min/units)/.116f);
        }
        void ProjectChain(int first,int last,float scale,float margin,float dt,bool warm) {
            float strength=Weight(first);
            if(!collisions || strength<=0) {
                for(int j=first;j<=last;j++) chain[j].previous=Vector3.zero;
                return;
            }
            bool tailGroup=first==4;
            float decay=1-Mathf.Exp(-15f*dt);
            float travel=(warm?Mathf.Min(22f,350f*dt):22f)*Mathf.Deg2Rad;
            for(int j=first;j<=last;j++) {
                ref Link b=ref chain[j];
                b.origin=bones[j].position;
                b.axis=bones[j].rotation*localTip[j]*scale;
                b.trial=b.best=Vector3.zero;
            }
            float raw=Query(first,last,margin,scale,true,out _,out _,out _);
            // A long lock is a single 234 mm lever. Six degrees can displace its
            // endpoint by at most 24.5 mm. Extend travel only under deep compression
            // and return toward rest without adding energy to the spring.
            float angleLimit=tailGroup?13f:17f;
            float near=0;
            Vector3 outboard=first==8?-chestRight:chestRight;
            if(first>=8) {
                near=HandNear(first,chain[first].origin,chain[first].axis);
                angleLimit=Mathf.Min(42f,Mathf.Max(6f+raw/scale*380f,8f+34f*near));
                travel=Mathf.Deg2Rad*(warm?Mathf.Min(32f,410f*dt):42f);
            }
            float limit=angleLimit*Mathf.Deg2Rad*strength;
            float best=raw;
            bool active=raw>0;
            for(int j=first;j<=last;j++) {
                ref Link b=ref chain[j];
                b.previous=Vector3.ClampMagnitude(b.previous,limit);
                b.trial=Vector3.MoveTowards(b.previous,Vector3.zero,Mathf.Min(180f*dt*Mathf.Deg2Rad,b.previous.magnitude*decay));
                if(first>=8 && near>.001f) {
                    Vector3 lead=Vector3.Cross(b.axis,outboard-chestFront*.17f).normalized*(near*28f*Mathf.Deg2Rad*strength);
                    b.trial=Vector3.MoveTowards(b.previous,lead,travel*.65f);
                }
                if(b.trial.sqrMagnitude<1e-10f)b.trial=Vector3.zero;
                active|=b.trial.sqrMagnitude>0;
            }
            Vector3 right=hips.rotation*hipsPitch;
            // The authored tail exits on the character's right. Use only a mild bias
            // near the shin axis, where a shortest-path normal may flip sides.
            if(tailGroup && Vector3.Dot(right,chain[last].origin-chain[first].origin)<0)right=-right;
            int maxSteps=first>=8?15:8;
            for(int pass=0;active && pass<=maxSteps;pass++) {
                float depth=Query(first,last,margin,scale,false,out var hit,out var point,out var normal);
                if(depth<=best) {
                    best=depth;
                    for(int j=first;j<=last;j++)chain[j].best=chain[j].trial;
                }
                if(depth<=.0001f*scale || pass==maxSteps)break;
                if(first>=8 && near>.001f)
                    normal=(normal+outboard*(near*.42f)).normalized;
                if(tailGroup && depth>.085f*scale)
                    normal=(normal+right*.32f+(chest.rotation*chestBack)*.12f).normalized;
                float sum=0;
                for(int j=first;j<=hit;j++) {
                    ref Link b=ref chain[j];
                    b.gradient=Vector3.Cross(point-b.pivot,normal);
                    float weight=j==first?.55f:1f;
                    sum+=weight*b.gradient.sqrMagnitude;
                    b.gradient*=weight;
                }
                float impulse=depth/Mathf.Max(.005f*scale*scale,sum);
                for(int j=first;j<=hit;j++) {
                    ref Link b=ref chain[j];
                    Vector3 step=Vector3.ClampMagnitude(b.gradient*impulse,6f*Mathf.Deg2Rad);
                    Vector3 allowed=Vector3.MoveTowards(b.previous,b.trial+step,travel);
                    b.trial=Vector3.ClampMagnitude(allowed,limit);
                }
            }
            if(!active){
                for(int j=first;j<=last;j++)chain[j].previous=Vector3.zero;
                return;
            }
            // Commit once in parent order. A failed projection never replaces the
            // unconstrained solution with a worse pose. Report actual final probes.
            for(int j=first;j<=last;j++) {
                ref Link b=ref chain[j];
                b.previous=b.best;
                if(b.best.sqrMagnitude>0) {
                    Transform t=bones[j]; t.rotation=Swing(b.best)*t.rotation;
                    state[j].extraDegrees=Quaternion.Angle(bind[j],t.localRotation);
                }
            }
            for(int j=first;j<=last;j++) {
                if(j==4)continue;
                Transform t=bones[j];
                float d=Depth(j,t.position,t.rotation*localTip[j]*scale,margin,false,out var obstacle,out _,out _);
                Record(j,d*1000f/scale,obstacle,true);
                LastDepthAfterMM=Mathf.Max(LastDepthAfterMM,d*1000f/scale);
            }
        }
        /// <summary>One sample after the Animator or manual FK. No update of the primary pose.</summary>
        public void Step(float dt)
        {
            if (!Ready || !(dt>0f) || float.IsInfinity(dt)) return;
            float scale=Scale();
            if (dt>.2f || (hips.position-previousHips).sqrMagnitude > .16f*scale*scale) ResetMotion();
            dt=Mathf.Clamp(dt,.001f,.1f);
            int steps=Mathf.CeilToInt(dt*120);
            float h=dt/steps;
            ClearContacts();
            Quaternion ip=Quaternion.Inverse(hips.rotation);
            Quaternion dl=ip*thighL.rotation*Quaternion.Inverse(legL);
            Quaternion dr=ip*thighR.rotation*Quaternion.Inverse(legR);
            Quaternion dk=ip*kneeR.rotation*Quaternion.Inverse(shinR)*Quaternion.Inverse(thighR.rotation)*hips.rotation;
            float flexL=Mathf.Max(0,-Twist(dl,hipsPitch)), flexR=Mathf.Max(0,-Twist(dr,hipsPitch));
            float load=Mathf.Min(flexL,flexR);
            float sweep=Ease((Twist(dk,hipsPitch)-1.75f*flexR-.32f)/.9f);
            Vector3 pitch=hips.rotation*hipsPitch, hinge=hips.rotation*hipsHinge;
            Vector3 face=head.rotation*headBack, back=chest.rotation*chestBack;
            float yaw=Mathf.Abs(Vector3.SignedAngle(back,Vector3.ProjectOnPlane(face,
                Vector3.Cross(back,chest.rotation*chestPitch)),Vector3.Cross(back,chest.rotation*chestPitch)))*Mathf.Deg2Rad;
            float fan=Ease((yaw-.19f)/.54f);

            // Always measure unperturbed endpoints. A simulated parent's oscillation must not
            // enter the finite difference again as an external acceleration on its child.
            for (int i=0;i<Count;i++) bones[i].localRotation=bind[i];
            // P13's copy rotation works in each bone's own rest coordinates.
            // Conjugating the thigh into pelvis space would reverse the lateral skirt swing.
            bones[12].localRotation=bind[12]*Quaternion.Slerp(Quaternion.identity,Quaternion.Inverse(legL)*ip*thighL.rotation,thighFollow);
            bones[13].localRotation=bind[13]*Quaternion.Slerp(Quaternion.identity,Quaternion.Inverse(legR)*ip*thighR.rotation,thighFollow);
            for (int i=0;i<Count;i++) {
                ref Track t=ref state[i];
                t.axis=bones[i].rotation*localTip[i];
                Vector3 target=bones[i].position+t.axis*scale;
                Vector3 v=sampled ? (target-t.lastPos)/dt : Vector3.zero;
                Vector3 a=sampled ? (v-t.lastSpeed)*(2/(dt+previousDt)/scale) : Vector3.zero;
                t.lastSpeed=v; t.lastPos=target;
                t.force=Vector3.Lerp(t.force,Vector3.ClampMagnitude(a,58),1-Mathf.Exp(-48f*dt));
            }
            bool warm=sampled;
            sampled=true; previousDt=dt; previousHips=hips.position;
            if(collisions) ReadVolumes();
            float margin=scale*Mathf.Clamp(clearance,.6f,1.3f);
            for (int i=0;i<Count;i++) {
                ref Track t=ref state[i];
                float blend=Weight(i);
                t.extraDegrees=0;
                if (i==0 || blend<=0) { t.velocity=t.offset=Vector3.zero; continue; }
                Vector4 p=Spring[i];
                float w=p.x*Mathf.Clamp(speed,.5f,1.5f);
                float drag=2*w*p.y*Mathf.Clamp(damping,.6f,1.5f);
                float cap=((i==10||i==11)?Mathf.Clamp(earLimit,0,10):p.z)*Mathf.Deg2Rad;
                Vector3 axis=t.axis;
                float len2=Mathf.Max(.013f*.013f,axis.sqrMagnitude);
                Vector3 force=-Vector3.Cross(axis,t.force)*(p.w*Mathf.Clamp(inertia,0,2)/len2);
                if (i==10 || i==11) {
                    force+=(head.rotation*headHinge)*((i==10?1:-1)*Mathf.Min(32f,t.force.magnitude*3.2f)*Mathf.Clamp(inertia,0,2));
                }
                if (i==12 || i==13) {
                    // Thigh-follow first, then let gravity settle the hem over both flexed thighs.
                    force=pitch*(Vector3.Dot(force,pitch)+w*w*Mathf.Min(.232f,Mathf.Clamp(skirtDrop,0,.31f)*load));
                }
                if (i==14) {
                    // Pendulum at the welded ring. Only the hinge component can move.
                    Vector3 displaced=Swing(t.offset)*axis-axis;
                    force=Vector3.Project(force+Vector3.Cross(displaced,Vector3.down*3.2f)/len2,hinge);
                    t.offset=Vector3.Project(t.offset,hinge); t.velocity=Vector3.Project(t.velocity,hinge);
                }
                for (int j=0;j<steps;j++) {
                    t.velocity+=(force-t.velocity*drag-t.offset*(w*w))*h;
                    t.offset+=t.velocity*h;
                    if (t.offset.sqrMagnitude>cap*cap) {
                        Vector3 n=t.offset.normalized;
                        t.offset=n*cap;
                        t.velocity-=n*Mathf.Max(0,Vector3.Dot(t.velocity,n));
                    }
                }
                Quaternion q=Swing(t.offset);
                if (i==12 || i==13) q=Rad(Mathf.Clamp(Vector3.Dot(t.offset,pitch),-.026f,.31f*load+.005f),pitch);
                Transform b=bones[i];
                if (collisions) {
                    // Pony1 stays rigid at the knot. Contact corrections start below it.
                    if (i==1) q=Rad(.202f*fan,chest.rotation*chestPitch)*q;
                    if (i==4) q=Rad(.093f*sweep,hinge)*q;
                }
                q=Quaternion.Slerp(Quaternion.identity,q,blend);
                t.extraDegrees=Quaternion.Angle(Quaternion.identity,q);
                b.rotation=q*b.rotation;
            }
            ProjectChain(1,3,scale,margin,dt,warm);
            ProjectChain(4,7,scale,margin,dt,warm);
            ProjectChain(8,8,scale,margin,dt,warm);
            ProjectChain(9,9,scale,margin,dt,warm);
        }
    }
}
