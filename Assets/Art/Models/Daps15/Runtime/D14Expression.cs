// P14 · D v01. Authored corrective and expression controls for P13 D v02.
// Bind on the avatar root. This component never changes the skeleton or the five baked static shapes.
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Daps15
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(400)]
    public sealed class D14Expression : MonoBehaviour
    {
        [Header("Playback")]
        public bool AutoApply = true;
        public bool DriveFace = true;
        public bool DrivePose = true;
        [Tooltip("Convert imported bone-local rotations to Blender local space. FBX with X mirrored uses (1,-1,-1) on quaternion XYZ.")]
        public Vector3 QuaternionSigns = new Vector3(1, -1, -1);

        [Header("Eyes and brows")]
        [Range(0,1)] public float Blink, Blink_L, Blink_R;
        [Range(0,1)] public float LookUp, LookDown, LookL, LookR;
        [Range(0,1)] public float BrowUp, BrowDown;
        [Header("Emotion")]
        [Range(0,1)] public float Smile, Frown, Surprise;
        [Header("Vowels and mouth")]
        [Range(0,1)] public float AA, IH, OU, EE, OH;
        [Range(0,1)] public float Open, Wide, Round;
        [Range(0,1)] public float RestClose = .30f;
        [Header("Pose compensation")]
        [Range(0,1)] public float Correct = 1;
        [Range(0,1)] public float Fit;
        [Range(0,1)] public float Joint = 1;
        [Range(0,1)] public float JointV02 = 1;

        public int FaceBindings { get; private set; }
        public int PoseBindings { get; private set; }
        public int MissingBones { get; private set; }
        public int FallbackBindRotations { get; private set; }

        private sealed class Bone
        {
            public Transform node;
            public Quaternion inverseRest;
            public Vector3 q, xyz;
        }

        private struct Target
        {
            public SkinnedMeshRenderer renderer;
            public int index;
            public float scale;
            public Func<float> value;
        }

        private readonly Dictionary<string,Bone> bones = new Dictionary<string,Bone>();
        private readonly List<Target> facial = new List<Target>();
        private readonly List<Target> pose = new List<Target>();
        private bool ready;

        private void Awake() { Rebind(); }
        private void LateUpdate() { if (AutoApply) ApplyNow(); }

        // In a merged FBX, an importer may prefix the blendshape name or replace punctuation.
        private static string Normalized(string name)
        {
            var b = new StringBuilder(name.Length);
            foreach (char c in name) if (char.IsLetterOrDigit(c)) b.Append(c);
            return b.ToString();
        }

        [ContextMenu("Rebind model")]
        public void Rebind()
        {
            ready = false;
            facial.Clear(); pose.Clear(); bones.Clear();
            FaceBindings = PoseBindings = MissingBones = FallbackBindRotations = 0;
            var renderers = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var rest = new Dictionary<Transform,Quaternion>();
            // B_parent * inverse(B_child) cancels the renderer transform and gives local bind.
            foreach (var r in renderers)
            {
                if (r.sharedMesh == null) continue;
                var refs = r.bones;
                var bp = r.sharedMesh.bindposes;
                if (refs.Length != bp.Length) continue;
                var indices = new Dictionary<Transform,int>();
                for (int i=0;i<refs.Length;i++) if (refs[i]!=null) indices[refs[i]]=i;
                for (int i=0;i<refs.Length;i++)
                {
                    var t=refs[i];
                    if (t==null || t.parent==null || rest.ContainsKey(t)) continue;
                    if (indices.TryGetValue(t.parent,out int parent))
                        rest[t] = (bp[parent]*bp[i].inverse).rotation;
                }
            }
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                string n=t.name;
                if (!n.StartsWith("J_Bip_",StringComparison.Ordinal)) continue;
                bool hasBind=rest.TryGetValue(t, out Quaternion bind);
                if (!hasBind) FallbackBindRotations++;
                bones[n.Substring(6)] = new Bone { node=t, inverseRest=Quaternion.Inverse(hasBind?bind:t.localRotation) };
            }

            var faceRules = FaceRules();
            var poseRules = PoseRules();
            var lookup = new Dictionary<string,string>(StringComparer.Ordinal);
            foreach (string n in faceRules.Keys) lookup[Normalized(n)] = n;
            foreach (string n in poseRules.Keys) lookup[Normalized(n)] = n;
            foreach (var r in renderers)
            {
                var m=r.sharedMesh;
                if (m==null) continue;
                for (int i=0;i<m.blendShapeCount;i++)
                {
                    string raw=m.GetBlendShapeName(i);
                    string name=raw;
                    if (!faceRules.ContainsKey(raw) && !poseRules.ContainsKey(raw))
                    {
                        if (!lookup.TryGetValue(Normalized(raw),out name))
                        {
                            int p=raw.IndexOf('.');
                            while (p>=0 && !lookup.TryGetValue(Normalized(raw.Substring(p+1)),out name))
                                p=raw.IndexOf('.',p+1);
                            if (name==null) continue;
                        }
                    }
                    bool isFace=faceRules.TryGetValue(name,out Func<float> read);
                    if (!isFace && !poseRules.TryGetValue(name,out read)) continue;
                    int frames=m.GetBlendShapeFrameCount(i);
                    if (frames<=0) continue;
                    float full=m.GetBlendShapeFrameWeight(i,frames-1);
                    if (full<=0f) continue;
                    (isFace?facial:pose).Add(new Target{renderer=r,index=i,scale=full,value=read});
                }
            }
            FaceBindings=facial.Count; PoseBindings=pose.Count;
            ready=true;
        }

        private Bone GetBone(string suffix)
        {
            if (bones.TryGetValue(suffix,out Bone b)) return b;
            MissingBones++;
            return bones[suffix] = new Bone();
        }

        private static void Write(List<Target> links)
        {
            for (int i=0;i<links.Count;i++)
            {
                Target t=links[i];
                if (t.renderer!=null)
                    t.renderer.SetBlendShapeWeight(t.index,t.scale*Mathf.Clamp01(t.value()));
            }
        }

        // Blender driver XYZ angles in radians. Unity's built-in Euler property is ZXY.
        private static Vector3 BlenderXYZ(float x,float y,float z,float w)
        {
            float a=1-2*(y*y+z*z), b=2*(x*y+w*z);
            float cy=Mathf.Sqrt(a*a+b*b);
            float ry=Mathf.Atan2(2*(w*y-x*z),cy);
            if (cy<1e-6f) return new Vector3(Mathf.Atan2(2*(w*x-y*z),1-2*(x*x+z*z)),ry,0);
            return new Vector3(Mathf.Atan2(2*(w*x+y*z),1-2*(x*x+y*y)),ry,Mathf.Atan2(b,a));
        }

        [ContextMenu("Apply controls")]
        public void ApplyNow()
        {
            if (!ready) Rebind();
            if (DrivePose)
            {
                foreach (var kv in bones)
                {
                    Bone b=kv.Value;
                    if (b.node==null) continue;
                    Quaternion d=b.inverseRest*b.node.localRotation;
                    float s=d.w<0 ? -1f : 1f;
                    float x=d.x*s*QuaternionSigns.x, y=d.y*s*QuaternionSigns.y, z=d.z*s*QuaternionSigns.z;
                    b.q=new Vector3(x,y,z);
                    b.xyz=BlenderXYZ(x,y,z,d.w*s);
                }
                Write(pose);
            }
            if (DriveFace) Write(facial);
        }

        [ContextMenu("Reset controls")]
        public void ResetControls()
        {
            Blink=Blink_L=Blink_R=LookUp=LookDown=LookL=LookR=BrowUp=BrowDown=0;
            Smile=Frown=Surprise=AA=IH=OU=EE=OH=Open=Wide=Round=Fit=0;
            RestClose=.30f; Correct=Joint=JointV02=1;
            ApplyNow();
        }

        // Batch several Set calls before ApplyNow, or leave AutoApply on for LateUpdate.
        public void Set(string name,float value)
        {
            if (string.IsNullOrEmpty(name)) throw new ArgumentException("A control name is required.",nameof(name));
            if (float.IsNaN(value)||float.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(value));
            float v=Mathf.Clamp01(value);
            if (name.StartsWith("P12_",StringComparison.Ordinal)) name=name.Substring(4);
            switch (name)
            {
                case "Blink": Blink=v; break;
                case "Blink_L": Blink_L=v; break;
                case "Blink_R": Blink_R=v; break;
                case "LookUp": LookUp=v; break;
                case "LookDown": LookDown=v; break;
                case "LookL": LookL=v; break;
                case "LookR": LookR=v; break;
                case "BrowUp": BrowUp=v; break;
                case "BrowDown": BrowDown=v; break;
                case "Smile": Smile=v; break;
                case "Frown": Frown=v; break;
                case "Surprise": Surprise=v; break;
                case "AA": AA=v; break;
                case "IH": IH=v; break;
                case "OU": OU=v; break;
                case "EE": EE=v; break;
                case "OH": OH=v; break;
                case "Open": Open=v; break;
                case "Wide": Wide=v; break;
                case "Round": Round=v; break;
                case "RestClose": RestClose=v; break;
                case "Correct": Correct=v; break;
                case "Joint": Joint=v; break;
                case "JointV02": JointV02=v; break;
                case "P11_FIT": case "Fit": Fit=v; break;
                default: throw new ArgumentException("Unknown D14 control "+name,nameof(name));
            }
        }

        private float Mouth => AA+IH+OU+EE+OH+Open+Wide+Round;
        private float Mood => Smile+Frown+Surprise;
        private float MouthDen => Mathf.Max(1,Mouth);
        private float Lower => Mathf.Max(0,1-Mouth)/Mathf.Max(1,Mood);
        private float Brows => Mathf.Max(0,1-Mood)/Mathf.Max(1,BrowUp+BrowDown);

        private Dictionary<string,Func<float>> FaceRules()
        {
            var rules = new Dictionary<string,Func<float>>
            {
                ["Fcl_MTH_Close"] = ()=>RestClose*Mathf.Max(0,1-(Mouth+Mood)),
                ["Fcl_BRW_Surprised"] = ()=>BrowUp*Brows,
                ["Fcl_BRW_Angry"] = ()=>BrowDown*Brows,
                ["D11 · AA"] = ()=>AA/MouthDen, ["D12 · IH"] = ()=>IH/MouthDen,
                ["D13 · OU"] = ()=>OU/MouthDen, ["D14 · EE"] = ()=>EE/MouthDen,
                ["D15 · OH"] = ()=>OH/MouthDen, ["D05 · 纵向张口"] = ()=>Open/MouthDen,
                ["D06 · 横向张口"] = ()=>Wide/MouthDen, ["D07 · 收圆"] = ()=>Round/MouthDen,
                ["P12 · 收圆下齿退让"] = ()=>(OU+Round+Open)/MouthDen,
                ["P12 · D02 下脸"] = ()=>Smile*Lower,
                ["P12 · D03 下脸"] = ()=>Frown*Lower,
                ["P12 · D04 下脸"] = ()=>Surprise*Lower
            };
            foreach (string s in new[]{"L","R"})
            {
                Func<float> close=()=>Mathf.Max(Blink,s=="L"?Blink_L:Blink_R);
                rules["P12 · 闭合 "+s] = close;
                rules["P12 · D02 上脸 "+s] = ()=>Smile*(1-close())/Mathf.Max(1,Mood);
                rules["P12 · D03 上脸 "+s] = ()=>Frown*(1-close())/Mathf.Max(1,Mood);
                rules["P12 · D04 上脸 "+s] = ()=>Surprise*(1-close())/Mathf.Max(1,Mood);
                rules["P12 · LookUp "+s] = ()=>LookUp*(1-close());
                rules["P12 · LookDown "+s] = ()=>LookDown*(1-close());
                rules["P12 · LookL "+s] = ()=>LookL*(1-close());
                rules["P12 · LookR "+s] = ()=>LookR*(1-close());
            }
            return rules;
        }

        private struct Curve
        {
            public string key, bone;
            public Vector3 coeff;
            public float bias;
            public Curve(string k,string b,float x,float y,float z,float offset)
            {
                key=k; bone=b; coeff=new Vector3(x,y,z); bias=offset;
            }
        }

        // P13 Body driver projections in Blender's local unit-quaternion space.
        private static readonly Curve[] body = {
            new Curve("J01_armL", "L_UpperArm", 0f, 0f, 2.85545f, -2.40405e-06f),
            new Curve("J01_lowerL", "L_UpperArm", 0f, 0f, -2f, 1.68383e-06f),
            new Curve("J01_elbowL", "L_LowerArm", 0f, -1.38967f, 0f, -0.00117528f),
            new Curve("J01_rollL", "L_LowerArm", 3.8637f, -0.000385362f, -0.00303357f, -6.71336e-07f),
            new Curve("J01_twistL", "L_Hand", 6.39245f, 0.00049963f, 0.00579382f, 1.49138e-07f),
            new Curve("J01_wristL", "L_Hand", 0.00186288f, 0.000448032f, -2.20269f, -4.08593e-07f),
            new Curve("J01_extendL", "L_Hand", -0.0023077f, 0.000437119f, 2.7285f, -3.3292e-07f),
            new Curve("J01_kneeL", "L_LowerLeg", 1.39016f, 0f, 0f, 2.35893e-06f),
            new Curve("J01_toeL", "L_ToeBase", -3.62796f, 0f, 0f, 8.447e-10f),
            new Curve("J01_footL", "L_Foot", 3.62795f, 0f, 0f, -6.78378e-06f),
            new Curve("J01_neckL", "C_Neck", 4.80973f, 0f, 0f, -2.92954e-06f),
            new Curve("J01_lookL", "C_Head", 0f, 2.79027f, -0.0301567f, 3.65789e-12f),
            new Curve("J01_tiltL", "C_Head", 0f, -2.79027f, 0.0301567f, -4.71955e-12f),
            new Curve("J01_curlLIndex1", "L_Index1", 0.0507307f, 0f, -2.61263f, -6.93955e-08f),
            new Curve("J01_curlLIndex2", "L_Index2", 0.0726754f, 0.00105439f, -1.88568f, 2.81816e-06f),
            new Curve("J01_curlLIndex3", "L_Index3", 0.120969f, 0.00280166f, -3.62594f, -1.18367e-05f),
            new Curve("J01_fanLIndex", "L_Index1", 0f, -14.3356f, 0f, 8.80236e-05f),
            new Curve("J01_curlLMiddle1", "L_Middle1", 0f, 0f, -2.61313f, -1.64623e-11f),
            new Curve("J01_curlLMiddle2", "L_Middle2", 0f, 0f, -1.88708f, -2.5141e-15f),
            new Curve("J01_curlLMiddle3", "L_Middle3", 0f, 0f, -3.62796f, 4.83341e-15f),
            new Curve("J01_fanLMiddle", "L_Middle1", 0f, 38.2016f, 0f, 2.22356e-09f),
            new Curve("J01_curlLRing1", "L_Ring1", 0f, 0f, -2.61313f, -1.64623e-11f),
            new Curve("J01_curlLRing2", "L_Ring2", 0f, 0f, -1.88708f, -1.80373e-22f),
            new Curve("J01_curlLRing3", "L_Ring3", 0.0829741f, 0.000514611f, -3.62701f, 7.87784e-06f),
            new Curve("J01_fanLRing", "L_Ring1", 0f, 10.4334f, 0f, 6.07291e-10f),
            new Curve("J01_curlLLittle1", "L_Little1", 0f, 0f, -2.61313f, -1.64623e-11f),
            new Curve("J01_curlLLittle2", "L_Little2", 0f, 0f, -1.88708f, -1.67606e-15f),
            new Curve("J01_curlLLittle3", "L_Little3", -0.0697223f, 0.000542712f, -3.62729f, -7.73918e-08f),
            new Curve("J01_fanLLittle", "L_Little1", 0f, 5.4874f, 0f, 3.194e-10f),
            new Curve("J01_curlLThumb1", "L_Thumb1", -2.09385f, -8.52118f, 1.01938f, -2.2694e-06f),
            new Curve("J01_curlLThumb2", "L_Thumb2", -1.06629f, -5.34629f, 0.625991f, 1.20391e-06f),
            new Curve("J01_curlLThumb3", "L_Thumb3", -1.827f, -6.46456f, 0.80193f, -1.23742e-06f),
            new Curve("J01_fanLThumb", "L_Thumb1", -0.507864f, -1.23843f, -11.3954f, -3.22583e-08f),
            new Curve("J01_armR", "R_UpperArm", 0f, 0f, -2.85545f, -2.42532e-06f),
            new Curve("J01_lowerR", "R_UpperArm", 0f, 0f, 2f, 1.69873e-06f),
            new Curve("J01_elbowR", "R_LowerArm", 0f, 1.38967f, 0f, -0.00117528f),
            new Curve("J01_rollR", "R_LowerArm", -3.8637f, 0.000477194f, -0.00303364f, -5.81524e-08f),
            new Curve("J01_twistR", "R_Hand", -6.39245f, -0.000347744f, 0.00579322f, -8.65786e-07f),
            new Curve("J01_wristR", "R_Hand", 0.00186266f, -0.000447967f, 2.20269f, -4.08538e-07f),
            new Curve("J01_extendR", "R_Hand", -0.00230749f, -0.000437203f, -2.7285f, -3.3299e-07f),
            new Curve("J01_kneeR", "R_LowerLeg", 1.39016f, 0f, 0f, 2.35893e-06f),
            new Curve("J01_toeR", "R_ToeBase", -3.62796f, 0f, 0f, 8.447e-10f),
            new Curve("J01_footR", "R_Foot", 3.62795f, 0f, 0f, -6.78378e-06f),
            new Curve("J01_curlRIndex1", "R_Index1", 0.0507307f, 0f, 2.61263f, -6.93951e-08f),
            new Curve("J01_curlRIndex2", "R_Index2", 0.0726754f, -0.00105434f, 1.88568f, 2.81816e-06f),
            new Curve("J01_curlRIndex3", "R_Index3", 0.120969f, -0.00280154f, 3.62594f, -1.18435e-05f),
            new Curve("J01_fanRIndex", "R_Index1", 0f, 14.3356f, 0f, 8.80102e-05f),
            new Curve("J01_curlRMiddle1", "R_Middle1", 0f, 0f, 2.61313f, -1.64733e-11f),
            new Curve("J01_curlRMiddle2", "R_Middle2", 0f, 0f, 1.88708f, -3.77114e-15f),
            new Curve("J01_curlRMiddle3", "R_Middle3", 0f, 0f, 3.62796f, 2.4167e-15f),
            new Curve("J01_fanRMiddle", "R_Middle1", 0f, -38.2016f, 0f, -3.56694e-14f),
            new Curve("J01_curlRRing1", "R_Ring1", 0f, 0f, 2.61313f, -1.64733e-11f),
            new Curve("J01_curlRRing2", "R_Ring2", 0f, 0f, 1.88708f, 4.19014e-16f),
            new Curve("J01_curlRRing3", "R_Ring3", 0.0829741f, -0.000514488f, 3.62701f, 7.877e-06f),
            new Curve("J01_fanRRing", "R_Ring1", 0f, -10.4334f, 0f, -1.55735e-14f),
            new Curve("J01_curlRLittle1", "R_Little1", 0f, 0f, 2.61313f, -1.64727e-11f),
            new Curve("J01_curlRLittle2", "R_Little2", 0f, 0f, 1.88708f, -4.19016e-16f),
            new Curve("J01_curlRLittle3", "R_Little3", -0.0697223f, -0.000542617f, 3.62729f, -7.73914e-08f),
            new Curve("J01_fanRLittle", "R_Little1", 0f, -5.4874f, 0f, -4.15379e-16f),
            new Curve("J01_curlRThumb1", "R_Thumb1", -2.09385f, 8.52118f, -1.01938f, -2.27291e-06f),
            new Curve("J01_curlRThumb2", "R_Thumb2", -1.06629f, 5.34629f, -0.625989f, 1.18989e-06f),
            new Curve("J01_curlRThumb3", "R_Thumb3", -1.827f, 6.46456f, -0.801931f, -1.19639e-06f),
            new Curve("J01_fanRThumb", "R_Thumb1", -0.507865f, 1.23843f, 11.3954f, -3.60081e-08f),
        };

        private Dictionary<string,Func<float>> PoseRules()
        {
            var rules=new Dictionary<string,Func<float>>();
            foreach (Curve c in body)
            {
                var bone=GetBone(c.bone);
                rules[c.key]=()=>Joint*Mathf.Pow(Mathf.Clamp01(Vector3.Dot(c.coeff,bone.q)-c.bias),1.65f);
            }

            rules["P10 · 试穿余量"]=()=>Fit;
            var neck=GetBone("C_Neck");
            var head=GetBone("C_Head");
            rules["P12 · 低头让位"]=()=>Correct*Mathf.Clamp01(neck.xyz.x/.419f);
            foreach (string s in new[]{"L","R"})
            {
                bool left=s=="L";
                float sign=left?1f:-1f;
                var arm=GetBone(s+"_UpperArm");
                var foot=GetBone(s+"_Foot");
                var thigh=GetBone(s+"_UpperLeg");
                rules["P10 · 落臂余量."+s]=()=>Mathf.Max(Fit, Mathf.Clamp01(arm.xyz.z*(left?-.952f:.954f)));
                rules["P12 · 关节余量 "+s]=()=>Correct*Mathf.Clamp01(arm.xyz.z*sign/.716f);
                rules["P13 · 后领缓弧 "+s]=()=>Correct*Mathf.Clamp01(arm.xyz.z*sign/.716f);
                rules["P12 · 裙关节余量 "+s]=()=>Correct*Mathf.Clamp01(-thigh.xyz.x/.83f);
                rules["P12 · 袜关节余量 "+s]=()=>Correct*Mathf.Clamp01(-foot.xyz.x/.436f);
                rules["P12 · 足背伸展 "+s]=()=>Correct*Mathf.Clamp01(foot.xyz.x/.558f);
                rules["P12 · 转头让位 "+s]=()=>Correct*Mathf.Clamp01(head.xyz.y*sign/.64f);

                var shin=GetBone(s+"_LowerLeg");
                Func<float> bend=()=>Mathf.Pow(Mathf.Clamp01(shin.q.x*1.39016f-2.35893e-6f),1.65f);
                rules["J01_v02_膝后_"+s]=()=>Joint*JointV02*bend();
                rules["J01_v02_半蹲_"+s]=()=>{float x=bend();return Joint*JointV02*4.12f*x*(1-x);};

                var index=GetBone(s+"_Index2");
                var middle=GetBone(s+"_Middle2");
                var ring=GetBone(s+"_Ring2");
                var little=GetBone(s+"_Little2");
                Func<float> grip=()=>{
                    float a=(-sign*index.q.z-1.50083e-6f)/.514656f;
                    float b=(-sign*middle.q.z+(left?1.33227e-15f:1.9984e-15f))/.529919f;
                    float c=(-sign*ring.q.z-(left?0f:2.22045e-16f))/.544639f;
                    float d=(-sign*little.q.z+(left?8.88178e-16f:2.22045e-16f))/.559193f;
                    return Mathf.Clamp01(Mathf.Min(Mathf.Min(a,b),Mathf.Min(c,d)));
                };
                rules["J01_合握_"+s]=()=>Joint*Mathf.Pow(grip(),1.65f);
                rules["J01_v02_指垫_"+s]=()=>Joint*JointV02*Mathf.Pow(Mathf.Max(0,(grip()-.38f)/.62f),1.4f);
            }
            return rules;
        }
    }
}
