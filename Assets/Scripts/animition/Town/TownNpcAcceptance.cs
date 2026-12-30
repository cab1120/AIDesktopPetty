#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.AI;

namespace Sakuramachi.Town
{
    // Observes the final pose after the root, animator and clothing have all updated.
    [DefaultExecutionOrder(900), DisallowMultipleComponent]
    public sealed class TownNpcAcceptance : MonoBehaviour
    {
        public string Label { get; set; }
        [Min(1)] public float CaptureFps = 15;
        [Min(64)] public int CaptureWidth = 960;

        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        readonly StringBuilder row = new StringBuilder(1024);
        readonly List<AnimatorClipInfo> clips = new List<AnimatorClipInfo>(4);
        readonly Dictionary<int, string> stateNames = new Dictionary<int, string>();
        NpcRootMotion motor;
        Animator animator;
        NavMeshAgent agent;
        Transform root;
        Camera cameraSource;
        Texture2D pixels;
        StreamWriter csv;
        string directory;
        Vector3 lastRoot;
        float lastYaw;
        double nextCapture, wallStart;
        Foot left, right;
        Bone[] bones;
        Summary report;

        [Serializable]
        sealed class Metric
        {
            public int count;
            public float peak, p95;
            readonly List<float> values = new List<float>();

            public void Add(float value)
            {
                if (float.IsNaN(value) || float.IsInfinity(value)) return;
                values.Add(value);
                peak = Mathf.Max(peak, value);
                count++;
            }

            public void Finish()
            {
                values.Sort();
                if (count > 0) p95 = values[Mathf.CeilToInt(count * .95f) - 1];
            }
        }

        [Serializable]
        sealed class Summary
        {
            public string avatar, avatarGuid, controller, cameraName, interrupted;
            public int frames, captures, staleAnimatorFrames;
            public float captureFps, profileRunOffset, distanceXZ, meanSpeed, fps, wallFps;
            public double seconds, unscaledSeconds, wallSeconds;
            // Observed contact on flat ground. These are measurement settings, not pass thresholds.
            public float contactEnterMeters = .010f, contactExitMeters = .018f;
            public Metric speed = new Metric(), correctionXZ = new Metric(), rootVsAppliedXZ = new Metric();
            public Metric leftWindowDriftXZ = new Metric(), rightWindowDriftXZ = new Metric();
            public Metric maxBoneStepDegrees = new Metric();
        }

        public void Begin(NpcRootMotion motor, Camera cam, string folder, bool capture)
        {
            End();
            if (!motor || !motor.Owner || !motor.Profile || motor.Profile.soles == null || motor.Profile.takes == null)
                throw new ArgumentException("D14 needs a calibrated motion profile.", nameof(motor));
            if (capture && !cam) throw new ArgumentNullException(nameof(cam));
            this.motor = motor;
            animator = motor.GetComponent<Animator>();
            agent = motor.GetComponentInParent<NavMeshAgent>();
            if (!agent || !animator || !animator.isHuman || !animator.runtimeAnimatorController)
                throw new InvalidOperationException("Missing D14 root, humanoid avatar or controller.");
            root = agent.transform;
            lastRoot = root.position;
            lastYaw = root.eulerAngles.y;
            report = new Summary {
                avatar = animator.avatar.name, avatarGuid = motor.Profile.avatarGuid,
                controller = animator.runtimeAnimatorController.name, profileRunOffset = motor.Profile.runOffset,
                cameraName = capture ? cam.name : "", captureFps = capture ? Mathf.Max(1, CaptureFps) : 0
            };
            stateNames.Clear();
            stateNames[Animator.StringToHash("Forward")] = "Forward";
            foreach (var take in motor.Profile.takes)
                if (take != null && !string.IsNullOrEmpty(take.name))
                    stateNames[Animator.StringToHash(take.name)] = take.name;
            left = new Foot(animator, motor.Profile.soles, false, report.leftWindowDriftXZ);
            right = new Foot(animator, motor.Profile.soles, true, report.rightWindowDriftXZ);
            bones = new[] {
                new Bone(animator, HumanBodyBones.Hips),
                new Bone(animator, HumanBodyBones.LeftShoulder),
                new Bone(animator, HumanBodyBones.RightShoulder),
                new Bone(animator, HumanBodyBones.Neck),
                new Bone(animator, HumanBodyBones.Head)
            };

            directory = folder;
            Directory.CreateDirectory(directory);
            cameraSource = capture ? cam : null;
            if (capture) Directory.CreateDirectory(Path.Combine(directory, "frames"));
            nextCapture = Time.timeAsDouble;
            wallStart = Time.realtimeSinceStartupAsDouble;
            csv = new StreamWriter(new FileStream(Path.Combine(directory, "frames.csv"), FileMode.CreateNew,
                FileAccess.Write, FileShare.Read), new UTF8Encoding(false));
            csv.Write("frame,time,dt,unscaledTime,unscaledDt,label,requestId,phase,remaining,angleError,mode,reason,crossing,cancelPending," +
                "rootX,rootY,rootZ,yaw,yawStep,rootStepXZ,speed,rawX,rawY,rawZ,appliedX,appliedY,appliedZ," +
                "correctionX,correctionY,correctionZ,rootVsAppliedXZ,agentOffsetXZ,agentOffsetY,pathStatus," +
                "motorFrame,animatorSpeed,Gait,GaitRate,stateHash,stateName,clip,clipWeight,normalizedTime,cyclePhase," +
                "nextStateHash,nextStateName,nextClip,nextClipWeight,nextNormalizedTime,nextCyclePhase,transitionTime");
            foreach (var bone in bones)
                csv.Write($",{bone.name}X,{bone.name}Y,{bone.name}Z,{bone.name}StepDegrees");
            foreach (string side in new[] { "L", "R" })
                csv.Write($",{side}X,{side}Y,{side}Z,{side}Height,{side}MinHeight,{side}Probe,{side}Window,{side}DriftXZ,{side}SpeedXZ");
            csv.WriteLine(",jpg");
        }

        void LateUpdate()
        {
            if (csv == null) return;
            if (!motor || !agent || !animator)
            {
                report.interrupted = "Lost D14 binding";
                End();
                return;
            }
            try { Record(); }
            catch (Exception error) { report.interrupted = error.GetType().Name; End(); throw; }
        }

        void Record()
        {
            float dt = Time.deltaTime;
            var position = root.position;
            var step = position - lastRoot;
            float yaw = root.eulerAngles.y;
            float speed = dt > 0 ? Planar(step) / dt : float.NaN;
            float error = Planar(step - motor.AppliedDelta);
            var state = motor.Owner.Current;
            row.Clear();
            row.Append(Time.frameCount.ToString(Invariant));
            Number(Time.timeAsDouble); Number(dt); Number(Time.unscaledTimeAsDouble); Number(Time.unscaledDeltaTime);
            Text(Label); Integer(state.RequestId); Text(state.Phase.ToString());
            Number(state.Remaining); Number(state.AngleError);
            Text(state.Mode.ToString()); Text(state.Reason.ToString());
            Integer(state.Crossing ? 1 : 0); Integer(state.CancelPending ? 1 : 0);
            Point(position); Number(yaw); Number(Mathf.DeltaAngle(lastYaw, yaw)); Number(Planar(step)); Number(speed);
            Point(motor.RawDelta); Point(motor.AppliedDelta); Point(motor.Correction); Number(error);
            if (agent.isActiveAndEnabled && agent.isOnNavMesh)
            {
                var offset = agent.nextPosition - position;
                Number(Planar(offset)); Number(offset.y);
                Text(agent.pathPending ? "Pending" : agent.hasPath ? agent.pathStatus.ToString() : "NoPath");
            }
            else row.Append(",,,OffMesh");

            Integer(motor.LastFrame);
            if (dt > 0 && motor.LastFrame != Time.frameCount) report.staleAnimatorFrames++;
            Number(animator.speed); Number(animator.GetFloat("Gait")); Number(animator.GetFloat("GaitRate"));
            AnimationState(false);
            if (animator.IsInTransition(0))
            {
                AnimationState(true);
                Number(animator.GetAnimatorTransitionInfo(0).normalizedTime);
            }
            else row.Append(",,,,,,,");
            float maxStep = 0;
            foreach (var bone in bones) maxStep = Mathf.Max(maxStep, bone.Sample(this));
            left.Sample(this);
            right.Sample(this);
            Text(Capture());
            csv.WriteLine(row.ToString());
            if (++report.frames % 60 == 0) csv.Flush();
            report.seconds += dt;
            report.unscaledSeconds += Time.unscaledDeltaTime;
            report.distanceXZ += Planar(step);
            report.speed.Add(speed);
            report.rootVsAppliedXZ.Add(error);
            report.correctionXZ.Add(Planar(motor.Correction));
            if (report.frames > 1) report.maxBoneStepDegrees.Add(maxStep);
            lastRoot = position;
            lastYaw = yaw;
        }

        void AnimationState(bool next)
        {
            var state = next ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
            if (next) animator.GetNextAnimatorClipInfo(0, clips);
            else animator.GetCurrentAnimatorClipInfo(0, clips);
            AnimatorClipInfo dominant = default;
            foreach (var clip in clips) if (clip.weight > dominant.weight) dominant = clip;
            stateNames.TryGetValue(state.shortNameHash, out var name);
            Integer(state.fullPathHash); Text(name); Text(dominant.clip ? dominant.clip.name : ""); Number(dominant.weight);
            Number(state.normalizedTime); Number(Mathf.Repeat(state.normalizedTime, 1));
        }

        sealed class Bone
        {
            public readonly string name;
            readonly Transform bone;
            Quaternion last;

            public Bone(Animator animator, HumanBodyBones id)
            {
                name = id.ToString();
                bone = animator.GetBoneTransform(id);
            }

            public float Sample(TownNpcAcceptance log)
            {
                if (!bone) { log.row.Append(",,,,"); return 0; }
                log.Point(bone.position);
                var rotation = Quaternion.Inverse(log.root.rotation) * bone.rotation;
                float angle = log.report.frames > 0 ? Quaternion.Angle(last, rotation) : 0;
                log.Number(angle);
                last = rotation;
                return angle;
            }
        }

        sealed class Foot
        {
            readonly Transform foot, toes;
            readonly NpcMotionProfile.Sole[] probes;
            readonly bool right;
            readonly Metric drift;
            int window, locked = -1;
            Vector3 anchor;
            float peak;
            Matrix4x4 previousFoot, previousToe;

            public Foot(Animator animator, NpcMotionProfile.Sole[] probes, bool right, Metric drift)
            {
                this.probes = probes;
                this.right = right;
                this.drift = drift;
                foot = animator.GetBoneTransform(right ? HumanBodyBones.RightFoot : HumanBodyBones.LeftFoot);
                toes = animator.GetBoneTransform(right ? HumanBodyBones.RightToes : HumanBodyBones.LeftToes);
                if (!foot || !toes || !Array.Exists(probes, p => p.right == right))
                    throw new InvalidOperationException("D14 sole probes or foot bones missing.");
            }

            public void Sample(TownNpcAcceptance log)
            {
                var a = foot.localToWorldMatrix;
                var b = toes.localToWorldMatrix;
                float ground = log.root.position.y;
                Vector3 low = Vector3.positiveInfinity, point = default;
                int index = -1;
                for (int i = 0; i < probes.Length; i++)
                {
                    var p = probes[i];
                    if (p.right != right) continue;
                    var world = Vector3.Lerp(a.MultiplyPoint3x4(p.footLocal), b.MultiplyPoint3x4(p.toeLocal), p.toeWeight);
                    if (world.y < low.y) { low = world; index = i; }
                    if (i == locked) point = world;
                }

                // The lowest point gates contact only. Keep one probe throughout heel-to-toe roll.
                // Keep horizontal speed as evidence. Filtering on it would hide sliding feet.
                if (index < 0) throw new InvalidOperationException("Invalid D14 sole coordinates.");
                float height = low.y - ground;
                if (locked >= 0 && height > log.report.contactExitMeters) Finish();
                if (locked < 0 && height <= log.report.contactEnterMeters)
                {
                    locked = index;
                    window++;
                    point = anchor = low;
                    peak = 0;
                }
                if (locked < 0) point = low;
                log.Point(point); log.Number(point.y - ground); log.Number(height);
                int probe = locked < 0 ? index : locked;
                log.Integer(probe); log.Integer(locked < 0 ? 0 : window);
                if (locked < 0) log.row.Append(',');
                else
                {
                    float distance = Planar(point - anchor);
                    log.Number(distance);
                    peak = Mathf.Max(peak, distance);
                }
                if (log.report.frames > 0 && Time.deltaTime > 0)
                {
                    var p = probes[probe];
                    var previous = Vector3.Lerp(previousFoot.MultiplyPoint3x4(p.footLocal),
                        previousToe.MultiplyPoint3x4(p.toeLocal), p.toeWeight);
                    log.Number(Planar(point - previous) / Time.deltaTime);
                }
                else log.row.Append(',');
                previousFoot = a;
                previousToe = b;
            }

            public void Finish()
            {
                if (locked >= 0) drift.Add(peak);
                locked = -1;
            }
        }

        string Capture()
        {
            double now = Time.timeAsDouble;
            if (report.captureFps == 0 || now + 1e-6 < nextCapture) return "";
            if (!cameraSource) throw new InvalidOperationException("D14 capture camera unavailable.");
            // Drop missed capture slots instead of inventing duplicate frames.
            double interval = 1.0 / report.captureFps;
            nextCapture += (1 + Math.Floor((now + 1e-6 - nextCapture) / interval)) * interval;
            if (!pixels)
            {
                int width = Mathf.Max(64, CaptureWidth);
                int height = Mathf.Max(1, Mathf.RoundToInt(width / cameraSource.aspect));
                pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            }
            var oldTarget = cameraSource.targetTexture;
            var oldActive = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(pixels.width, pixels.height, 24, RenderTextureFormat.ARGB32);
            try
            {
                cameraSource.targetTexture = rt;
                cameraSource.Render();
                RenderTexture.active = rt;
                pixels.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0, false);
            }
            finally
            {
                cameraSource.targetTexture = oldTarget;
                RenderTexture.active = oldActive;
                RenderTexture.ReleaseTemporary(rt);
            }
            string file = "frames/f" + Time.frameCount.ToString("D8", Invariant) + ".jpg";
            File.WriteAllBytes(Path.Combine(directory, file), pixels.EncodeToJPG(90));
            report.captures++;
            return file;
        }

        public void End()
        {
            if (csv == null) return;
            var writer = csv;
            csv = null;
            if (pixels) Destroy(pixels);
            pixels = null;
            writer.Dispose();
            left.Finish(); right.Finish();
            report.wallSeconds = Time.realtimeSinceStartupAsDouble - wallStart;
            if (report.unscaledSeconds > 0) report.fps = (float)(report.frames / report.unscaledSeconds);
            if (report.wallSeconds > 0) report.wallFps = (float)(report.frames / report.wallSeconds);
            if (report.seconds > 0) report.meanSpeed = (float)(report.distanceXZ / report.seconds);
            report.speed.Finish(); report.correctionXZ.Finish(); report.rootVsAppliedXZ.Finish();
            report.leftWindowDriftXZ.Finish(); report.rightWindowDriftXZ.Finish(); report.maxBoneStepDegrees.Finish();
            File.WriteAllText(Path.Combine(directory, "summary.json"), JsonUtility.ToJson(report, true));
        }

        void OnDisable() => End();
        static float Planar(Vector3 v) => Mathf.Sqrt(v.x * v.x + v.z * v.z);
        void Point(Vector3 v) { Number(v.x); Number(v.y); Number(v.z); }
        void Number(float value) => row.Append(',').Append(value.ToString("R", Invariant));
        void Number(double value) => row.Append(',').Append(value.ToString("R", Invariant));
        void Integer(long value) => row.Append(',').Append(value.ToString(Invariant));
        void Text(string value) => row.Append(",\"").Append(value?.Replace("\"", "\"\"")).Append('"');
    }
}
#endif
