using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.VFX;
using UnityEngine.Playables;
using UnityEngine.Timeline;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Sakuramachi.Town;
using AIDesktopPetty.Art.Scenes;
using Object=UnityEngine.Object;

public static partial class TownBuild {
    static T Single<T>(Scene scene) where T:Component =>
        scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<T>(true)).Single();
    static void RailsAndWeather(Scene scene) {
        var old=EditorSceneManager.OpenScene("Assets/Scenes/3DScene.unity",OpenSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        try {
            var original=Single<SakuramachiSceneLoop>(old);
            var source=original.GetComponent<PlayableDirector>();
            var obj=Node("Station clock").gameObject;
            var loop=obj.AddComponent<SakuramachiSceneLoop>();
            EditorUtility.CopySerialized(original,loop);
            loop.enabled=true;
            var director=obj.AddComponent<PlayableDirector>();
            loop.train=units["Train"];
            loop.railwayFrame=Node("Track origin",obj.transform);
            loop.railwayFrame.position=loop.train.position-Vector3.right*5;
            loop.stationPosition=new Vector3(5,0,0);
            loop.entryPosition=new Vector3(-119.18f,0,0);
            loop.exitPosition=new Vector3(106.18f,0,0);
            loop.tunnelMinX=-114;loop.tunnelMaxX=101;
            var sides=new[]{"Left","Right"};
            loop.gates=sides.Select(side=>{
                var hinge=units["CrossingGate_"+side].Find("GateArm_"+side);
                return new SakuramachiSceneLoop.Gate{hinge=hinge,raisedEuler=hinge.localEulerAngles,loweredEuler=Vector3.zero};
            }).ToArray();
            loop.lenses=sides.SelectMany(side=>new[]{"RedLens_A","RedLens_B","GreenLens"}.Select(suffix=>
                units["Signal_"+side].Find("Signal_"+side+"_"+suffix).GetComponent<Renderer>())).ToArray();
            loop.movementAudio=Node("Rolling stock",loop.train).gameObject.AddComponent<AudioSource>();
            EditorUtility.CopySerialized(original.movementAudio,loop.movementAudio);
            Check(loop.ValidateBindings(out var err)&&loop.movementLoop,"rail bindings "+err);
            var poses=Data("DoorCheck").Properties().ToArray();
            var doors=obj.AddComponent<TownDoorPose>();
            doors.director=director;
            doors.leaves=poses.Select(p=>loop.train.Find(p.Name)).ToArray();
            Vector3 Pose(int i,bool open){
                var v=doors.leaves[i].localPosition;
                v.x=-(float)poses[i].Value[open&&poses[i].Name.StartsWith("Door_N_")?"open":"closed"];
                return v;
            }
            doors.closed=Enumerable.Range(0,poses.Length).Select(i=>Pose(i,false)).ToArray();
            doors.opened=Enumerable.Range(0,poses.Length).Select(i=>Pose(i,true)).ToArray();
            doors.Evaluate(0);
            Barrier("Platform edge",new Vector3(5,1.53f,-6.57f),new Vector3(38,3,.08f));
            string path=A+"Timelines/Town180.playable";
            if(!File.Exists(path))Check(AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(source.playableAsset),path),"Timeline copy");
            var timeline=Get<TimelineAsset>(path);
            director.playableAsset=timeline;
            director.playOnAwake=true;director.extrapolationMode=DirectorWrapMode.Loop;
            director.timeUpdateMode=DirectorUpdateMode.UnscaledGameTime;
            var originalTracks=((TimelineAsset)source.playableAsset).GetOutputTracks().ToArray();
            var tracks=timeline.GetOutputTracks().ToArray();
            for(int i=0;i<originalTracks.Length;i++){
                if(tracks[i] is SakuramachiLoopTrack) director.SetGenericBinding(tracks[i],loop);
                if(!(tracks[i] is AudioTrack))continue;
                var audio=Node(tracks[i].name,obj.transform).gameObject.AddComponent<AudioSource>();
                if(source.GetGenericBinding(originalTracks[i]) is AudioSource before){
                    EditorUtility.CopySerialized(before,audio);
                    audio.transform.position=before.transform.position;
                }
                audio.playOnAwake=false;
                director.SetGenericBinding(tracks[i],audio);
            }
            var slide=tracks.OfType<AudioTrack>().FirstOrDefault(t=>t.name=="Town Sliding Doors");
            if(!slide){
                slide=timeline.CreateTrack<AudioTrack>(null,"Town Sliding Doors");
                foreach(bool close in new[]{false,true}){
                    var sound=Get<AudioClip>(A+"Audio/Slide"+(close?"Close":"Open")+".wav");
                    var clip=slide.CreateClip<AudioPlayableAsset>();
                    ((AudioPlayableAsset)clip.asset).clip=sound;
                    clip.start=close?32:20.5;clip.duration=sound.length;clip.displayName=sound.name;
                    EditorUtility.SetDirty(clip.asset);
                }
                EditorUtility.SetDirty(slide);EditorUtility.SetDirty(timeline);
            }
            var mechanism=Node("Sliding mechanism",obj.transform).gameObject.AddComponent<AudioSource>();
            mechanism.playOnAwake=false;mechanism.spatialBlend=.94f;mechanism.minDistance=5;mechanism.maxDistance=27;
            mechanism.transform.position=loop.train.position+new Vector3(0,1.7f,-1.42f);
            director.SetGenericBinding(slide,mechanism);
            town.high=Get<SakuraWeatherProfile>("Assets/Config/ScenesVFX/SakuraWeather_High.asset");
            town.low=Get<SakuraWeatherProfile>("Assets/Config/ScenesVFX/SakuraWeather_Medium.asset");
            town.weather=Object.Instantiate(Single<SakuraWeatherController>(old).gameObject).GetComponent<SakuraWeatherController>();
            town.weather.name="SakuraWeatherRoot";
            town.weather.gameObject.SetActive(true);town.weather.enabled=true;
            var so=new SerializedObject(town.weather);
            so.FindProperty("targetCamera").objectReferenceValue=town.view;
            so.FindProperty("profile").objectReferenceValue=town.high;
            town.layers=new[]{"backgroundVfx","midgroundVfx","foregroundVfx"}.Select(k=>(VisualEffect)so.FindProperty(k).objectReferenceValue).ToArray();
            so.ApplyModifiedPropertiesWithoutUndo();
            Check(town.layers.All(x=>x&&x.visualEffectAsset),"Weather layers");
        } finally { EditorSceneManager.CloseScene(old,true); }
    }
}
