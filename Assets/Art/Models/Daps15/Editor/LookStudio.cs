// Unity 2021.3 · works in a dedicated editor PreviewScene. No writes to scenes or project settings.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Daps15
{
    public sealed class LookStudio : EditorWindow
    {
        static readonly string[] Labels = { "斜前 · 半身", "正面 · 肖像", "全身 · 接地" };
        static readonly string[] Stills = { "Hero", "Portrait", "StudioFull" };
        static readonly int[] Keys = { 550, 481, 490 };
        static readonly int[] Widths = { 1536, 1440, 1344 };
        static readonly int[] Heights = { 1920, 1600, 2016 };
        static readonly string Output = Path.GetFullPath("Library/Daps15QA");
        Studio studio;
        int lens, frame=550;
        bool playing;
        float azimuth=41;
        double clock;

        [MenuItem("Tools/DAPS 15/角色试光 · 独立摄影棚")]
        public static void Open()
        {
            var w = GetWindow<LookStudio>("角色试光");
            w.minSize=new Vector2(412,476);
            w.Show();
        }
        public static void Render()
        {
            Directory.CreateDirectory(Output);
            using(var s=new Studio())
                for(int i=0;i<3;i++) s.Save(i,Keys[i],41);
        }
        void OnDisable(){ if(studio!=null)studio.Dispose();studio=null;playing=false; }
        void Update()
        {
            if(!playing||studio==null)return;
            int elapsed=(int)((EditorApplication.timeSinceStartup-clock)*24);
            if(elapsed<1)return;
            clock+=elapsed/24.0;
            frame=481+(frame-481+elapsed)%464;
            Repaint();
        }
        void OnGUI()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode){
                EditorGUILayout.HelpBox("退出 Play 模式即可单独试光。",MessageType.Info);return;
            }
            if(studio==null)studio=new Studio();
            int next=GUILayout.Toolbar(lens,Labels);
            if(next!=lens){lens=next;frame=Keys[lens];playing=false;}
            var r=GUILayoutUtility.GetRect(80,2048,64,4096,GUILayout.ExpandHeight(true),GUILayout.ExpandWidth(true));
            if(Event.current.type==EventType.Repaint){
                EditorGUI.DrawRect(r,new Color(.092f,.105f,.14f));
                float factor=Mathf.Clamp(Mathf.Min(r.width/Widths[lens],r.height/Heights[lens])*EditorGUIUtility.pixelsPerPoint,.2f,.85f);
                int w=Mathf.RoundToInt(Widths[lens]*factor),h=Mathf.RoundToInt(Heights[lens]*factor);
                GUI.DrawTexture(r,studio.View(lens,frame,azimuth,w,h),ScaleMode.ScaleToFit,false);
            }
            EditorGUILayout.BeginHorizontal();
            if(GUILayout.Button(playing?"暂停":"播放",GUILayout.Width(52))){playing=!playing;clock=EditorApplication.timeSinceStartup;}
            frame=EditorGUILayout.IntSlider(frame,481,944);
            if(GUILayout.Button("归位",GUILayout.Width(54))){frame=Keys[lens];azimuth=41;playing=false;}
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label("主光角度",GUILayout.Width(62));
            azimuth=EditorGUILayout.Slider(azimuth,-110,110);
            if(GUILayout.Button("导出当前帧",GUILayout.Width(94))) {
                string path=studio.Save(lens,frame,azimuth,true);
                ShowNotification(new GUIContent(Path.GetFileName(path)+" · Library/Daps15QA"));
            }
            EditorGUILayout.EndHorizontal();
        }

        sealed class Studio : IDisposable
        {
            Scene scene;
            Camera cam;
            Light key;
            Transform head,hips;
            D14Expression face;
            D14SamplePlayer sample;
            D14Motion dynamics;
            D15Light faceLight;
            RenderTexture target;
            readonly List<Object> disposable=new List<Object>();
            Transform backdrop;
            GameObject floor;
            SkinnedMeshRenderer[] sources;
            Mesh[] snapshots;
            MeshFilter[] filters;
            bool first=true;
            MeshRenderer faceSnapshot;
            Transform[] footprints=new Transform[2],ankle=new Transform[2],toe=new Transform[2];
            int last=480,lastLens=-1;
            public Studio()
            {
                scene=EditorSceneManager.NewPreviewScene();
                try{
                    var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(D14Setup.Prefab);
                    if(!prefab)throw new InvalidOperationException("DAPS character prefab missing");
                    var actor=(GameObject)PrefabUtility.InstantiatePrefab(prefab,scene);
                    var ts=actor.GetComponentsInChildren<Transform>();
                    head=ts.Single(t=>t.name=="J_Bip_C_Head");
                    hips=ts.Single(t=>t.name=="J_Bip_C_Hips");
                    face=actor.GetComponent<D14Expression>();face.Rebind();face.ResetControls();
                    dynamics=actor.GetComponent<D14Motion>();
                    if(!dynamics.Ready)dynamics.Rebind();
                    dynamics.ResetMotion();
                    faceLight=actor.GetComponent<D15Light>();
                    sample=actor.AddComponent<D14SamplePlayer>();
                    sample.Prepare(AssetDatabase.LoadAssetAtPath<TextAsset>(D14Proof.SamplePath));
                    sources=actor.GetComponentsInChildren<SkinnedMeshRenderer>();
                    snapshots=new Mesh[sources.Length];filters=new MeshFilter[sources.Length];
                    for(int i=0;i<sources.Length;i++){
                        var skin=sources[i];
                        // Unity can cache a previous pose for several camera renders within
                        // one editor frame. Capture the skinned pose before each still.
                        skin.enabled=false;
                        var go=Place(new GameObject("Studio "+skin.name));go.transform.SetParent(skin.transform,false);
                        snapshots[i]=Keep(new Mesh());snapshots[i].MarkDynamic();
                        filters[i]=go.AddComponent<MeshFilter>();
                        var mr=go.AddComponent<MeshRenderer>();mr.sharedMaterials=skin.sharedMaterials;
                        mr.shadowCastingMode=ShadowCastingMode.On;mr.receiveShadows=true;
                        if(skin.sharedMesh.blendShapeCount==92)faceSnapshot=mr;
                    }
                    cam=Place(new GameObject("Studio camera")).AddComponent<Camera>();
                    cam.enabled=false;cam.scene=scene;cam.nearClipPlane=.075f;cam.farClipPlane=15;
                    cam.allowHDR=false;cam.allowMSAA=true;cam.allowDynamicResolution=false;
                    cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=Rgb(0xeff6ff);
                    key=Place(new GameObject("Window light")).AddComponent<Light>();
                    key.type=LightType.Directional;key.color=Rgb(0xfff7ef);key.intensity=1.03f;
                    key.shadows=LightShadows.Soft;key.shadowStrength=.245f;key.shadowBias=.024f;
                    key.shadowNormalBias=.12f;key.useShadowMatrixOverride=false;
                    SetFloor(ts);
                    var bg=Place(GameObject.CreatePrimitive(PrimitiveType.Quad));bg.name="Evening light";
                    backdrop=bg.transform;
                    var facade=Keep(new Material(Shader.Find("Universal Render Pipeline/Unlit")));
                    facade.SetTexture("_BaseMap",Keep(Sky()));
                    var f=bg.GetComponent<MeshRenderer>();f.sharedMaterial=facade;
                    f.shadowCastingMode=ShadowCastingMode.Off;f.receiveShadows=false;
                }catch{Dispose();throw;}
            }
            GameObject Place(GameObject go){SceneManager.MoveGameObjectToScene(go,scene);return go;}
            T Keep<T>(T asset) where T:Object {disposable.Add(asset);return asset;}
            public void Dispose(){
                if(cam)cam.targetTexture=null;
                if(target){target.Release();Object.DestroyImmediate(target);}
                if(scene.IsValid())EditorSceneManager.ClosePreviewScene(scene);
                foreach(var asset in disposable)if(asset)Object.DestroyImmediate(asset);
                disposable.Clear();
            }
            // Lit surface with a soft fade at the far end. Receiving URP shadows is
            // independent from the small, foot-following proximity shade below.
            GameObject Surface(Material m,float x,float z,float width,float depth,float y) {
                var go=Place(new GameObject("Studio surface"));
                var plane=Keep(new Mesh());
                float hw=width*.5f,hd=depth*.5f;
                plane.vertices=new[]{new Vector3(-hw,0,-hd),new Vector3(-hw,0,hd),new Vector3(hw,0,hd),new Vector3(hw,0,-hd)};
                plane.uv=new[]{Vector2.zero,Vector2.up,Vector2.one,Vector2.right};
                plane.triangles=new[]{0,1,2,2,3,0};plane.RecalculateNormals();plane.RecalculateTangents();
                go.AddComponent<MeshFilter>().sharedMesh=plane;
                var mr=go.AddComponent<MeshRenderer>();mr.sharedMaterial=m;mr.shadowCastingMode=ShadowCastingMode.Off;
                go.transform.position=new Vector3(x,y,z);return go;
            }
            Material SoftMaterial(string variant,Texture2D map,int queue){
                var m=Keep(new Material(Shader.Find("Universal Render Pipeline/"+variant)));
                m.SetTexture("_BaseMap",disposable.Contains(map)?map:Keep(map));m.SetColor("_BaseColor",Color.white);
                m.SetFloat("_Surface",1);m.SetFloat("_ZWrite",0);
                m.SetFloat("_SrcBlend",(int)BlendMode.SrcAlpha);m.SetFloat("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");m.SetOverrideTag("RenderType","Transparent");
                m.renderQueue=queue;return m;
            }
            void SetFloor(Transform[] bones) {
                var ground=SoftMaterial("Simple Lit",Paving(),3000);
                ground.SetColor("_SpecColor",Color.black);ground.SetFloat("_Smoothness",0);
                ground.SetFloat("_SpecularHighlights",0);ground.SetFloat("_ReceiveShadows",1);
                floor=Surface(ground,0,0,5,5,-.0025f);floor.name="Pearl stone";
                floor.GetComponent<MeshRenderer>().receiveShadows=true;
                var map=new Texture2D(96,96,TextureFormat.RGBA32,false,false){wrapMode=TextureWrapMode.Clamp};
                for(int j=0;j<96;j++)for(int i=0;i<96;i++){
                    float x=(i-47.5f)/48,z=(j-47.5f)/48,r=x*x+z*z;
                    map.SetPixel(i,j,new Color(.19f,.15f,.32f,.32f*Mathf.Exp(-4.9f*r)+.28f*Mathf.Exp(-11*r)));
                }
                map.Apply(false,false);
                for(int i=0;i<2;i++){
                    var m=SoftMaterial("Unlit",map,3010);
                    footprints[i]=Surface(m,0,0,.30f,.51f,-.0015f).transform;
                    footprints[i].name="Foot proximity";
                    string id=i==0?"J_Bip_L_":"J_Bip_R_";
                    ankle[i]=bones.Single(n=>n.name==id+"Foot");toe[i]=bones.Single(n=>n.name==id+"ToeBase");
                }
            }
            void TrackFeet(bool enabled) {
                floor.SetActive(enabled);
                for(int i=0;i<2;i++){
                    var fp=footprints[i];fp.gameObject.SetActive(enabled);
                    if(!enabled)continue;
                    Vector3 p=Vector3.Lerp(ankle[i].position,toe[i].position,.38f);
                    var aim=Vector3.ProjectOnPlane(toe[i].position-ankle[i].position,Vector3.up);
                    fp.SetPositionAndRotation(new Vector3(p.x,-.0015f,p.z),aim.sqrMagnitude>.00001f?Quaternion.LookRotation(aim):Quaternion.identity);
                    float opacity=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.105f,.21f,p.y));
                    fp.GetComponent<MeshRenderer>().sharedMaterial.SetColor("_BaseColor",new Color(1,1,1,opacity));
                }
            }
            static Texture2D Paving(){
                const int size=768;
                var map=new Texture2D(size,size,TextureFormat.RGBA32,true,false){wrapMode=TextureWrapMode.Clamp};
                var data=new Color[size*size];
                float T(float a,float b,float x)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,x));
                float Edge(float x){x=Mathf.Repeat(x,.51f);return 1-T(.001f,.006f,Mathf.Min(x,.51f-x));}
                var ice=Rgb(0xdde6f3);var peach=Rgb(0xfff2df);
                for(int j=0;j<size;j++)for(int i=0;i<size;i++){
                    float x=(i/(float)size-.5f)*5,z=(j/(float)size-.5f)*5;
                    float stripe=x*.67f+z*.74f;
                    var color=Color.Lerp(ice,peach,.33f+.24f*Mathf.Sin(stripe*5+.5f)+.20f*T(-.1f,.8f,x));
                    float seam=Mathf.Max(Edge(.97f*x+.24f*z+.25f),Edge(.97f*z-.24f*x+.21f));
                    color*=.97f+.026f*Mathf.PerlinNoise(x*3+9,z*3+2)-.08f*seam;
                    color.a=T(-2.35f,-.43f,z);
                    data[j*size+i]=color;
                }
                var rng=new System.Random(492);
                for(int k=0;k<42;k++){
                    int a=rng.Next(244,526),b=rng.Next(256,484);
                    float theta=rng.Next(315)*.01f,c=Mathf.Cos(theta),s=Mathf.Sin(theta);
                    float w=rng.Next(24,55)*.1f;
                    for(int y=-7;y<=7;y++)for(int x=-7;x<=7;x++){
                        float u=(x*c+y*s)/w,v=(y*c-x*s)/w;
                        float q=u*u+v*v*5;
                        if(q>=1)continue;
                        int n=(b+y)*size+a+x;
                        var pink=Color.Lerp(Rgb(0xf3acba),Rgb(0xfffaf1),.62f+.38f*u);
                        pink.a=data[n].a;
                        data[n]=Color.Lerp(data[n],pink,.78f*(1-T(.5f,1,q)));
                    }
                }
                map.SetPixels(data);map.Apply(true,true);return map;
            }
            void Pose(int n,int lens){
                if(last==n&&lastLens==lens)return;
                if(lastLens!=lens){lastLens=lens;last=480;}
                if(n<last || last==480){last=480;dynamics.ResetMotion();face.ResetControls();}
                while(last<n){
                    sample.Sample(++last-481);
                    if(lens==0){
                        float v=Mathf.SmoothStep(0,1,Mathf.Clamp01(1-Mathf.Abs(last-550)/24f));
                        head.rotation=Quaternion.AngleAxis(-3.4f*v,Quaternion.Euler(0,31,0)*Vector3.right)*head.rotation;
                        face.LookUp=.17f*v;
                    }
                    face.ApplyNow();dynamics.Step(1f/24);
                }
                Bake();
            }
            void Bake(){
                for(int i=0;i<sources.Length;i++){
                    filters[i].sharedMesh=null;
                    var mesh=snapshots[i];
                    sources[i].BakeMesh(mesh,false);
                    if(mesh.vertexCount==0)throw new InvalidOperationException("Empty preview skin "+sources[i].name);
                    mesh.RecalculateBounds();
                    filters[i].sharedMesh=mesh;
                }
                faceLight.Apply(faceSnapshot);
            }
            bool HasSubject(){
                var probe=new Texture2D(48,64,TextureFormat.RGB24,false);
                var small=RenderTexture.GetTemporary(48,64,0,RenderTextureFormat.ARGB32);
                var previous=RenderTexture.active;
                try{
                    Graphics.Blit(target,small);RenderTexture.active=small;
                    probe.ReadPixels(new Rect(0,0,48,64),0,0,false);
                    int dark=0;
                    foreach(var c in probe.GetPixels32())if(c.r+c.g+c.b<365)++dark;
                    return dark>40;
                }finally{RenderTexture.active=previous;RenderTexture.ReleaseTemporary(small);Object.DestroyImmediate(probe);}
            }
            public RenderTexture View(int lens,int frame,float light,int w,int h)
            {
                Pose(frame,lens);
                bool full=lens==2,close=lens==1;
                float yaw=full?6:close?0:31;
                var dir=Quaternion.Euler(full?-5:close?-1.9f:-6.6f,yaw,0)*Vector3.forward;
                var center=full?new Vector3(0,.84f,hips.position.z):head.position+new Vector3(0,close?-.009f:-.236f,0);
                var height=full?1.93f:close?.685f:1.155f;
                float distance=full?5.35f:close?3.58f:3.68f;
                cam.transform.SetPositionAndRotation(center+dir*distance,Quaternion.LookRotation(-dir,Vector3.up));
                cam.aspect=w/(float)h;cam.fieldOfView=2*Mathf.Atan(.5f*height/distance)*Mathf.Rad2Deg;
                key.transform.rotation=Quaternion.LookRotation(-(Quaternion.Euler(0,light,0)*Vector3.forward+Vector3.up*.98f));
                TrackFeet(full);
                float b=distance+3.85f, bh=1.012f*height*b/distance;
                backdrop.SetPositionAndRotation(cam.transform.position+cam.transform.forward*b,cam.transform.rotation);
                backdrop.localScale=new Vector3(bh*cam.aspect,bh,1);
                if(!target||target.width!=w||target.height!=h){
                    if(target){target.Release();Object.DestroyImmediate(target);}
                    target=new RenderTexture(w,h,24,RenderTextureFormat.ARGB32){antiAliasing=4,hideFlags=HideFlags.HideAndDontSave};
                    target.Create();
                }
                var was=RenderTexture.active;
                try{
                    cam.targetTexture=target;
                    if(first){
                        // Prime the new PreviewScene's renderer list and skinned bounds before the first visible image.
                        cam.Render();Bake();
                    }
                    cam.Render();
                    if(first || w==Widths[lens]){
                        for(int attempt=0;!HasSubject();++attempt){
                            if(attempt==2)throw new InvalidOperationException("Studio frame lacks its subject: "+frame);
                            Bake();cam.Render();
                        }
                    }
                    first=false;
                }
                finally{cam.targetTexture=null;RenderTexture.active=was;}
                return target;
            }
            public string Save(int k,int frame,float azimuth,bool draft=false)
            {
                Directory.CreateDirectory(Output);
                int w=Widths[k],h=Heights[k];
                var rt=View(k,frame,azimuth,w,h);
                var prior=RenderTexture.active;var rgb=new Texture2D(w,h,TextureFormat.RGB24,false);
                string path=Path.Combine(Output,Stills[k]+(draft?"-"+frame:"")+".png");
                try{
                    RenderTexture.active=rt;rgb.ReadPixels(new Rect(0,0,w,h),0,0);rgb.Apply(false);
                    File.WriteAllBytes(path,rgb.EncodeToPNG());
                    Debug.Log("DAPS studio "+Path.GetFileName(path)+" "+w+"x"+h+" frame "+frame);
                }finally{RenderTexture.active=prior;Object.DestroyImmediate(rgb);}
                return path;
            }
            static Color Rgb(int c)=>new Color((c>>16)/255f,((c>>8)&255)/255f,(c&255)/255f,1);
            // Low-frequency scenery is generated once in memory. It never touches the character pass.
            static Texture2D Sky()
            {
                const int nx=512,ny=700;
                var data=new Color[nx*ny];var rng=new System.Random(7321);
                float R()=> (float)rng.NextDouble();
                float Fall(float k)=>Mathf.Exp(-k*k);
                float Ease(float a,float b,float v)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,v));
                void Glow(float x,float y,float rx,float ry,int col,float gain,float feather=.5f,float tilt=0){
                    Color paint=Rgb(col);float radius=rx+Mathf.Abs(tilt)*rx;
                    int lx=Mathf.Max(0,(int)((x-radius)*nx)),hx=Mathf.Min(nx,(int)((x+radius)*nx+1));
                    int ly=Mathf.Max(0,(int)((y-ry-radius*Mathf.Abs(tilt))*ny)),hy=Mathf.Min(ny,(int)((y+ry+radius*Mathf.Abs(tilt))*ny+1));
                    for(int j=ly;j<hy;j++)for(int i=lx;i<hx;i++){
                        float u=i/(float)nx-x,v=j/(float)ny-y;
                        float q=(u*u)/(rx*rx)+(v-u*tilt)*(v-u*tilt)/(ry*ry);
                        if(q>1)continue;
                        int at=i+j*nx;data[at]=Color.Lerp(data[at],paint,gain*(1-Ease(1-feather,1,q)));
                    }
                }
                for(int j=0;j<ny;j++)for(int i=0;i<nx;i++){
                    float x=i/(float)nx,y=j/(float)ny;
                    var tone=Color.Lerp(Rgb(0xfffcf5),Rgb(0x9ecae6),Ease(.27f,1.13f,y));
                    tone=Color.Lerp(tone,Rgb(0xc4cee0),1-Ease(.05f,.36f,y));
                    tone=Color.Lerp(tone,Rgb(0xfffbed),.9f*Fall((x-.17f)*2.9f)*Fall((y-.65f)*2.6f));
                    data[i+j*nx]=tone;
                }
                for(int i=0;i<19;i++) Glow(R(),.40f+R()*.24f,.16f+R()*.34f,.008f+R()*.019f,0xffffff,.17f,1,.045f);
                // Out-of-focus rooflines in two depths.
                for(int row=0;row<2;row++){
                    float x=-.05f;
                    while(x<1){
                        float width=.028f+R()*.109f,top=.362f-row*.092f+R()*.108f;
                        int hue=row==0?0x9bbad6:0x758cae;
                        for(int i=Mathf.Max(0,(int)((x-.01f)*nx));i<Mathf.Min(nx,(int)((x+width+.01f)*nx));i++){
                            float u=i/(float)nx;
                            float w=Ease(x-.012f,x+.015f,u)*(1-Ease(x+width-.011f,x+width+.014f,u));
                            for(int j=0;j<ny*(top+.03f);j++){
                                float v=j/(float)ny;
                                float k=w*Ease(top+.023f,top-.025f,v)*Ease(.08f,.37f,v);
                                data[i+j*nx]=Color.Lerp(data[i+j*nx],Rgb(hue),k*(row==0?.205f:.245f));
                            }
                        }
                        x+=width;
                    }
                }
                // Soft pools of light beyond the rail, just clear of the face.
                for(int i=0;i<44;i++){
                    var x=R();var y=.243f+R()*.165f;
                    Glow(x,y,.018f+R()*.045f,.006f+R()*.017f,0xfff8df,.48f*R(),1);
                }
                Glow(.16f,.748f,.27f,.225f,0xfff9ee,.48f,1);
                Glow(.16f,.748f,.097f,.071f,0xffffff,.58f,1);
                for(int side=0;side<2;side++){
                    for(int k=0;k<54;k++){
                        float a=R(),x=side==0?.18f*a-.054f:1.05f-.203f*a;
                        float y=side==0?.585f+.04f*a+R()*.26f:.58f+.12f*a+R()*.28f;
                        float r=.025f+.082f*R();
                        Glow(x,y,r,r*.71f,side==0?0xffdddd:0xeccfe2,.18f,1);
                    }
                }
                for(int j=0;j<126;j++){
                    float x=R(),y=.16f+.8f*R(),r=.002f+.025f*R()*R();
                    Glow(x,y,r,r*.732f,0xfffef4,.12f+R()*.41f,.55f+R()*.45f);
                }
                for(int i=0;i<22;i++){
                    float x=R(),y=.17f+.72f*R(),r=.003f+.012f*R();
                    Glow(x,y,r,r*.31f,0xffb1bf,.34f,.92f,.94f*(R()-.5f));
                }
                // Delicate out-of-focus petals on the far perimeter.
                Glow(.042f,.22f,.057f,.019f,0xffb3c4,.56f,1,-.42f);
                Glow(.044f,.229f,.048f,.018f,0xffe4e9,.66f,.94f,-.41f);
                Glow(.935f,.436f,.027f,.01f,0xf3afc3,.56f,.89f,.3f);
                Glow(.938f,.438f,.023f,.0067f,0xfff2f5,.6f,.95f,.38f);
                Glow(.897f,.793f,.020f,.009f,0xffb1bf,.65f,.68f,-.5f);
                Glow(.897f,.796f,.019f,.006f,0xfff5f3,.76f,.82f,-.48f);
                var map=new Texture2D(nx,ny,TextureFormat.RGB24,true,false){wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave};
                map.SetPixels(data);map.Apply(true,true);return map;
            }
        }
    }
}

