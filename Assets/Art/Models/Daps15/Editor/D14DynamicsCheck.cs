// Editor-only synthetic FK probe for DAPS D/P15. Keep this file inside Editor/.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace Daps15
{
    public static class D14DynamicsCheck
    {
        const int Hz = 60;
        const float Dt = 1f/Hz;
        static readonly string[] Aux = {
            "Pony1","Pony2","Pony3","Pony4","Tail1","Tail2","Tail3","Tail4",
            "Lock.L","Lock.R","Ear.L","Ear.R","Skirt.L","Skirt.R","Moon"
        };
        static readonly string[] Groups = {"Pony","Tail","Lock","Ear","Skirt","Moon"};
        static readonly int[] Group = {0,0,0,0,1,1,1,1,2,2,3,3,4,4,5};
        static string Num(float v) => v.ToString("0.######", CultureInfo.InvariantCulture);
        static void Require(bool ok,string why) { if (!ok) throw new InvalidOperationException(why); }
        static bool Finite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);
        static bool Valid(Transform t) => Finite(t.position.sqrMagnitude) && Finite(t.localScale.sqrMagnitude)
            && Mathf.Abs(Quaternion.Dot(t.localRotation,t.localRotation)-1f)<.002f;
        static float Gap(Quaternion a, Quaternion b)
        {
            Quaternion q=Quaternion.Inverse(a)*b;
            return 2*Mathf.Rad2Deg*Mathf.Atan2(new Vector3(q.x,q.y,q.z).magnitude,Mathf.Abs(q.w));
        }
        // Reused by both the synthetic FK tests and the production Animator pass.
        public sealed class ContactSummary
        {
            readonly D14Motion.ProxyPeak[] peak=new D14Motion.ProxyPeak[6];
            readonly int[] frame=new int[6];
            public void Record(D14Motion motion,int sample)
            {
                for(int j=0;j<6;j++) {
                    var p=motion.Peak(j/2,(j&1)!=0);
                    if(p.mm>peak[j].mm) { peak[j]=p;frame[j]=sample; }
                }
            }
            public override string ToString()
            {
                var b=new StringBuilder("Proxy peaks mm before/after (independent frames)");
                for(int j=0;j<6;j++) {
                    if((j&1)==0)b.Append(" | ").Append(Groups[j/2]).Append(" ");
                    else b.Append(" / ");
                    var p=peak[j];
                    if(p.mm<=0)b.Append("0");
                    else b.Append(Num(p.mm)).Append(" ").Append(p.bone).Append("~")
                        .Append(p.collider).Append(" f").Append(frame[j]);
                }
                return b.ToString();
            }
        }
        struct Local
        {
            public Vector3 pos,scale;
            public Quaternion rot;
            public Local(Transform t) { pos=t.localPosition; scale=t.localScale; rot=t.localRotation; }
            public void Restore(Transform t) { t.localPosition=pos; t.localRotation=rot; t.localScale=scale; }
        }

        public static string Verify(GameObject instance)
        {
            GameObject copy=null;
            StringBuilder result=new StringBuilder();
            try {
                Require(instance!=null,"no source instance");
                copy=UnityEngine.Object.Instantiate(instance,instance.transform.parent,false);
                copy.hideFlags=HideFlags.HideAndDontSave;
                foreach(var animator in copy.GetComponentsInChildren<Animator>(true)) animator.enabled=false;
                var m=copy.GetComponentInChildren<D14Motion>(true);
                var ex=copy.GetComponentInChildren<D14Expression>(true);
                Require(m!=null && ex!=null,"missing motion or expression component");
                m.autoSimulate=false;
                if (!m.Ready) m.Rebind();
                Require(m.Ready && m.BindingCount==15,"expected 15 dynamics transforms");
                m.ResetMotion(); ex.AutoApply=false; ex.Rebind(); ex.ResetControls();

                var byName=new Dictionary<string,Transform>();
                var primary=new List<Transform>{copy.transform};
                foreach(var t in copy.GetComponentsInChildren<Transform>(true)) {
                    byName[t.name]=t;
                    if (t!=copy.transform && (t.name=="Root" || t.name.StartsWith("J_",StringComparison.Ordinal))) primary.Add(t);
                }
                Transform Find(string key) {
                    Transform t;
                    Require(byName.TryGetValue(key,out t)||byName.TryGetValue(key.Replace('.','_'),out t),"bone "+key);
                    return t;
                }
                Transform J(string suffix) => Find("J_Bip_"+suffix);
                var aux=Array.ConvertAll(Aux,Find);
                foreach(var t in aux) Require(t.IsChildOf(copy.transform),"outside the clone");
                var start=primary.ConvertAll(t=>new Local(t)).ToArray();
                var before=new Local[primary.Count];
                var hips=J("C_Hips"); var chest=J("C_UpperChest"); var head=J("C_Head");
                var legs=new[]{J("L_UpperLeg"),J("R_UpperLeg")};
                var knees=new[]{J("L_LowerLeg"),J("R_LowerLeg")};
                var feet=new[]{J("L_Foot"),J("R_Foot")};
                var arms=new[]{J("L_UpperArm"),J("R_UpperArm")};
                var elbows=new[]{J("L_LowerArm"),J("R_LowerArm")};
                var left=(legs[0].position-legs[1].position).normalized;
                var up=copy.transform.up;
                var back=Vector3.Cross(left,up).normalized;
                if(Vector3.Dot(back,aux[1].position-head.position)<0) back=-back;
                var pitch=Vector3.Cross(-up,back).normalized;
                var roll=Vector3.Cross(left,-up).normalized;
                float scale=Vector3.Distance(aux[10].position,aux[11].position)/.202f;
                Require(scale>.0001f && up.sqrMagnitude>.9f && pitch.sqrMagnitude>.9f,"invalid bind axes");
                int samples=0;
                float maxPos=0,maxRot=0,maxScale=0,maxAnchor=0;
                float[] peak=new float[6];
                void PrimaryCheck()
                {
                    for(int j=0;j<primary.Count;j++) {
                        Transform t=primary[j]; Require(Valid(t),"invalid primary transform");
                        maxPos=Mathf.Max(maxPos,Vector3.Distance(before[j].pos,t.localPosition));
                        maxRot=Mathf.Max(maxRot,Gap(before[j].rot,t.localRotation));
                        maxScale=Mathf.Max(maxScale,Vector3.Distance(before[j].scale,t.localScale));
                    }
                }
                void Pose(int test,float x)
                {
                    for(int j=0;j<primary.Count;j++) start[j].Restore(primary[j]);
                    float bell=Mathf.Sin(Mathf.PI*x); bell*=bell;
                    void Bend(Transform b,float degrees,Vector3 axis) { b.rotation=Quaternion.AngleAxis(degrees,axis)*b.rotation; }
                    if(test==0) {
                        Bend(chest,24*bell,pitch);
                        Bend(head,18*bell,pitch);
                        Bend(head,66*Mathf.Sin(2*Mathf.PI*x)*bell,up);
                    }
                    if(test==1) {
                        hips.position-=(up*.17f+back*-.04f)*(scale*bell);
                        Bend(chest,12*bell,pitch);
                        for(int j=0;j<2;j++) {
                            Bend(legs[j],-45*bell,pitch);
                            Bend(knees[j],90*bell,pitch);
                            Bend(feet[j],-45*bell,pitch);
                        }
                    }
                    if(test==2) {
                        Bend(arms[0],70*bell,roll); Bend(arms[1],-70*bell,roll);
                        Bend(elbows[1],28*bell,-pitch);
                    }
                    if(test==3) Bend(knees[1],95*bell,pitch);
                    if(test==4) {
                        float wave=Mathf.Sin(4*Mathf.PI*x);
                        copy.transform.position+=scale*(-back*.76f*x+up*.027f*wave*wave);
                        for(int j=0;j<2;j++) {
                            float swing=j==0?wave:-wave;
                            Bend(legs[j],-24*swing,pitch);
                            Bend(knees[j],Mathf.Max(0f,swing)*30,pitch);
                            Bend(arms[j],18*swing,up);
                        }
                    }
                    if(test==5) Bend(hips,180*x,up);
                    if(test==6) {
                        Bend(chest,-14*bell,pitch);
                        Bend(head,-15*bell,pitch);
                    }
                    if(test==7) {
                        Bend(arms[0],-92*bell,up);
                        Bend(arms[0],-15*bell,pitch);
                        Bend(elbows[0],-10*bell,up);
                    }
                    if(test==8) {
                        hips.position-=up*(scale*.30f*bell);
                        Bend(chest,10*bell,pitch);
                        for(int j=0;j<2;j++) {
                            Bend(legs[j],-84*bell,pitch);
                            Bend(knees[j],86*bell,pitch);
                        }
                    }
                    if(test==9) {
                        Bend(legs[1],30*bell,pitch);
                        Bend(legs[1],18*bell,roll);
                        Bend(knees[1],25*bell,pitch);
                    }
                }
                result.AppendLine("Synthetic FK (60 Hz, manual Step, clone). Extra rotation peaks in degrees.");
                result.AppendLine("Probe | Pony | Tail | Lock | Ear | Skirt | Moon | bones pushed | first hit sample | Pony4 / arm / thigh contacts | proxies tested | worst proxy depth mm (before / after)");
                var tests=new[]{"Lean/look back","Squat","Arm sweep","Right knee","Walk cycle","180 turn/stop",
                    "Back extension","Behind shoulder sweep","Seated","Rear leg swing"};
                int ponyHits=0,armHits=0,thighHits=0;
                // A contact is an affected bone/sample. Arm and thigh identify the deepest initial obstacle.
                // Residuals are proxy depths on the primary character scale, not mesh intersections.
                float residual=0;
                for(int test=0;test<tests.Length;test++) {
                    var local=new float[6]; int pushes=0,first=-1,pony=0,arm=0,thigh=0,probes=0;
                    float raw=0,resolved=0;
                    var summary=new ContactSummary();
                    // Keep the existing log layout. Reject abrupt tail corrections even
                    // if the frame-by-frame penetration numbers happen to look good.
                    Quaternion[] prior=new Quaternion[8];
                    float tailStep=0;
                    int duration=test==5?48:120;
                    m.ResetMotion();
                    for(int f=-2; f<=duration+(test==5?2*Hz:0);f++) {
                        Pose(test,Mathf.Clamp01((float)f/duration));
                        for(int j=0;j<primary.Count;j++) before[j]=new Local(primary[j]);
                        ex.ApplyNow(); m.Step(Dt); samples++; PrimaryCheck();
                        summary.Record(m,f+2);
                        pushes+=m.LastContacts;
                        if (m.LastContacts>0 && first<0) first=f+2;
                        pony+=m.LastPony4Contacts; arm+=m.LastArmContacts; thigh+=m.LastThighContacts;
                        probes+=m.LastProbes;
                        Require(m.LastProbes>0 && Finite(m.LastDepthBeforeMM) && Finite(m.LastDepthAfterMM),
                            "invalid proxy query");
                        Require(m.LastDepthAfterMM<=m.LastDepthBeforeMM+.001f,"correction deepened proxy");
                        raw=Mathf.Max(raw,m.LastDepthBeforeMM); resolved=Mathf.Max(resolved,m.LastDepthAfterMM);
                        for(int j=0;j<aux.Length;j++) {
                            float value=m.GetOffsetDegrees(Aux[j]);
                            if(test==9 && j>=4 && j<=7) {
                                if(f>-2)tailStep=Mathf.Max(tailStep,Gap(prior[j],aux[j].localRotation));
                                prior[j]=aux[j].localRotation;
                            }
                            Require(Valid(aux[j]) && Finite(value),"invalid dynamic transform "+Aux[j]);
                            local[Group[j]]=Mathf.Max(local[Group[j]],value);
                            peak[Group[j]]=Mathf.Max(peak[Group[j]],value);
                        }
                        maxAnchor=Mathf.Max(maxAnchor,m.GetOffsetDegrees("Pony1"));
                    }
                    result.Append(tests[test]);
                    for(int g=0;g<6;g++) result.Append(" | ").Append(Num(local[g]));
                    result.Append(" | ").Append(pushes).Append(" | ").Append(first<0?"-":first.ToString())
                      .Append(" | ").Append(pony).Append('/').Append(arm).Append('/').Append(thigh)
                      .Append(" | ").Append(probes).Append(" | ").Append(Num(raw)).Append('/').AppendLine(Num(resolved));
                    if(raw>.01f)result.AppendLine(summary.ToString());
                    ponyHits+=pony; armHits+=arm; thighHits+=thigh;
                    if(test==9) {
                        Require(raw>50f && resolved<12f,"rear leg proxy residual or missing contact");
                        Require(tailStep<7f,"rear leg tail jump "+Num(tailStep)+" deg/sample");
                    }
                    if(test==5) {
                        // Compare the held endpoint against a cold start at the same 180-degree pose.
                        // This retains any static collision correction in the reference.
                        var final=Array.ConvertAll(aux,t=>t.localRotation);
                        m.ResetMotion(); m.Step(Dt); PrimaryCheck();
                        for(int j=0;j<aux.Length;j++) residual=Mathf.Max(residual,Gap(final[j],aux[j].localRotation));
                    }
                }
                result.Append("Contacts (Pony4 / arm / thigh) ").Append(ponyHits).Append('/')
                    .Append(armHits).Append('/').AppendLine(thighHits.ToString());
                // Engineering-only contacts. Pose the actual primary chains once, then cold-start
                // only the affected group. These are not locomotion samples or playback metrics.
                result.AppendLine("Isolated contact unit probes (not Animator playback). Hit bones | proxy mm before / after | angle deg");
                m.master=1; m.clearance=1; m.collisions=true;
                m.locks=m.skirt=m.ears=m.moon=0;
                void ColdProbe(bool tip) {
                    Pose(0,0);
                    m.ResetMotion();
                    m.pony=tip?1:0; m.tail=tip?0:1;
                    if (tip) {
                        // Two-bone reach from the left shoulder to the flank of the distal pony.
                        // Keep the elbow outboard to avoid triggering a more proximal segment.
                        Transform a=arms[0], e=elbows[0], hand=J("L_Hand");
                        Vector3 target=aux[3].position+scale*(left*.096f-up*(.55f*.195f));
                        Vector3 dir=(target-a.position).normalized;
                        float length=Vector3.Distance(a.position,target);
                        float upper=Vector3.Distance(a.position,e.position), lower=Vector3.Distance(e.position,hand.position);
                        Require(length<upper+lower && length>Mathf.Abs(upper-lower),"Pony4 target beyond reach");
                        float along=(upper*upper-lower*lower+length*length)/(2*length);
                        Vector3 joint=dir*along+Vector3.ProjectOnPlane(left,dir).normalized*
                            Mathf.Sqrt(Mathf.Max(0,upper*upper-along*along));
                        a.rotation=Quaternion.FromToRotation(e.position-a.position,joint)*a.rotation;
                        e.rotation=Quaternion.FromToRotation(hand.position-e.position,target-e.position)*e.rotation;
                    } else {
                        // Extended right hip, straight knee, grazing the near half of Tail2.
                        // Preserve shin clearance so the thigh is the nearest constraint.
                        legs[1].rotation=Quaternion.AngleAxis(36f,pitch)*legs[1].rotation;
                    }
                    for(int j=0;j<primary.Count;j++) before[j]=new Local(primary[j]);
                    m.Step(Dt); PrimaryCheck();
                    int hits=tip?m.LastPony4Contacts:m.LastThighContacts;
                    float angle=m.GetOffsetDegrees(tip?"Pony4":"Tail2");
                    string label=tip?"Pony4 / left forearm":"Tail2 / right thigh";
                    result.Append(label).Append(" | ").Append(hits)
                        .Append(" | ").Append(Num(m.LastDepthBeforeMM)).Append('/').Append(Num(m.LastDepthAfterMM))
                        .Append(" | ").AppendLine(Num(angle));
                    Require(hits>0 && (!tip || m.LastArmContacts>0) && angle>.01f &&
                        m.LastDepthBeforeMM>m.LastDepthAfterMM+.1f,label+" did not resolve proxy contact");
                }
                ColdProbe(true); ColdProbe(false);
                m.pony=m.tail=m.locks=m.skirt=m.ears=m.moon=1;
                // Reset and replay isolated motion without collisions at half rate.
                m.collisions=false; m.ResetMotion();
                float off=0;
                for(int f=0;f<=60;f++) {
                    Pose(2,f/60f);
                    for(int j=0;j<primary.Count;j++) before[j]=new Local(primary[j]);
                    m.Step(1f/30); PrimaryCheck();
                    Require(m.LastContacts==0 && m.LastProbes==0,"collision off");
                    off=Mathf.Max(off,m.GetOffsetDegrees("Moon"));
                }
                Require(Finite(off) && off>.01f,"30 Hz free response");
                result.Append("30 Hz Arm sweep, collisions off, Moon peak deg ").AppendLine(Num(off));
                result.Append("Samples ").Append(samples).Append(", finite transforms. Primary local changes (position/angle deg/scale) ")
                    .Append(Num(maxPos)).Append('/').Append(Num(maxRot)).Append('/').Append(Num(maxScale)).AppendLine();
                result.Append("Stop +2s vs stationary endpoint (deg) ").Append(Num(residual))
                    .Append(", Pony1 delta (deg) ").Append(Num(maxAnchor)).AppendLine();
                Require(maxPos<.000001f && maxRot<.001f && maxScale<.000001f,"primary transform changed");
                Require(maxAnchor<.001f && residual<.2f,"knot or settling check");
                for(int g=0;g<6;g++) Require(peak[g]>.05f,Groups[g]+" not responding");
                Require(peak[3]<m.earLimit+.05f,"ear limit");
                return "PASS\n"+result;
            }
            catch(Exception e) {return "FAIL "+e.Message+"\n"+result;}
            finally { if(copy) UnityEngine.Object.DestroyImmediate(copy); }
        }
    }
}
#endif
