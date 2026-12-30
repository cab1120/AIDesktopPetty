using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Daps15;
using Object = UnityEngine.Object;
using static Sakuramachi.Town.NpcMotionCalibrator;

namespace Sakuramachi.Town
{
    public static class NpcMotionTrials
    {
        const string TestKey="D14.Town.Batch";
        static IEnumerator<object> review;
        static int lastFrame;
        static double timeout;
        static TownNpcAcceptance measurement;
        static bool CaptureFrames => SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
        static string Run => SessionState.GetString(TestKey,"");
        static string Output => Reports+Run+"/";

        public static void TestS1() => BeginWithBaseline("S1");

        public static void TestGaits() => BeginWithBaseline("S5");

        // Verify the serialized scene and bindings exactly as delivered. Only the
        // transient comparison controller is authored during this pass.
        public static void TestAsBuilt() => BeginWithBaseline("S5", false);

        static void BeginWithBaseline(string suite,bool assemble=true)
        {
            if(!Application.isBatchMode)throw new InvalidOperationException("Batch tests only");
            if(assemble)Assemble();
            var baseline=AssetDatabase.GenerateUniqueAssetPath(Anim+"Unaligned.controller");
            if(!AssetDatabase.CopyAsset(ControllerPath,baseline))throw new IOException(baseline);
            var c=Load<AnimatorController>(baseline);
            var tree=(BlendTree)c.layers[0].stateMachine.states.Single(x=>x.state.name=="Forward").state.motion;
            if(AssetDatabase.GetAssetPath(tree)!=baseline) throw new InvalidOperationException("Non-isolated blend tree");
            var motions=tree.children; motions[1].cycleOffset=0; tree.children=motions;
            EditorUtility.SetDirty(tree);AssetDatabase.SaveAssets();
            SessionState.SetString(TestKey+"Baseline",baseline);
            StartTest(suite);
        }

        static IEnumerator<object> GaitRegression(TownNpcDriver host)
        {
            var eye=host.walker.view.transform;
            var position=eye.localPosition;
            var rotation=eye.localRotation;
            // Keep the original first person eye for all Walker trials.
            using(var follow=FollowTrials(host))
                while(follow.MoveNext())yield return follow.Current;
            eye.localPosition=position;
            eye.localRotation=rotation;
            using(var straight=Straight(host))
                while(straight.MoveNext())yield return straight.Current;
            using(var fixedPoints=FixedTrials(host))
                while(fixedPoints.MoveNext())yield return fixedPoints.Current;
        }

        static void StartTest(string stage)
        {
            if(!Application.isBatchMode)throw new InvalidOperationException("Batch tests only");
            EditorSceneManager.OpenScene(ScenePath);
            SessionState.SetString(TestKey,stage+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            Install();
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Install()
        {
            if(!Application.isBatchMode || string.IsNullOrEmpty(Run))return;
            timeout=EditorApplication.timeSinceStartup+480;
            EditorApplication.update-=Tick;
            EditorApplication.update+=Tick;
        }

        static void Tick()
        {
            try
            {
                if(EditorApplication.timeSinceStartup>timeout)throw new TimeoutException(Run);
                if(!Application.isPlaying || Time.frameCount==lastFrame || Time.frameCount<5)return;
                lastFrame=Time.frameCount;
                if(review==null)
                {
                    var driver=Object.FindObjectOfType<TownNpcDriver>();
                    if(!driver || !driver.actor.Navigation.Ready) throw new InvalidOperationException("Town actor unavailable");
                    measurement=driver.gameObject.AddComponent<TownNpcAcceptance>();
                    Directory.CreateDirectory(Output);
                    Debug.Log("D14 REVIEW "+Output);
                    review=Run.StartsWith("S5-")?GaitRegression(driver):
                        Run.StartsWith("S3Faults-")?RailFaults(driver):
                        Run.StartsWith("S3Late-")?LateWindow(driver):
                        Run.StartsWith("RF-")?RailFollowTrials(driver):
                        Run.StartsWith("S4")?FollowTrials(driver):
                        Run.StartsWith("S3-")?CrossTrials(driver):Run.StartsWith("S2-")?FixedTrials(driver):Straight(driver);
                }
                if(!review.MoveNext())EndTest(0);
            }
            catch(Exception ex){Debug.LogException(ex);EndTest(1);}
        }

        static void EndTest(int code)
        {
            Debug.Log("D14 END "+Run+" result="+code);
            SessionState.EraseString(TestKey); EditorApplication.update-=Tick;
            if(measurement)measurement.End();
            var baseline=SessionState.GetString(TestKey+"Baseline","");
            if(baseline.StartsWith(Anim+"Unaligned",StringComparison.Ordinal))
                AssetDatabase.DeleteAsset(baseline);
            SessionState.EraseString(TestKey+"Baseline");
            EditorApplication.Exit(code);
        }

        static void Observe(Camera cam,Transform actor,bool feet=false,bool away=false)
        {
            var point=actor.position+Vector3.up*(feet?.37f:.88f);
            var offset=feet ? new Vector3(-.38f,.2f,1.65f) : new Vector3(-1,.42f,3.4f);
            cam.transform.SetPositionAndRotation(point+offset,Quaternion.LookRotation(away?offset:-offset));
        }

        static IEnumerator<object> Straight(TownNpcDriver host)
        {
            var cam=host.walker.view;
            var source=host.actor.motor.Profile;
            var start=host.home.position;
            var target=host.near.position;
            var forward=NpcGaitPlanner.Flat(target-start).normalized;
            host.actor.gameObject.SetActive(false);
            var rig=Load<GameObject>(Rig);
            QualitySettings.vSyncCount=0;
            Time.captureFramerate=60;
            for(int i=0;i<8;i++)
            {
                bool original=i>=2 && i<5;
                int trigger=(i-2)%3;
                string id=i==0?"T01-walk":i==1?"T01-run":("T02-"+(original?"raw":"aligned")+"-"+trigger);
                var obj=Object.Instantiate(rig,start,Quaternion.LookRotation(forward));
                var actor=obj.GetComponent<NpcLocomotion>();
                var a=actor.motor.GetComponent<Animator>();
                var agent=obj.GetComponent<NavMeshAgent>();
                agent.enabled=true;
                if(original)
                {
                    var c=Load<AnimatorController>(SessionState.GetString(TestKey+"Baseline",""));
                    a.runtimeAnimatorController=c;
                    actor.motor.Profile=Object.Instantiate(source);
                    actor.motor.Profile.controller=c;
                    actor.motor.Profile.runOffset=0;
                    actor.UseTestProfile();
                }
                yield return null;
                var testStart=Time.time;
                var labels=new[]{"L","R","Swing"};
                float[] triggers={.756f,.256f,.0f};
                actor.testPace=i==1?source.run:source.walk;
                Observe(cam,obj.transform);
                measurement.Begin(actor.motor,cam,Output+id,CaptureFrames);
                measurement.Label=id;
                int calls=0;
                MoveResult result=default;
                var r=actor.TryStart(MoveRequest.To(target),v=>{calls++; result=v;});
                if(r.Status!=StartStatus.Accepted)throw new InvalidOperationException(id+" start "+r.Status);
                float prev=-1, switchAt=-1;
                int changes=0;
                while(calls==0 && Time.time-testStart<12)
                {
                    float t=Time.time-testStart;
                    Observe(cam,obj.transform,i==4 || i==7,i<2 && t>.9f && t<1.55f);
                    var info=a.GetCurrentAnimatorStateInfo(0);
                    if(i>=2 && info.IsName("Base Layer.Forward"))
                    {
                        float phase=info.normalizedTime;
                        // Walking has no double flight. Switch its low swing separately
                        // and verify actual flight on the return from a full run.
                        float cue=triggers[trigger];
                        if(changes==1)cue=Mathf.Repeat((trigger==0?.920f:trigger==1?.420f:.14f)-actor.motor.Profile.runOffset,1);
                        if(changes<2 && prev>=0 && phase>=.45f && phase-switchAt>.62f && NpcGaitPlanner.Passed(prev,phase,cue))
                        {
                            actor.testPace=changes==0?source.run:source.walk;
                            switchAt=phase;
                            measurement.Label=id+"-"+(trigger==2 && changes==1?"Air":labels[trigger])+(changes==0?"-up":"-down");
                            Debug.Log($"D14 SWITCH {measurement.Label} frame={Time.frameCount} phase={phase:F4} gait={a.GetFloat("Gait"):F3}");
                            changes++;
                        }
                        prev=phase;
                    }
                    yield return null;
                }
                for(int j=0;j<14;j++)yield return null;
                measurement.End();
                Debug.Log($"D14 STRAIGHT {id} calls={calls} result={result.Outcome}/{result.Reason} end={actor.transform.position:F3} switches={changes} delta={Time.time-testStart:F3}");
                if(calls!=1 || result.Outcome!=MoveOutcome.Succeeded || (i>=2 && changes!=2))throw new InvalidOperationException(id+" incomplete");
                Object.Destroy(obj);
                yield return null;
            }
        }


        public static void TestS2()
        {
            Assemble();
            StartTest("S2");
        }
        static IEnumerator<object> FixedTrials(TownNpcDriver host)
        {
            var cam=host.walker.view;
            var home=host.home.position;
            var rig=Load<GameObject>(Rig);
            host.actor.gameObject.SetActive(false);
            QualitySettings.vSyncCount=0;
            Time.captureFramerate=60;
            int failures=0;
            var goals=new[]{
                ("T03-near",host.near.position,host.near.eulerAngles.y,false),
                ("T03-two",home+Vector3.right*2,150f,false),
                ("T03-turn",home,60f,false),
                ("T04-point",home+Vector3.right*2,150f,true),
                ("T04-align",home,-60f,true),
                ("T04-side",home+Vector3.right*.38f,0f,true),
                ("T05-left",home,-90f,false),
                ("T05-back",home,180f,false)
            };
            foreach(var (label,target,yaw,precise) in goals)
            {
                var obj=Object.Instantiate(rig,home,host.home.rotation);
                var actor=obj.GetComponent<NpcLocomotion>();
                obj.GetComponent<NavMeshAgent>().enabled=true;
                yield return null;
                Observe(cam,obj.transform);
                measurement.Begin(actor.motor,cam,Output+label,CaptureFrames);
                measurement.Label=label;
                int calls=0;
                MoveResult result=default;
                float started=Time.time;
                var reply=actor.TryStart(MoveRequest.To(target,yaw,precise?MoveQuality.Precise:MoveQuality.Normal),r=>{calls++;result=r;});
                var prev=MovePhase.Faulted;
                while(calls==0 && reply.Status==StartStatus.Accepted && Time.time-started<28)
                {
                    if(prev!=actor.Current.Phase)
                    {
                        prev=actor.Current.Phase;
                        Debug.Log($"D14 MOVE {label} dt={Time.time-started:F3} phase={prev} pos={obj.transform.position:F3} yaw={obj.transform.eulerAngles.y:F2} d={actor.Current.Remaining:F4}");
                    }
                    Observe(cam,obj.transform);
                    yield return null;
                }
                for(int j=0;j<25;j++)yield return null;
                float distance=NpcGaitPlanner.Distance(obj.transform.position,target);
                float angle=Mathf.Abs(Mathf.DeltaAngle(obj.transform.eulerAngles.y,yaw));
                bool ok=calls==1 && result.Outcome==MoveOutcome.Succeeded &&
                    distance<=(precise?.03f:.10f) && angle<=(precise?2:5);
                Debug.Log($"D14 FIXED {label} ok={ok} reply={reply.Status} calls={calls} result={result.Outcome}/{result.Reason} d={distance:F5} angle={angle:F3} sec={Time.time-started:F2}");
                if(!ok)failures++;
                measurement.End(); Object.Destroy(obj);
                yield return null;
            }
            var redirect=Redirect(host);
            while(redirect.MoveNext())yield return redirect.Current;
            var abnormal=Abnormal(host);
            while(abnormal.MoveNext())yield return abnormal.Current;
            if(failures!=0)throw new InvalidOperationException("Fixed failures "+failures);
        }

        // S2 fixed-point subset. T12's stationary Follow case belongs to S4.
        static IEnumerator<object> Abnormal(TownNpcDriver host)
        {
            var cam = host.walker.view;
            var rig = Load<GameObject>(Rig);
            var start = host.home.position;
            var goal = host.near.position;
            var forward = Vector3.ProjectOnPlane(goal - start, Vector3.up).normalized;
            var original = host.actor.gameObject;
            bool wasActive = original.activeSelf;
            MoveHandle previousInstance = null;
            string[] cases = { "T12-handoff", "T12-old-instance", "T13-arrival-cancel", "T13-rest-cancel",
                "T13-unreachable", "T13-path-lost", "T13-blocked", "T13-released", "T13-stalled", "T13-disable" };
            var failures = new List<string>();

            IEnumerator<object> Probe(string id)
            {
                var obj = Object.Instantiate(rig, start, host.home.rotation);
                GameObject wall = null;
                Animator animator = null;
                float initialRate = 1;
                bool closing = false;
                try
                {
                    var actor = obj.GetComponent<NpcLocomotion>();
                    var agent = obj.GetComponent<NavMeshAgent>();
                    animator = actor.motor.GetComponent<Animator>();
                    initialRate = animator.speed;
                    agent.enabled = true;
                    yield return null;
                    Observe(cam, actor.transform);
                    measurement.Begin(actor.motor, cam, Output + id, CaptureFrames);
                    measurement.Label = id;
                    void Check(bool ok, string why)
                    {
                        if (!ok) throw new InvalidOperationException(why);
                    }
                    int calls = 0, nextCalls = 0, rejectedCalls = 0;
                    bool firstReturned = false, nextReturned = false, early = false;
                    StartReply second = default, disabledRetry = default;
                    MoveResult result = default, nextResult = default;
                    CancelReply stale = default;
                    void Next()
                    {
                        second = actor.TryStart(MoveRequest.To(actor.transform.position), value => {
                            early |= !nextReturned;
                            nextCalls++;
                            nextResult = value;
                        });
                        nextReturned = true;
                        stale = actor.Cancel(result.Handle);
                    }
                    void Reject(MoveRequest request, StartStatus expected)
                    {
                        long before = actor.Current.RequestId;
                        var r = actor.TryStart(request, _ => rejectedCalls++);
                        Check(r.Status == expected && r.Handle == null && before == actor.Current.RequestId,
                            $"expected {expected}, got {r.Status} current={actor.Current.RequestId}");
                    }
                    Check(actor.Navigation.Ready && actor.Current.Mode == MoveMode.None, "fixture not ready");
                    if (id == "T13-unreachable")
                    {
                        Reject(MoveRequest.To(start + Vector3.up * 8), StartStatus.Unreachable);
                        Reject(MoveRequest.To(new Vector3(float.NaN, 0, 0)), StartStatus.Invalid);
                    }

                    bool stationary = id == "T13-arrival-cancel" || id == "T12-old-instance" || id == "T13-unreachable";
                    var first = actor.TryStart(MoveRequest.To(stationary ? start : goal), value => {
                        early |= !firstReturned;
                        result = value;
                        if (++calls != 1 || closing) return;
                        if (id == "T12-handoff") Next();
                        if (id == "T13-disable")
                            disabledRetry = actor.TryStart(MoveRequest.To(start), _ => rejectedCalls++);
                    });
                    firstReturned = true;
                    Check(first.Status == StartStatus.Accepted && first.Handle != null && first.RequestId > 0 &&
                        actor.Current.RequestId == first.RequestId && !early, "start " + first.Status);
                    if (id == "T12-handoff")
                    {
                        previousInstance = first.Handle;
                        Reject(MoveRequest.To(start), StartStatus.Busy);
                    }
                    if (id == "T12-old-instance")
                    {
                        Check(previousInstance != null && previousInstance != first.Handle &&
                            actor.Cancel(previousInstance) == CancelReply.NotCurrent &&
                            actor.Current.RequestId == first.RequestId, "foreign handle affected active request");
                        Debug.Log($"D14 TEST {id} old={previousInstance.RequestId} current={first.RequestId}");
                    }
                    float started = Time.time;
                    while (!stationary && (actor.Current.Phase != MovePhase.Moving ||
                        Vector3.Dot(actor.transform.position - start, forward) < .45f))
                    {
                        Check(calls == 0 && Time.time - started < 6, "did not reach straight motion");
                        Observe(cam, actor.transform);
                        yield return null;
                    }
                    if (id == "T13-rest-cancel")
                    {
                        // Wait for the actual return to idle inside the arrival radius,
                        // before success is committed. Do not predict the callback frame.
                        while (Vector3.ProjectOnPlane(actor.transform.position - goal, Vector3.up).magnitude > .10f ||
                            actor.Current.Speed > .05f || animator.IsInTransition(0) ||
                            !animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Idle"))
                        {
                            Check(calls == 0 && Time.time - started < 13, "no uncommitted arrival window");
                            Observe(cam, actor.transform);
                            yield return null;
                        }
                        Check(calls == 0, "already ended before rest cancellation");
                    }

                    var at = actor.transform.position;
                    float injected = Time.time;
                    int injectedFrame = Time.frameCount;
                    MoveOutcome expected = MoveOutcome.Failed;
                    MoveReason reason = MoveReason.None;
                    switch (id)
                    {
                        case "T12-handoff":
                        case "T13-arrival-cancel":
                        case "T13-rest-cancel":
                            expected = MoveOutcome.Cancelled;
                            Check(actor.Cancel(first.Handle) == CancelReply.Cancelling &&
                                actor.Cancel(first.Handle) == CancelReply.AlreadyCancelling &&
                                actor.Current.CancelPending, "cancel acknowledgement");
                            Reject(MoveRequest.To(goal), StartStatus.Busy);
                            break;
                        case "T13-stalled":
                            animator.speed = 0;
                            reason = MoveReason.AnimationStalled;
                            break;
                        case "T13-released":
                        case "T13-blocked":
                            wall = new GameObject("Temporary D14 capsule obstruction");
                            wall.transform.SetPositionAndRotation(at + forward * .85f + Vector3.up,
                                Quaternion.LookRotation(forward));
                            wall.AddComponent<BoxCollider>().size = new Vector3(3, 2.2f, .12f);
                            Physics.SyncTransforms();
                            if(id=="T13-released")expected=MoveOutcome.Succeeded;
                            else reason = MoveReason.Blocked;
                            break;
                        case "T13-path-lost":
                            Check(agent.hasPath && !agent.isOnOffMeshLink, "no ordinary active path");
                            agent.ResetPath();
                            reason = MoveReason.NoCompletePath;
                            break;
                        case "T13-disable":
                            actor.enabled = false;
                            reason = MoveReason.Disabled;
                            Check(calls == 1 && disabledRetry.Status == StartStatus.NotReady &&
                                disabledRetry.Handle == null, "disable re-entry " + disabledRetry.Status);
                            break;
                        default:
                            expected = MoveOutcome.Succeeded;
                            break;
                    }
                    measurement.Label = id + "-trigger";
                    Debug.Log($"D14 TEST {id} trigger={injectedFrame} pos={at:F3} current={actor.Current.Phase}");
                    float peak = 0;
                    bool busyDuringBrake = false;
                    while (calls == 0)
                    {
                        Check(Time.time - injected < (id=="T13-released"?14:8), "timeout " + actor.Current.Phase);
                        if(wall && wall.activeSelf && Time.time-injected>1.65f)
                        {
                            Check(!animator.IsInTransition(0) &&
                                animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Idle"),
                                "kept walking against obstruction");
                            if(id=="T13-released")
                            {
                                Check(peak<=.85f-.06f-agent.radius+.01f,"advanced through obstruction");
                                wall.SetActive(false);
                                Physics.SyncTransforms();
                            }
                        }
                        if (id == "T12-handoff" && !busyDuringBrake &&
                            (actor.Current.Phase == MovePhase.Braking || actor.Current.Phase == MovePhase.Cancelling))
                        {
                            Reject(MoveRequest.To(goal), StartStatus.Busy);
                            busyDuringBrake = true;
                        }
                        Observe(cam, actor.transform);
                        yield return null;
                        peak = Mathf.Max(peak, Vector3.Dot(actor.transform.position - at, forward));
                    }
                    float latency = Time.time - injected;
                    if (id == "T12-handoff") Check(busyDuringBrake, "no cancellable stop window");
                    Check(result.Handle == first.Handle && result.Outcome == expected && result.Reason == reason,
                        $"expected {expected}/{reason}, got {result.Outcome}/{result.Reason}");
                    if (wall && wall.activeSelf) Check(peak > .2f && peak <= .85f - .06f - agent.radius + .01f, "wall approach peak=" + peak);
                    if (id == "T13-path-lost" || id == "T13-stalled" || id == "T13-disable")
                        Check(Vector3.Distance(at, result.Position) < .005f, "advanced after fault");
                    if (id == "T13-path-lost")
                        Check(Time.frameCount - injectedFrame <= 2, "delayed path failure");
                    if (id == "T13-disable")
                    {
                        Reject(MoveRequest.To(goal), StartStatus.NotReady);
                        yield return null;
                        actor.enabled = true;
                        Next();
                    }
                    bool chained = id == "T12-handoff" || id == "T13-disable";
                    if (chained)
                    {
                        Check(second.Status == StartStatus.Accepted && second.RequestId > first.RequestId &&
                            stale == CancelReply.NotCurrent, $"replacement={second.Status} stale={stale}");
                        float resumed = Time.time;
                        while (nextCalls == 0)
                        {
                            Check(actor.Current.RequestId == second.RequestId && Time.time - resumed < 4,
                                "replacement lost or timed out");
                            Observe(cam, actor.transform);
                            yield return null;
                        }
                        Check(nextResult.Handle == second.Handle && nextResult.Outcome == MoveOutcome.Succeeded,
                            "replacement " + nextResult.Outcome + "/" + nextResult.Reason);
                    }
                    animator.speed = initialRate;
                    for (int j = 0; j < 12; ++j) { Observe(cam, actor.transform); yield return null; }
                    Check(!early && calls == 1 && nextCalls == (chained ? 1 : 0) && rejectedCalls == 0 &&
                        actor.Current.Mode == MoveMode.None && actor.Cancel(first.Handle) == CancelReply.NotCurrent,
                        $"early={early} calls={calls}/{nextCalls} rejectedCallbacks={rejectedCalls} phase={actor.Current.Phase}");
                    Debug.Log($"D14 TEST {id} PASS calls={calls}/{nextCalls} rejected={rejectedCalls} result={result.Outcome}/{result.Reason} seconds={latency:F3} peakX={peak:F4} end={result.Position:F3}");
                }
                finally
                {
                    closing = true;
                    if (animator) animator.speed = initialRate;
                    if (wall) Object.Destroy(wall);
                    Object.Destroy(obj);
                    measurement.End();
                }
            }

            original.SetActive(false);
            try
            {
                foreach (var id in cases)
                {
                    using (var test = Probe(id))
                    {
                        double deadline = EditorApplication.timeSinceStartup + 60;
                        while (true)
                        {
                            bool more;
                            try
                            {
                                if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException(id);
                                more = test.MoveNext();
                            }
                            catch (Exception ex)
                            {
                                failures.Add(id);
                                Debug.Log($"D14 TEST {id} FAIL {ex.GetType().Name} {ex.Message}");
                                break;
                            }
                            if (!more) break;
                            yield return test.Current;
                        }
                    }
                    yield return null; // Deferred destruction before the next same-position instance.
                }
            }
            finally { original.SetActive(wasActive); }
            Debug.Log($"D14 TEST S2 fixed-point abnormal cases={cases.Length} failed={failures.Count} {string.Join(",", failures)}");
            if (failures.Count != 0) throw new InvalidOperationException("D14 S2 failed " + string.Join(",", failures));
        }


        static IEnumerator<object> Redirect(TownNpcDriver host)
        {
            var rig=Load<GameObject>(Rig);
            var obj=Object.Instantiate(rig,host.home.position,host.home.rotation);
            var actor=obj.GetComponent<NpcLocomotion>();
            var cam=host.walker.view;
            obj.GetComponent<NavMeshAgent>().enabled=true;
            yield return null;
            Observe(cam,obj.transform);
            measurement.Begin(actor.motor,cam,Output+"T05-reverse",CaptureFrames);
            measurement.Label="turn-left";
            float start=Time.time;
            int calls=0;
            MoveResult a=default,b=default;
            var first=actor.TryStart(MoveRequest.To(host.home.position,-90),r=>{
                a=r;calls++;
                measurement.Label="turn-right";
                var next=actor.TryStart(MoveRequest.To(host.home.position,65),s=>{b=s;calls++;});
                Debug.Log($"D14 TEST reverse next={next.Status} yaw={obj.transform.eulerAngles.y:F3}");
            });
            bool requested=false;
            while(calls<2 && Time.time-start<10)
            {
                if(!requested && Mathf.Abs(Mathf.DeltaAngle(0,obj.transform.eulerAngles.y))>=32)
                {
                    requested=actor.Cancel(first.Handle)==CancelReply.Cancelling;
                    Debug.Log($"D14 TEST reverse cancel={requested} yaw={obj.transform.eulerAngles.y:F3}");
                }
                Observe(cam,obj.transform);
                yield return null;
            }
            for(int i=0;i<18;i++)yield return null;
            measurement.End();
            bool ok=requested && calls==2 && a.Outcome==MoveOutcome.Cancelled && b.Outcome==MoveOutcome.Succeeded &&
                Mathf.Abs(Mathf.DeltaAngle(65,obj.transform.eulerAngles.y))<=5;
            Debug.Log($"D14 TEST T05-reverse ok={ok} calls={calls} yaw={obj.transform.eulerAngles.y:F3}");
            Object.Destroy(obj);
            yield return null;
            if(!ok)throw new InvalidOperationException("Direction reversal incomplete");
        }


        public static void TestS3()
        {
            Assemble();
            StartTest("S3");
        }
        static void VerifyClock()
        {
            if(TownNpcDriver.ClockStep(76,84,.016) || TownNpcDriver.ClockStep(76,75,.016) ||
               TownNpcDriver.ClockStep(76,76,.016) || !TownNpcDriver.ClockStep(179.99,.01,.02) ||
               TownNpcDriver.ClockStep(28,28.214,.004) || !TownNpcDriver.ClockStep(28,28.214,.214) ||
               !TownNpcDriver.ClockStep(28,28.51,.51) ||
               !TownNpcDriver.ClockStep(28,28.7188466,.7188466) ||
               TownNpcDriver.ClockStep(28,28.7188466,.016) ||
               TownNpcDriver.ClockStep(28,28.7188466,180.7188466) ||
               TownNpcDriver.EnoughTime(24.9,8.4f,false) || TownNpcDriver.EnoughTime(171,8.4f,false) ||
               !TownNpcDriver.EnoughTime(25,8.4f,false))
                throw new InvalidOperationException("T07 clock calculation");
            foreach(int hz in new[]{30,60,120})
            {
                double dt=1d/hz;
                foreach(double rate in new[]{.1,2,10})
                    if(TownNpcDriver.ClockStep(42,42+rate*dt,dt))
                        throw new InvalidOperationException($"T07 missed {rate}x at {hz} Hz");
                double skew=0;
                for(int i=0;i<hz*10;i++)
                    if(!TownNpcDriver.ClockStep(42,42+dt+(i%2==0?.0005:-.0005),dt,ref skew))
                        throw new InvalidOperationException("T07 matched jitter");
                foreach(double drift in new[]{.97,1.03})
                {
                    bool continuous=true;
                    for(int i=0;i<hz && continuous;i++)
                        continuous=TownNpcDriver.ClockStep(42,42+dt*drift,dt,ref skew);
                    if(continuous || skew!=0)throw new InvalidOperationException($"T07 drift {drift} at {hz} Hz");
                }
            }
            Debug.Log("D14 TEST T07 clock 30 60 120 Hz rates 0.1 2 10 drift 0.97 1.03 jitter wrap hitch and budget OK");
        }

        static IEnumerator<object> CrossTrials(TownNpcDriver host)
        {
            var actor=host.actor;
            var cam=host.walker.view;
            var stops=new[]{host.far,host.near,host.far};
            bool failed=false;
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=60;
            measurement.CaptureFps=10;
            for(int i=0;i<stops.Length;i++)
            {
                var target=stops[i];
                string name="T06-"+i;
                measurement.Begin(actor.motor,cam,Output+name,CaptureFrames);
                int calls=0;
                MoveResult outcome=default;
                var reply=actor.TryStart(MoveRequest.To(target.position,target.eulerAngles.y),r=>{calls++;outcome=r;});
                var deadline=EditorApplication.timeSinceStartup+136;
                var phase=MovePhase.Faulted;
                bool entered=false,waiting=false;
                float next=0;
                while(reply.Status==StartStatus.Accepted && calls==0 && EditorApplication.timeSinceStartup<deadline)
                {
                    var s=actor.Current; var pos=actor.transform.position;
                    measurement.Label=name+"-"+host.Seconds.ToString("F3",System.Globalization.CultureInfo.InvariantCulture);
                    if(s.Phase!=phase || Time.time>next)
                    {
                        next=Time.time+2;phase=s.Phase;
                        Debug.Log($"D14 CROSS {i} clock={host.Seconds:F3} {phase} pos={pos:F3} yaw={actor.transform.eulerAngles.y:F1} d={s.Remaining:F2} v={s.Speed:F2} corner={actor.Navigation.CornerDistance:F2}/{actor.Navigation.CornerAngle:F2} permitted={host.Window(8.4f,false)} ready={actor.Navigation.ClearCorridor(host.southWait.position,host.northWait.position)}");
                    }
                    if(s.Crossing)entered=true;
                    if(s.Phase==MovePhase.WaitingForCrossing)waiting=true;
                    if(Mathf.Abs(pos.z+5)<4.8f && Mathf.Abs(pos.x+20)<3)
                    {
                        var point=new Vector3(-20,.7f,-5);
                        var eye=new Vector3(-14.8f,5,-3);
                        cam.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(point-eye));
                    }
                    else Observe(cam,actor.transform);
                    yield return null;
                }
                measurement.End();
                float d=NpcGaitPlanner.Distance(actor.transform.position,target.position);
                bool ok=calls==1 && entered && waiting && outcome.Outcome==MoveOutcome.Succeeded && d<=.1f && outcome.AngleError<=5;
                Debug.Log($"D14 RESULT {name} ok={ok} start={reply.Status} calls={calls} outcome={outcome.Outcome}/{outcome.Reason} pos={actor.transform.position:F3} d={d:F4} angle={outcome.AngleError} waited={waiting} crossed={entered}");
                if(!ok){failed=true;break;}
            }
            measurement.CaptureFps=12;
            var faults=RailFaults(host);
            while(faults.MoveNext())yield return faults.Current;
            if(failed)throw new InvalidOperationException("T06 route incomplete");
        }

        // Natural station time. Target loss is a Follow case. A clock discontinuity
        // needs a separate injected clock reader, never a seek on the real director.
        public static void TestRailFaults() => StartTest("S3Faults");

        static IEnumerator<object> RailFaults(TownNpcDriver host)
        {
            VerifyClock();
            if (Run.StartsWith("S3Faults-"))
            {
                if(Time.captureFramerate!=0 || host.Seconds>15)throw new InvalidOperationException("fresh clock required");
                Application.targetFrameRate=60;
                measurement.CaptureFps=4;
                measurement.CaptureWidth=480;
            }
            const string hitch = "T07-render-hitch", cancel = "T07-cancel", blocked = "T07-exit-blocked";
            const string emergency = "T07-disable", downstream = "T07-downstream";
            const string pause = "T07-pause", stopped = "T07-track-animator";
            var cases = new[] { cancel, hitch, blocked, emergency, downstream, pause, stopped };
            var failures = new List<string>();
            var original = host.actor;
            bool restoreActive = original.gameObject.activeSelf;
            var cam = host.walker.view;
            var rig = Load<GameObject>(Rig);
            var south = host.southWait.position;
            var north = host.northWait.position;
            var target = host.far.position;
            var deck = GameObject.Find("CrossingDeck").GetComponent<Collider>().bounds;
            void Check(bool condition, string message)
            {
                if (!condition) throw new InvalidOperationException(message);
            }

            IEnumerator<object> Probe(string id)
            {
                var obj = Object.Instantiate(rig, south, Quaternion.identity);
                GameObject obstacle = null;
                bool disposing = false;
                try
                {
                    var actor = obj.GetComponent<NpcLocomotion>();
                    host.actor = actor;
                    actor.CrossingGate = host;
                    var agent = obj.GetComponent<NavMeshAgent>();
                    agent.enabled = true;
                    actor.enabled = true;
                    yield return null;
                    Check(actor.Navigation.Ready && actor.Current.Mode == MoveMode.None, "fixture not ready");
                    float clearZ = deck.max.z + agent.radius;
                    var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
                    Observe(cam, actor.transform);
                    // The no-graphics timing run still records every evaluated frame.
                    measurement.Begin(actor.motor, cam, Output + id, CaptureFrames);
                    measurement.Label = id + "-approach";
                    int calls = 0, unexpected = 0, terminalFrame = -1;
                    bool returned = false, early = false, sawWait = false;
                    MoveResult terminal = default;
                    StartReply retry = default;
                    double terminalClock = 0;
                    var accepted = actor.TryStart(MoveRequest.To(target), result => {
                        if (++calls != 1 || disposing) return;
                        early = !returned;
                        terminal = result;
                        terminalClock = host.clock.time;
                        terminalFrame = Time.frameCount;
                        if (id == blocked || id == emergency || id == pause || id == stopped)
                            retry = actor.TryStart(MoveRequest.To(target), _ => unexpected++);
                    });
                    returned = true;
                    Check(accepted.Status == StartStatus.Accepted && accepted.Handle != null, "start " + accepted.Status);
                    double deadline = EditorApplication.timeSinceStartup + 90;
                    while (!actor.Current.Crossing || actor.transform.position.z < -6.5f)
                    {
                        Check(calls == 0, $"premature end {terminal.Outcome}/{terminal.Reason}");
                        Check(EditorApplication.timeSinceStartup < deadline, "no admitted crossing " + actor.Current.Phase);
                        sawWait |= actor.Current.Phase == MovePhase.WaitingForCrossing;
                        Observe(cam, actor.transform);
                        yield return null;
                    }
                    var at = actor.transform.position;
                    Check(at.z < -3.5f && Mathf.Abs(at.x - south.x) < 1.75f && calls == 0,
                        "missed injection position " + at.ToString("F3"));
                    Check(actor.Current.RequestId == accepted.RequestId && host.IsHazard(at) &&
                        host.Window(Vector3.Distance(at, north), true) && actor.Navigation.ClearCorridor(at, north),
                        "exit was not open before injection");
                    int injected = Time.frameCount;
                    measurement.Label = id + "-in-track";
                    Debug.Log($"D14 TEST {id} trigger={injected} clock={host.clock.time:F3} waited={sawWait} root={at:F3} clearZ={clearZ:F3}");

                    bool holeVerified = false, sawHitch = false;
                    bool requestedCancel = id == cancel || id == hitch;
                    float wallLimit = float.PositiveInfinity;
                    if (requestedCancel)
                    {
                        Check(actor.Cancel(accepted.Handle) == CancelReply.Cancelling &&
                            actor.Current.CancelPending && calls == 0, "cancel did not defer");
                        // Offline trial only. A real long frame, no manipulation of railway time.
                        if (id == hitch) System.Threading.Thread.Sleep(650);
                    }
                    else if (id == blocked)
                    {
                        obstacle = new GameObject("D14 temporary physical exit obstruction");
                        obstacle.transform.position = new Vector3(-20, 1.2f, -2.5f);
                        var box = obstacle.AddComponent<BoxCollider>();
                        box.size = new Vector3(5, 2.5f, .2f);
                        Physics.SyncTransforms();
                        wallLimit = box.bounds.min.z - agent.radius;
                        Check(wallLimit > at.z && wallLimit < clearZ && !actor.Navigation.ClearCorridor(at, north),
                            "invalid exit obstruction");
                    }
                    else if (id == pause)Time.timeScale=0;
                    else if (id == stopped)actor.motor.Animator.speed=0;
                    else if (id == emergency)
                    {
                        actor.enabled = false;
                        Check(calls == 1 && terminalFrame == injected, "emergency disable was not immediate");
                    }
                    else
                    {
                        // Only the remote destination is removed from the walkable surface.
                        // Leave the live agent path, the crossing and the exit untouched.
                        Check(actor.Navigation.CanReach(target, .10f), "destination unavailable before carving");
                        obstacle = new GameObject("D14 temporary far stand closure");
                        obstacle.transform.position = target + Vector3.up;
                        var carve = obstacle.AddComponent<NavMeshObstacle>();
                        carve.shape = NavMeshObstacleShape.Box;
                        carve.size = new Vector3(2, 2.4f, 2);
                        carve.carveOnlyStationary = false;
                        carve.carving = true;
                    }
                    if (id != emergency)
                    {
                        var busy = actor.TryStart(MoveRequest.To(target), _ => unexpected++);
                        Check(busy.Status == StartStatus.Busy && busy.Handle == null &&
                            actor.Current.RequestId == accepted.RequestId, "crossing replacement " + busy.Status);
                    }

                    float peakZ = at.z;
                    deadline = EditorApplication.timeSinceStartup + 22;
                    while (calls == 0)
                    {
                        Check(EditorApplication.timeSinceStartup < deadline, "no terminal " + actor.Current.Phase);
                        float z = actor.transform.position.z;
                        if (z < clearZ)
                        {
                            Check(actor.Current.Crossing && z >= at.z - .05f, "lost locked exit segment");
                            if (id == downstream && !holeVerified &&
                                !NavMesh.SamplePosition(target, out _, .22f, filter))
                            {
                                Check(!actor.Navigation.CanReach(target, .10f) &&
                                    actor.Navigation.ClearCorridor(actor.transform.position, north), "hole not isolated to downstream");
                                holeVerified = true;
                                Debug.Log($"D14 TEST {id} targetRemoved exitReachable frame={Time.frameCount} z={z:F3}");
                            }
                        }
                        Observe(cam, actor.transform);
                        yield return null;
                        if (id == hitch && Time.unscaledDeltaTime >= .5f && actor.Current.Crossing)
                        {
                            sawHitch = true;
                            Debug.Log($"D14 TEST {id} unscaled={Time.unscaledDeltaTime:F3} dt={Time.deltaTime:F3} rail={host.Seconds:F3}");
                        }
                        peakZ = Mathf.Max(peakZ, actor.transform.position.z);
                    }
                    measurement.Label = id + "-terminal";
                    Debug.Log($"D14 TEST {id} terminal={terminalFrame} clock={terminalClock:F3} result={terminal.Outcome}/{terminal.Reason} pos={terminal.Position:F3} peakZ={peakZ:F3} phase={actor.Current.Phase}");
                    Check(!early && terminal.Handle == accepted.Handle && terminal.Outcome ==
                        (requestedCancel ? MoveOutcome.Cancelled : MoveOutcome.Failed), "unexpected terminal");
                    Check(id != hitch || sawHitch, "did not observe a real long frame on the track");
                    if (requestedCancel || id == downstream)
                    {
                        Check(terminal.Position.z >= clearZ && host.Cleared(terminal.Position, north),
                            "settled before north exit");
                        Check(requestedCancel ? terminal.Reason == MoveReason.None :
                            holeVerified && terminal.Reason == MoveReason.NoCompletePath, "deferred reason or hole invalid");
                    }
                    else
                    {
                        Check(retry.Status == StartStatus.NotReady && retry.Handle == null,
                            "callback re-entry " + retry.Status);
                        if (id == blocked || id == pause || id == stopped)
                        {
                            Check(terminal.Reason == MoveReason.CrossingBlocked && actor.Current.Phase == MovePhase.Faulted &&
                                peakZ <= wallLimit + .01f, "fault state or capsule limit " + wallLimit);
                            if(obstacle)obstacle.SetActive(false);
                            Physics.SyncTransforms();
                        }
                        else
                        {
                            Check(terminal.Reason == MoveReason.Disabled &&
                                Vector3.Distance(terminal.Position, at) < .005f, "emergency advanced");
                            actor.enabled = true;
                            yield return null;
                            Check(actor.Navigation.Ready && actor.Current.Phase == MovePhase.Faulted &&
                                host.IsHazard(actor.transform.position) && !actor.RecoverAfterInspection(),
                                "unsafe recovery on the track");
                            var follow = actor.TryStart(MoveRequest.Follow(host.walker.transform), _ => unexpected++);
                            Check(follow.Status == StartStatus.NotReady && follow.Handle == null,
                                "on-track follow after re-enable " + follow.Status);
                            Debug.Log($"D14 TEST {id} reenabled phase={actor.Current.Phase} follow={follow.Status} recovery=false");
                        }
                    }
                    for (int i = 0; i < 12; ++i) { Observe(cam, actor.transform); yield return null; }
                    Check(Vector3.Distance(actor.transform.position, terminal.Position) < .01f, "post-terminal movement");
                    if (id == blocked || id == emergency || id == pause || id == stopped)
                    {
                        if (id == blocked) Check(actor.Current.Phase == MovePhase.Faulted, "wall removal unlocked fault");
                        var rejected = actor.TryStart(MoveRequest.To(target), _ => unexpected++);
                        Check(rejected.Status == StartStatus.NotReady && rejected.Handle == null,
                            "lock did not reject: " + rejected.Status);
                        actor.enabled = false;
                        yield return null;
                    }
                    Check(calls == 1 && unexpected == 0 &&
                        actor.Cancel(accepted.Handle) == CancelReply.NotCurrent, $"callbacks={calls}/{unexpected}");
                    Debug.Log($"D14 TEST {id} PASS calls={calls} rejectedCallbacks={unexpected}");
                }
                finally
                {
                    if(id==pause)Time.timeScale=1;
                    disposing = true;
                    if (obstacle) { obstacle.SetActive(false); Object.Destroy(obstacle); }
                    obj.SetActive(false);
                    host.actor = original;
                    Object.Destroy(obj);
                    measurement.End();
                }
            }

            original.gameObject.SetActive(false);
            try
            {
                foreach (var id in cases)
                {
                    using (var test = Probe(id))
                    {
                        while (true)
                        {
                            bool more;
                            try { more = test.MoveNext(); }
                            catch (Exception ex)
                            {
                                failures.Add(id);
                                Debug.Log($"D14 TEST {id} FAIL {ex.GetType().Name} {ex.Message}");
                                break;
                            }
                            if (!more) break;
                            yield return test.Current;
                        }
                    }
                    // Allow deferred destruction and removal of any temporary carve.
                    yield return null;
                    yield return null;
                }
            }
            finally
            {
                host.actor = original;
                original.gameObject.SetActive(restoreActive);
            }
            Debug.Log($"D14 TEST T07 fixed-point cases={cases.Length} failed={failures.Count} {string.Join(",",failures)}");
            if (failures.Count != 0) throw new InvalidOperationException("T07 failed " + string.Join(",", failures));
        }

        public static void TestNarrow() => StartTest("S4View");

        public static void TestS4()
        {
            Assemble();
            StartTest("S4");
        }

        static IEnumerator<object> FollowTrials(TownNpcDriver host)
        {
            var walker=host.walker;
            var body=walker.GetComponent<CharacterController>();
            var original=host.actor;
            var rig=Load<GameObject>(Rig);
            bool active=original.gameObject.activeSelf;
            var simRate=Time.captureFramerate;
            int sync=QualitySettings.vSyncCount;
            float captureRate=measurement.CaptureFps;
            var failures=new List<string>();
            var inv=System.Globalization.CultureInfo.InvariantCulture;
            Vector3 start=default, f=Vector3.right, right=Vector3.back;
            float runLength=0;
            Vector3? firstMeeting=null;
            float Flat(Vector3 v) => Mathf.Sqrt(v.x*v.x+v.z*v.z);
            void Check(bool ok,string why) { if(!ok)throw new InvalidOperationException(why); }
            string N(float n) => n.ToString("R",inv);

            // Look for a real, level, walkable strip. No edits to the baked mesh or train clock.
            bool Lane(Vector3 origin,Vector3 heading,float length)
            {
                var side=Vector3.Cross(Vector3.up,heading);
                if(!NavMesh.SamplePosition(origin,out var center,.45f,NavMesh.AllAreas))return false;
                origin.y=center.position.y;
                var a=origin-heading*3.6f;
                var b=origin+heading*length;
                if(host.IsHazard(a) || host.IsHazard(b) ||
                    host.Split(a,b,out _,out _))return false;
                foreach(float offset in new[]{0f,-.94f,.94f})
                {
                    var left=a+side*offset;
                    var end=b+side*offset;
                    if(!NavMesh.SamplePosition(left,out var p,.12f,NavMesh.AllAreas) ||
                       !NavMesh.SamplePosition(end,out var q,.12f,NavMesh.AllAreas) ||
                       NavMesh.Raycast(p.position,q.position,out _,NavMesh.AllAreas))return false;
                }
                if(Physics.CheckBox((a+b)*.5f+Vector3.up*1.04f,new Vector3(1.14f,.78f,(length+3.6f)*.5f),
                    Quaternion.LookRotation(heading),Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))return false;
                start=origin; f=heading; right=side; runLength=length;
                return true;
            }
            bool Layout()
            {
                foreach(float len in new[]{21f,17f,12f})
                {
                    foreach(float dz in new[]{0f,1f,2f,-1f,-2f})
                        if(Lane(new Vector3(-15,host.home.position.y,host.home.position.z+dz),Vector3.right,len))return true;
                    foreach(var axis in new[]{Vector3.right,Vector3.forward})
                    for(int z=2;z<=40;z+=2)
                    for(int x=-32;x<=20;x+=2)
                        if(Lane(new Vector3(x,.12f,z),axis,len))return true;
                }
                return false;
            }

            IEnumerator<object> Trial(string id)
            {
                bool rest=id=="T08-rest", edge=id=="T08-boundary", pace=id=="T09-pace", gap=id=="T09-gap";
                bool narrow=id=="T09-narrow", stop=id=="T10-stop", behind=id=="T10-behind";
                bool front=id=="T10-front" || id=="T10-camera", cameraTurn=id=="T10-camera";
                bool shortLook=id=="T11-brief", longLook=id=="T11-sustained", occluded=id=="T11-wall";
                bool small=id=="T11-small", pass=id=="T11-pass", handoff=id=="T12-follow";
                bool stall=id=="T13-follow-stalled", disable=id=="T13-follow-disable", reset=id=="T14-lifecycle";
                bool walking=edge || pace || gap || narrow || stop;
                float initial=gap?4.8f:front?4:behind?3:stall||disable?3.5f:edge?2.5f:1.6f;
                float angle=small?40:shortLook||longLook||occluded?55:0;
                Vector3 origin=start;
                if(reset)
                {
                    // Keep R on the same side of the railway. The flying view may go anywhere.
                    var spawn=walker.spawn.position-f*1.6f;
                    Check(NavMesh.SamplePosition(spawn,out var nav,1,NavMesh.AllAreas) &&
                          !host.IsHazard(nav.position),"T14 spawn has no local standing point");
                    origin=nav.position;
                }
                var rotation=Quaternion.AngleAxis(-angle,Vector3.up)*Quaternion.LookRotation(f);
                var walls=new List<GameObject>();
                GameObject npc=null, observation=null, curtain=null;
                Animator animator=null;
                float originalRate=1;
                bool disposing=false;
                var folder=Output+id;
                Debug.Log("D14 FOLLOW BEGIN "+id);
                GameObject Wall(Vector3 center,Vector3 size,bool carve)
                {
                    var g=GameObject.CreatePrimitive(PrimitiveType.Cube);
                    walls.Add(g);
                    g.name="D14 local test "+id;
                    g.transform.SetPositionAndRotation(center+Vector3.up,Quaternion.LookRotation(f));
                    g.transform.localScale=size;
                    if(carve)
                    {
                        var obstacle=g.AddComponent<NavMeshObstacle>();
                        obstacle.shape=NavMeshObstacleShape.Box;
                        obstacle.center=Vector3.zero; obstacle.size=Vector3.one;
                        obstacle.carving=true; obstacle.carvingTimeToStationary=.05f;
                    }
                    return g;
                }
                try
                {
                    walker.ReturnHome();
                    Check(walker.BeginSimulation() && walker.Simulating,"Walker simulation unavailable");
                    if(narrow)
                        foreach(float s in new[]{-1f,1f})
                            Wall(origin+f*7.5f+right*(s*.75f),new Vector3(.2f,2,6.5f),true);
                    if(occluded || shortLook)
                    {
                        curtain=Wall(origin+f*.8f,new Vector3(2,2,.12f),false);
                        curtain.SetActive(occluded);
                    }
                    npc=Object.Instantiate(rig,origin,rotation);
                    var actor=npc.GetComponent<NpcLocomotion>();
                    host.actor=actor;
                    actor.CrossingGate=host;
                    actor.FollowSource=host;
                    var agent=npc.GetComponent<NavMeshAgent>();
                    agent.enabled=true;
                    animator=actor.motor.GetComponent<Animator>();
                    originalRate=animator.speed;
                    yield return null;
                    Check(actor.Navigation.Ready,"No agent at fixture");
                    var first=npc.transform.position;
                    if(!reset)
                    {
                        body.enabled=false;
                        walker.transform.SetPositionAndRotation(first+f*initial+right*(pass?.92f:0)+Vector3.up*.1f,
                            Quaternion.LookRotation(front || pass || id.StartsWith("T11-") || handoff ? -f:f));
                        body.enabled=true;
                    }
                    Physics.SyncTransforms();
                    for(int j=0;j<15;j++){walker.Walk(Vector2.zero,false,Time.deltaTime); yield return null;}
                    var player0=walker.transform.position;
                    float d0=Flat(player0-first);
                    if(!reset && !pass) Check(Mathf.Abs(d0-initial)<.001f,"layout d="+N(d0));
                    if(edge)Check(d0==2.5f,"not on exact boundary: "+N(d0));
                    if(occluded)Check(Physics.Linecast(first+Vector3.up*1.4f,player0+Vector3.up*1.4f,
                        out var obstruction) && obstruction.collider.gameObject==curtain,"curtain not blocking sight");

                    // Never move the player's eye camera to frame the NPC. Use the real first
                    // person view for static meetings and the original view controls for T14.
                    var cam=walker.view;
                    if(walking || behind || stall || disable || pass || reset)
                    {
                        observation=new GameObject("D14 follow observation");
                        cam=observation.AddComponent<Camera>();
                        cam.CopyFrom(walker.view); cam.enabled=false;
                        Observe(cam,npc.transform);
                    }
                    void FollowCamera()
                    {
                        if(!observation)return;
                        if(!narrow){Observe(cam,npc.transform);return;}
                        var center=npc.transform.position+Vector3.up*.77f;
                        var offset=Vector3.up*1.02f-f*3.25f;
                        cam.transform.SetPositionAndRotation(center+offset,Quaternion.LookRotation(-offset));
                    }
                    FollowCamera();
                    measurement.Begin(actor.motor,cam,folder,CaptureFrames);
                    measurement.Label=id;
                    using var csv=new StreamWriter(Path.Combine(folder,"follow.csv"),false);
                    csv.WriteLine("frame,time,elapsed,step,inputY,shift,simulating,inFlight,history,request,phase,clock,px,py,pz,playerStepXZ,nx,ny,nz,dBefore,dAfter,behind,right,npcTravel,yaw,angleToPlayer,npcSpeed,callbacks,sideOffset,plannedPace,rendezvousExtra,aimX,aimY,aimZ");
                    int calls=0,nextCalls=0,rejected=0;
                    bool returned=false,early=false;
                    MoveResult result=default,secondResult=default;
                    StartReply reply=default,second=default;
                    reply=actor.TryStart(MoveRequest.Follow(walker.transform),r=>{
                        if(disposing)return;
                        early|=!returned;
                        result=r;calls++;
                        if(handoff && r.Outcome==MoveOutcome.Cancelled && r.Handle==reply.Handle)
                            second=actor.TryStart(MoveRequest.To(first),v=>{secondResult=v; nextCalls++;});
                        if(disable)
                            second=actor.TryStart(MoveRequest.To(first),_=>rejected++);
                    });
                    returned=true;
                    Check(reply.Status==StartStatus.Accepted && calls==0,"Follow "+reply.Status);
                    float minD=d0,maxD=d0,total=0,minInside=100,bestTravel=0,afterNear=0;
                    float minWallD=100,maxYaw=0,driftHolding=0;
                    bool issued=false,applied=false,started=false,continued=false,rotated=false;
                    bool enteredNarrow=false,leftNarrow=false,stood=false;
                    int atFlight=-1;
                    var prev=first;
                    var initialYaw=npc.transform.eulerAngles.y;
                    float elapsed=0;
                    // Distances below are fixture inputs. Actual progress comes from Walk.
                    float fastTime=Mathf.Min(3.5f,(runLength-(gap?8f:7.5f))/3.2f);
                    float walkEnd=edge?7.7f:stop?5.6f:pace?2.1f+fastTime+1.6f:gap?fastTime+1.4f:0;
                    float endTime=walking?(narrow?17:walkEnd+4):front?12:behind?9:pass?8:stall||disable?12:
                        rest||small?1.4f:handoff?6:reset?4:4.3f;
                    int lifecycle=0;
                    for(int tick=0; elapsed<endTime && tick<1800; tick++)
                    {
                        float dt=Time.deltaTime;
                        var p=walker.transform.position;
                        var n=npc.transform.position;
                        var state=actor.Current;
                        float d=Flat(p-n);
                        float longitudinal=Vector3.Dot(p-player0,f);
                        float step=Flat(n-prev);
                        total+=step; prev=n;
                        float yaw=npc.transform.eulerAngles.y;
                        float delta=Mathf.Abs(Mathf.DeltaAngle(initialYaw,yaw));
                        maxYaw=Mathf.Max(maxYaw,delta);
                        if(!walker.InFlight){minD=Mathf.Min(minD,d);maxD=Mathf.Max(maxD,d);}
                        started|=Flat(n-first)>.01f;
                        stood|=state.Phase==MovePhase.Holding;
                        if(rest || small || shortLook || occluded || longLook || (edge && elapsed<.6f))
                            driftHolding=Mathf.Max(driftHolding,Flat(n-first));
                        if(edge && elapsed<.6f)Check(d==2.5f && !started,"departed at d=2.5");
                        if((rest || small || shortLook || occluded) && delta>.02f)
                            throw new InvalidOperationException("unexpected yaw "+N(delta));
                        if(longLook && elapsed<.26f)Check(delta<.02f,"early rotation");
                        if(walking && elapsed<walkEnd && step>0)
                        {
                            float error=Mathf.Abs(d-1.6f);
                            if(error<minInside){minInside=error;bestTravel=total;}
                            if(error<.1f && afterNear==0)afterNear=total;
                            if(afterNear>0 && total>afterNear+.3f && d<2.5f)continued=true;
                        }
                        if(!issued && !disable && !stall)
                            Check(calls==0 && state.RequestId==reply.RequestId && state.Mode==MoveMode.Follow,
                                "Follow lost while active "+state.Phase+"/"+result.Reason);

                        string label="hold";
                        bool fast=false;
                        float y=0;
                        if(walking && !narrow && elapsed<walkEnd && (!edge || elapsed>=.6f))
                        {
                            y=1;
                            fast=(pace && elapsed>=2.1f && elapsed<2.1f+fastTime) || (gap && elapsed<fastTime);
                            label=fast?"shift":"walk";
                        }
                        if(narrow)
                        {
                            if(longitudinal>=4.5f && !enteredNarrow)enteredNarrow=true;
                            if(enteredNarrow && !leftNarrow)minWallD=Mathf.Min(minWallD,d);
                            if(longitudinal>=11.2f)leftNarrow=true;
                            if(longitudinal<8.4f && elapsed<5){y=1;fast=true;label="shift-in";}
                            else if(elapsed>=6.5f && longitudinal<Mathf.Min(15,runLength-.8f) && elapsed<14)
                            {y=1;label="walk-out";}
                            else label="brake";
                        }
                        if(pass && elapsed<3.7f){y=1;label="pass";}
                        if(shortLook && elapsed>=.099f && !curtain.activeSelf)
                        {
                            curtain.SetActive(true);Physics.SyncTransforms();
                            Check(Physics.Linecast(n+Vector3.up*1.4f,p+Vector3.up*1.4f,out var hit) &&
                                hit.collider.gameObject==curtain,"brief sight not interrupted");
                        }
                        if(cameraTurn && !rotated && elapsed>=.8f)
                        {
                            walker.transform.Rotate(0,145,0);
                            rotated=true;
                        }
                        if(rotated)label="camera-only";
                        if(handoff && !issued && elapsed>=.65f)
                        {
                            Check(state.Phase==MovePhase.Holding && calls==0,"not holding");
                            Check(actor.TryStart(MoveRequest.To(first),_=>rejected++).Status==StartStatus.Busy,"accepted while holding");
                            Check(actor.Cancel(reply.Handle)==CancelReply.Cancelling,"cancel rejected");
                            issued=true;
                            Check(actor.Cancel(reply.Handle)==CancelReply.AlreadyCancelling &&
                                actor.TryStart(MoveRequest.To(first),_=>rejected++).Status==StartStatus.Busy,"handoff not busy");
                        }
                        if((stall || disable) && !applied && started && state.Phase==MovePhase.Moving)
                        {
                            applied=true;
                            if(stall)animator.speed=0;
                            else actor.enabled=false;
                        }
                        if(applied)label=stall?"pause-animator":"disable";
                        if(reset)
                        {
                            var history=walker.HistoryVersion;
                            if(lifecycle==0 && elapsed>.45f)
                            {
                                Check(!walker.BeginSimulation(),"double input lease");
                                const string injected="T14 simulated exception";
                                try { try { throw new InvalidOperationException(injected); } finally { walker.EndSimulation(); } }
                                catch(InvalidOperationException e) when(e.Message==injected) { }
                                Check(!walker.Simulating && walker.HistoryVersion!=history,"exception restore");
                                Check(walker.BeginSimulation(),"simulation reentry");
                                lifecycle++;
                            }
                            else if(lifecycle==1 && elapsed>.75f)
                            {
                                walker.EndSimulation(); walker.FreeCamera(true);
                                Check(walker.InFlight && !body.enabled && !walker.BeginSimulation(),"flight input lease");
                                var debug=walker.GetComponent<TownFlyDebug>();
                                Check(debug && debug.views.Length>0 && debug.views[0],"missing F4 marker");
                                walker.Frame(debug.views[0]);
                                atFlight=Time.frameCount;lifecycle++;
                            }
                            else if(lifecycle==2)
                            {
                                Check(walker.InFlight && Flat(n-first)<.01f,"pursued flying camera");
                                if(elapsed>1.9f)
                                {
                                    walker.FreeCamera(false);
                                    Check(!walker.InFlight && body.enabled && walker.HistoryVersion!=history,"flight exit");
                                    lifecycle++;
                                }
                            }
                            else if(lifecycle==3 && elapsed>2.35f)
                            {
                                walker.ReturnHome();
                                Check(body.enabled && walker.HistoryVersion!=history &&
                                    Flat(walker.transform.position-walker.spawn.position)<.001f,"R reset");
                                Check(walker.BeginSimulation(),"re-entry after R");
                                lifecycle++;
                            }
                            label="lifecycle-"+lifecycle;
                        }
                        measurement.Label=id+"-"+label;
                        if(walker.Simulating)walker.Walk(new Vector2(0,y),fast,dt);
                        var after=walker.transform.position;
                        float angleToPlayer=Vector3.SignedAngle(npc.transform.forward,Vector3.ProjectOnPlane(after-n,Vector3.up),Vector3.up);
                        var aim=actor.FollowAim;
                        csv.Write(FormattableString.Invariant($"{Time.frameCount},{Time.time:R},{elapsed:R},{label},{y:R},{(fast?1:0)},{(walker.Simulating?1:0)},{(walker.InFlight?1:0)},{walker.HistoryVersion},{state.RequestId},{state.Phase},{host.Seconds:R},{after.x:R},{after.y:R},{after.z:R},{Flat(after-p):R},{n.x:R},{n.y:R},{n.z:R},{d:R},{Flat(after-n):R},{Vector3.Dot(after-n,f):R},{Vector3.Dot(n-after,right):R},{total:R},{yaw:R},{angleToPlayer:R},{state.Speed:R},{calls}"));
                        csv.WriteLine(FormattableString.Invariant($",{actor.SideOffset:R},{actor.PlannedPace:R},{actor.RendezvousExtra:R},{aim.x:R},{aim.y:R},{aim.z:R}"));
                        FollowCamera();
                        elapsed+=dt;
                        yield return null;
                        if((stall||disable) && calls>0 || handoff && nextCalls>0)break;
                    }
                    var end=npc.transform.position;
                    Debug.Log(FormattableString.Invariant($"D14 FOLLOW {id} d0={d0:F4} min={minD:F4} max={maxD:F4} final={Flat(walker.transform.position-end):F4} traveled={total:F4} yawPeak={maxYaw:F2} holding={stood} movingD16Error={minInside:F4} traveledAtClosest={bestTravel:F3} continued={continued} narrow={enteredNarrow}/{leftNarrow} minInLane={minWallD:F3} flightFrame={atFlight} phase={actor.Current.Phase} calls={calls}/{nextCalls} reason={result.Reason}"));
                    if(!stall && !disable && !handoff)
                    {
                        Check(!early && calls==0 && actor.Current.RequestId==reply.RequestId,"unexpected terminal");
                        if(rest||small||shortLook||occluded)Check(driftHolding<.002f && stood,"holding translated");
                        if(longLook)Check(maxYaw>1 && driftHolding<.01f,"visible turn missing or wandered");
                        if(walking)Check(started && Flat(walker.transform.position-player0)>1,"no actual walk");
                        if(edge && !continued)Debug.LogWarning("D14 NOT OBSERVED T08 continued movement near d=1.6");
                        if(behind || front)
                        {
                            float l0=Mathf.Max(0,d0-1.6f);
                            Debug.Log(FormattableString.Invariant($"D14 MEETING {id} straightL0={l0:F3} actualExtra={total-l0:F3} station={Vector3.Dot(end-player0,f):F3}"));
                            Check(stood && started && actor.Current.Phase==MovePhase.Holding,"meeting incomplete");
                            if(behind)Check(Vector3.Dot(end-player0,f)<0 && total<=l0+1.5f,"rear detour");
                            if(!cameraTurn && front)firstMeeting=end;
                            if(cameraTurn && firstMeeting.HasValue)
                                Debug.Log("D14 T10 camera endpoint change="+N(Flat(end-firstMeeting.Value)));
                        }
                        if(narrow && (!enteredNarrow || !leftNarrow))Debug.LogWarning("D14 NOT OBSERVED T09 full corridor");
                        if(reset)Check(lifecycle==4 && walker.Simulating && !walker.InFlight,"input lifecycle");
                        Check(actor.Cancel(reply.Handle)==CancelReply.Cancelling,"follow cancellation");
                        for(int i=0;i<300 && calls==0;i++)
                        {
                            if(walker.Simulating)walker.Walk(Vector2.zero,false,Time.deltaTime);
                            FollowCamera();
                            yield return null;
                        }
                    }
                    if(animator)animator.speed=originalRate;
                    for(int i=0;i<8;i++)yield return null;
                    Check(!early && calls==1 && result.Handle==reply.Handle && rejected==0 &&
                        actor.Cancel(reply.Handle)==CancelReply.NotCurrent,"terminal ownership");
                    if(stall||disable)
                        Check(applied && result.Outcome==MoveOutcome.Failed &&
                            result.Reason==(stall?MoveReason.AnimationStalled:MoveReason.Disabled) &&
                            (!disable || second.Status==StartStatus.NotReady),"fault response "+result.Reason);
                    else Check(result.Outcome==MoveOutcome.Cancelled,"wrong outcome "+result.Outcome);
                    if(handoff)Check(second.Status==StartStatus.Accepted && second.RequestId>reply.RequestId &&
                        nextCalls==1 && secondResult.Handle==second.Handle && secondResult.Outcome==MoveOutcome.Succeeded,
                        "callback replacement");
                    Debug.Log($"D14 FOLLOW terminal {id} {result.Outcome}/{result.Reason} calls={calls}/{nextCalls}");
                }
                finally
                {
                    disposing=true;
                    walker.EndSimulation();
                    if(walker.InFlight || !body.enabled)walker.ReturnHome();
                    if(animator)animator.speed=originalRate;
                    foreach(var g in walls)if(g){g.SetActive(false);Object.Destroy(g);}
                    if(observation)Object.Destroy(observation);
                    if(npc){npc.SetActive(false);Object.Destroy(npc);}
                    host.actor=original;
                    measurement.End();
                }
            }

            Check(!walker.Simulating && !walker.InFlight && body.enabled,"unavailable Walker");
            original.gameObject.SetActive(false);
            try
            {
                QualitySettings.vSyncCount=0; Time.captureFramerate=60;
                measurement.CaptureFps=12;
                Check(Layout(),"No clear stretch for same-side tests");
                Debug.Log($"D14 FOLLOW layout={start:F3} forward={f:F3} clear={runLength:F2} simulated 60 Hz");
                var tests=Run.StartsWith("S4View-") ? new[]{"T09-narrow"} :
                    new[]{"T08-rest","T08-boundary","T09-pace","T09-gap","T09-narrow",
                    "T10-stop","T10-front","T10-camera","T10-behind","T11-small","T11-brief","T11-sustained",
                    "T11-wall","T11-pass","T12-follow","T13-follow-stalled","T13-follow-disable","T14-lifecycle"};
                foreach(string id in tests)
                {
                    using(var test=Trial(id))
                    {
                        while(true)
                        {
                            bool more;
                            try { more=test.MoveNext(); }
                            catch(Exception ex)
                            {
                                failures.Add(id);
                                Debug.Log($"D14 FOLLOW {id} ERROR {ex.GetType().Name} {ex.Message}");
                                break;
                            }
                            if(!more)break;
                            yield return test.Current;
                        }
                    }
                    Check(!walker.Simulating,"input still captured after "+id);
                    yield return null;yield return null;
                }
                Debug.Log("D14 FOLLOW scope: temporary corridor, method-level F/F4/R, no physical hotkeys, no rail-separated or off-mesh trials. Review spacing, path budgets, footwork and heading traces separately.");
                if(failures.Count>0)throw new InvalidOperationException("Follow fixtures: "+string.Join(", ",failures));
            }
            finally
            {
                walker.EndSimulation(); walker.ReturnHome();
                host.actor=original; original.gameObject.SetActive(active);
                Time.captureFramerate=simRate; QualitySettings.vSyncCount=sync;
                measurement.CaptureFps=captureRate;
            }
        }

        public static void TestRailFollow() => StartTest("RF");

        // Run from Tick in a fresh batch Play session. Leave the railway, delta time,
        // time scale and captureFramerate alone. The same accepted Follow spans T06 and T07.
        static IEnumerator<object> RailFollowTrials(TownNpcDriver host)
        {
            const string recall="T06-follow-recall", loss="T07-follow-target-lost";
            double deadline=EditorApplication.timeSinceStartup+49.5;
            var original=host.actor;
            var live=host.walker;
            var originalBody=live.GetComponent<CharacterController>();
            var originalActive=original.gameObject.activeSelf;
            var lockMode=Cursor.lockState;
            bool cursorVisible=Cursor.visible, closing=false;
            var captureRate=measurement.CaptureFps;
            var south=host.southWait.position;
            var north=host.northWait.position;
            var deck=GameObject.Find("CrossingDeck").GetComponent<Collider>().bounds;
            GameObject fixture=null,npc=null,temporary=null;
            TownWalker walker=null;
            void Check(bool ok,string reason)
            {
                if(!ok)throw new InvalidOperationException("D14 rail Follow "+reason);
            }
            void Deadline(string stage)
            {
                Check(EditorApplication.timeSinceStartup<deadline,"timeout "+stage+" clock="+host.Seconds);
            }
            Check(host.Seconds>=0 && host.Seconds<20 && Time.captureFramerate==0 &&
                Mathf.Approximately(Time.timeScale,1) && host.clock.state==UnityEngine.Playables.PlayState.Playing &&
                host.clock.timeUpdateMode==UnityEngine.Playables.DirectorUpdateMode.UnscaledGameTime,
                "requires a fresh natural railway cycle");
            Check(!live.InFlight && live.BeginSimulation(),"cannot isolate live input");
            try
            {
                original.gameObject.SetActive(false);
                fixture=new GameObject("D14 rail follow fixtures");
                Transform Spawn(string name,Vector3 wish)
                {
                    Check(NavMesh.SamplePosition(wish,out var grounded,.48f,NavMesh.AllAreas) &&
                        !host.IsHazard(grounded.position),"invalid spawn "+name);
                    var p=new GameObject(name).transform;
                    p.SetParent(fixture.transform,false);
                    p.SetPositionAndRotation(grounded.position+Vector3.up*.07f,Quaternion.Euler(0,180,0));
                    return p;
                }
                var farSpawn=Spawn("North",north+Vector3.forward*3.4f);
                var nearSpawn=Spawn("South",south+Vector3.right*1.35f);
                Check(farSpawn.position.z>host.northEnter.position.z &&
                    nearSpawn.position.z<host.southEnter.position.z,"spawn sides");

                // Clone only the input body and eye. Keep the actual Walker and all its children alive.
                temporary=new GameObject("D14 disposable Walker");
                temporary.SetActive(false);
                var body=temporary.AddComponent<CharacterController>();
                body.height=originalBody.height; body.radius=originalBody.radius; body.center=originalBody.center;
                body.skinWidth=originalBody.skinWidth; body.slopeLimit=originalBody.slopeLimit;
                body.stepOffset=originalBody.stepOffset; body.minMoveDistance=originalBody.minMoveDistance;
                var eye=new GameObject("D14 disposable eye").AddComponent<Camera>();
                eye.transform.SetParent(temporary.transform,false);
                eye.transform.localPosition=live.view.transform.localPosition;
                eye.enabled=false;
                walker=temporary.AddComponent<TownWalker>();
                walker.speed=live.speed;walker.fastSpeed=live.fastSpeed;
                walker.view=eye;walker.spawn=farSpawn;
                host.walker=walker;
                temporary.SetActive(true);

                npc=Object.Instantiate(Load<GameObject>(Rig),south,Quaternion.identity);
                var actor=npc.GetComponent<NpcLocomotion>();
                host.actor=actor; actor.CrossingGate=host; actor.FollowSource=host;
                var agent=npc.GetComponent<NavMeshAgent>();
                agent.enabled=true; actor.enabled=true;
                var cam=new GameObject("D14 rail observation").AddComponent<Camera>();
                cam.transform.SetParent(fixture.transform,false);
                cam.CopyFrom(live.view); cam.enabled=false;
                yield return null;
                Check(walker.BeginSimulation() && actor.Navigation.Ready,"fixture not ready");
                for(int i=0;i<8;i++){walker.Walk(Vector2.zero,false,Time.deltaTime);yield return null;}
                Check(host.Split(npc.transform.position,walker.transform.position,out _,out _),"not across tracks");
                var initial=walker.transform.position;
                int calls=0,refusedCallbacks=0,terminalFrame=-1,destructionFrame=-1;
                bool returned=false,early=false;
                double terminalClock=-1;
                MoveResult result=default;
                measurement.CaptureFps=8;
                Observe(cam,npc.transform);
                measurement.Begin(actor.motor,cam,Output+recall,CaptureFrames);
                using var csv=new StreamWriter(Path.Combine(Output,"rail-follow.csv"),false);
                csv.WriteLine("frame,clock,step,request,mode,phase,crossing,hasRoute,x,y,z,playerAlive,px,py,pz,history,calls,reason");
                var reply=actor.TryStart(MoveRequest.Follow(walker.transform),r=>{
                    if(closing)return;
                    calls++; early|=!returned;result=r;
                    terminalFrame=Time.frameCount;terminalClock=host.Seconds;
                });
                returned=true;
                Check(reply.Status==StartStatus.Accepted && reply.Handle!=null && calls==0,"start "+reply.Status);
                void Record(string step)
                {
                    Deadline(step);
                    var s=actor.Current;
                    var p=npc.transform.position;
                    if(walker && walker.Simulating)walker.Walk(Vector2.zero,false,Time.deltaTime);
                    string target=walker?FormattableString.Invariant($"1,{walker.transform.position.x:R},{walker.transform.position.y:R},{walker.transform.position.z:R},{walker.HistoryVersion}"):"0,,,,";
                    csv.WriteLine(FormattableString.Invariant($"{Time.frameCount},{host.Seconds:R},{step},{s.RequestId},{s.Mode},{s.Phase},{(s.Crossing?1:0)},{(actor.Navigation.HasRoute?1:0)},{p.x:R},{p.y:R},{p.z:R},{target},{calls},{result.Reason}"));
                    measurement.Label=step;
                    Observe(cam,npc.transform);
                    if(calls==0)Check(s.RequestId==reply.RequestId && s.Mode==MoveMode.Follow,"lost ownership "+step);
                }
                void Busy()
                {
                    var refused=actor.TryStart(MoveRequest.To(south),_=>refusedCallbacks++);
                    Check(refused.Status==StartStatus.Busy && refused.Handle==null,"accepted replacement");
                }

                double waitingSince=-1;
                while(waitingSince<0 || host.Seconds-waitingSince<.35)
                {
                    Check(calls==0 && host.Seconds<25 && !actor.Current.Crossing &&
                        npc.transform.position.z<host.southEnter.position.z,"early crossing or terminal "+result.Reason);
                    if(actor.Current.Phase==MovePhase.WaitingForCrossing)
                    {
                        if(waitingSince<0)waitingSince=host.Seconds;
                    }
                    else waitingSince=-1;
                    Record("T06-closed-wait");
                    yield return null;
                }
                Busy();
                int version=walker.HistoryVersion;
                walker.spawn=nearSpawn;walker.ReturnHome();Physics.SyncTransforms();
                Check(walker.HistoryVersion!=version && !host.Split(npc.transform.position,walker.transform.position,out _,out _),
                    "recall did not restore same side");
                var recalled=host.Seconds;
                bool held=false;
                float maxZ=npc.transform.position.z;
                // Observe through the actual gate raising interval. No scripted clock seek.
                while(host.Seconds<25.35 || host.Seconds-recalled<1.25)
                {
                    var s=actor.Current;
                    maxZ=Mathf.Max(maxZ,npc.transform.position.z);
                    Check(calls==0 && !s.Crossing && s.Phase!=MovePhase.Crossing &&
                        maxZ<host.southEnter.position.z,"old crossing survived recall");
                    if(s.Phase==MovePhase.Holding)held=true;
                    if(held || host.Seconds-recalled>.6)
                        Check((s.Phase==MovePhase.Holding || s.Phase==MovePhase.Turning || s.Phase==MovePhase.Planning)
                            && !actor.Navigation.HasRoute,"stale waiting route "+s.Phase);
                    Record("T06-recalled-south");
                    yield return null;
                }
                Check(held && calls==0 && refusedCallbacks==0,"same-side hold missing");
                Busy();
                Debug.Log(FormattableString.Invariant($"D14 {recall} request={reply.RequestId} wait={waitingSince:F3} recalled={recalled:F3} heldUntil={host.Seconds:F3} maxZ={maxZ:F3} calls={calls}"));
                measurement.End();

                version=walker.HistoryVersion;
                walker.spawn=farSpawn;walker.ReturnHome();Physics.SyncTransforms();
                Check(walker.HistoryVersion!=version && host.Split(npc.transform.position,walker.transform.position,out _,out _) &&
                    Vector2.Distance(new Vector2(initial.x,initial.z),new Vector2(walker.transform.position.x,walker.transform.position.z))<.05f,
                    "north spawn changed");
                measurement.Begin(actor.motor,cam,Output+loss,CaptureFrames);
                double enter=-1;
                while(!actor.Current.Crossing || npc.transform.position.z<deck.min.z+.2f)
                {
                    Check(calls==0 && npc.transform.position.z<deck.max.z,"did not enter "+result.Reason);
                    if(actor.Current.Crossing && enter<0)enter=host.Seconds;
                    Record("T07-reacquire-north");
                    yield return null;
                }
                var at=npc.transform.position;
                Check(host.Seconds>=25 && host.IsHazard(at) && at.z<deck.max.z-.2f &&
                    Mathf.Abs(at.x-deck.center.x)<1.75f,"not physically on deck");
                Busy();
                destructionFrame=Time.frameCount;
                Debug.Log(FormattableString.Invariant($"D14 {loss} requested loss frame={destructionFrame} clock={host.Seconds:F3} xyz={at:F3}"));
                Record("T07-destroy-temporary-walker");
                Object.Destroy(temporary);
                yield return null;
                while(temporary)
                {
                    Check(calls==0,"premature terminal before destruction");
                    Record("T07-deferred-destroy");
                    yield return null;
                }
                int missingFrame=Time.frameCount;
                Check(calls==0 && actor.Current.Crossing && host.IsHazard(npc.transform.position),"lost outside crossing");
                float clearZ=Mathf.Max(deck.max.z+agent.radius,host.northEnter.position.z);
                int clearFrame=-1;
                Busy();
                while(calls==0)
                {
                    var p=npc.transform.position;
                    if(p.z>clearZ && clearFrame<0)clearFrame=Time.frameCount;
                    if(p.z<=clearZ)
                        Check(p.z>=at.z-.03f && Mathf.Abs(p.x-deck.center.x)<1.75f && actor.Current.Crossing,
                            "abandoned protected exit");
                    Record("T07-lost-exit");
                    yield return null;
                }
                for(int i=0;i<10;i++){Record("T07-terminal");yield return null;}
                Check(!early && calls==1 && refusedCallbacks==0 && result.Handle==reply.Handle &&
                    result.Outcome==MoveOutcome.Failed && result.Reason==MoveReason.TargetLost,
                    $"terminal {calls}/{refusedCallbacks} {result.Outcome}/{result.Reason}");
                Check(result.Position.z>clearZ && host.Cleared(result.Position,north) && clearFrame>=missingFrame &&
                    terminalFrame>=clearFrame && actor.Cancel(reply.Handle)==CancelReply.NotCurrent,
                    "terminal before capsule cleared or stale handle valid");
                Debug.Log(FormattableString.Invariant($"D14 {loss} request={reply.RequestId} enter={enter:F3} destruction={destructionFrame} missing={missingFrame} clear={clearFrame} terminal={terminalFrame} clock={terminalClock:F3} z={result.Position.z:F3} clearZ={clearZ:F3} calls={calls} {result.Outcome}/{result.Reason}"));
            }
            finally
            {
                closing=true;
                host.walker=live;
                if(walker)walker.EndSimulation();
                if(temporary){temporary.SetActive(false);Object.Destroy(temporary);}
                if(npc){npc.SetActive(false);Object.Destroy(npc);}
                if(fixture){fixture.SetActive(false);Object.Destroy(fixture);}
                host.actor=original; original.gameObject.SetActive(originalActive);
                live.EndSimulation();
                Cursor.lockState=lockMode; Cursor.visible=cursorVisible;
                measurement.CaptureFps=captureRate;
                measurement.End();
            }
        }

        // Start at the south wait line in a new Play session. Observe the actual
        // end of the service cycle and the next one, without seeking the director.
        public static void TestLate() => StartTest("S3Late");

        static IEnumerator<object> LateWindow(TownNpcDriver host)
        {
            if(Time.captureFramerate!=0 || host.Seconds>15)throw new InvalidOperationException("fresh clock required");
            // Exercise both directions before the end-of-window probe. The
            // independent trials do not change the station clock.
            using(var routes=CrossTrials(host))
                while(routes.MoveNext())yield return routes.Current;
            if(host.Seconds>173)
                while(host.Seconds>1)yield return null;
            var normal=host.actor;
            normal.gameObject.SetActive(false);
            var instance=Object.Instantiate(Load<GameObject>(Rig),host.southWait.position,Quaternion.identity);
            var actor=instance.GetComponent<NpcLocomotion>();
            actor.CrossingGate=host;
            host.actor=actor;
            instance.GetComponent<NavMeshAgent>().enabled=true;
            var cam=host.walker.view;
            Observe(cam,actor.transform);
            try
            {
                while(host.Seconds<170.5)yield return null;
                measurement.CaptureFps=8;
                measurement.Begin(actor.motor,cam,Output+"T06-late",CaptureFrames);
                bool before=false,wrapped=false,entered=false;
                int calls=0;
                MoveResult result=default;
                var reply=actor.TryStart(MoveRequest.To(host.northWait.position),r=>{result=r;calls++;});
                if(reply.Status!=StartStatus.Accepted)throw new InvalidOperationException("late request "+reply.Status);
                double until=EditorApplication.timeSinceStartup+60;
                while(calls==0 && EditorApplication.timeSinceStartup<until)
                {
                    var state=actor.Current;
                    double t=host.Seconds;
                    measurement.Label="T06-"+t.ToString("F3",System.Globalization.CultureInfo.InvariantCulture);
                    if(t>170 && state.Phase==MovePhase.WaitingForCrossing)before=true;
                    if(t<5 && state.Phase==MovePhase.WaitingForCrossing)wrapped=true;
                    if(state.Phase==MovePhase.Crossing && (!wrapped || t<25))throw new InvalidOperationException("early admission");
                    entered|=state.Crossing;
                    Observe(cam,actor.transform);
                    yield return null;
                }
                bool ok=before && wrapped && entered && calls==1 && result.Handle==reply.Handle && result.Outcome==MoveOutcome.Succeeded;
                Debug.Log($"D14 TEST T06-late before={before} wrapped={wrapped} entered={entered} calls={calls} result={result.Outcome}/{result.Reason} clock={host.Seconds:F3} ok={ok}");
                if(!ok)throw new InvalidOperationException("late window or exit");
            }
            finally
            {
                measurement.End();
                instance.SetActive(false);Object.Destroy(instance);
                host.actor=normal;normal.gameObject.SetActive(true);
            }
        }

    }
}
