// Evaluated in perceptual colour so the cel ramps have the same anchors in
// the project's Gamma pipeline and in an optional Linear test project.
float3 perceptual(float3 c) {
 #ifndef UNITY_COLORSPACE_GAMMA
 return LinearToSRGB(max(0,c));
 #else
 return c;
 #endif
}
float vignetteLine(float d,float w){return 1-smoothstep(w*.28,w,abs(d));}
float clothGrid(float2 uv,float rate){
 float2 s=uv*rate;
 float atten=1-smoothstep(.25,1.25,length(fwidth(s)));
 float2 q=sin(6.283185*s);
 return (q.x*q.y+.4*q.x)*atten;
}
float flowTooth(float s){
 float j=floor(s);
 float pivot=.25+.51*frac(.1031*j*j+.731*j+.29);
 float r=frac(s);
 return saturate(min(r/pivot,(1-r)/(1-pivot)));
}
float3 finishArt(Interp i, float3 tex,float3 mask,half4 mark, Light sun,float3 n,float3 v,float3 l){
 float3 c=perceptual(tex);
 float oc=saturate(i.occ.r*_Occlusion);
 float contact=saturate(i.occ.g*_Occlusion);
 float3 h=SafeNormalize(v+l);
 float nv=saturate(dot(n,v)),nl=dot(n,l),nh=saturate(dot(h,n));
 float facing=saturate(dot(n,normalize(float3(-.06,.88,.3))));
 float side=1-nv;
 float edge=smoothstep(.48,.94,side);
 float sideLight=saturate(nl*.78+.29+n.y*.29);
 float fres=pow(side,3.0);
 float k=smoothstep(-.075,.065,nl+.016-oc*.44);
 float roll=saturate(.51+.51*nl);
 float exposure=lerp(.68,1.,k)*(.9+.1*roll);
 float3 rim=_Rim*float3(.71,.79,1)*sideLight*edge;
 float tint=saturate(.3+.52*nl+.18*n.y);
 float shadowGate=lerp(1.,smoothstep(.09,.87,sun.shadowAttenuation),.75);
 float3 material=c;
 float3 hot=float3(1,.94,.86);
 float3 cool=float3(.72,.787,1);
 float3 N=normalize(n);
 float3 refl=reflect(-v,N);
 float3 t=normalize(i.tang.xyz+.00001);
 float3 fiber=normalize(cross(n,t)+.000001);
 float3 depthTint=float3(.48,.48,.68);
 float3 ao=1-min(.87,oc*.82+contact*.37)*float3(.72,.71,.54);
 float3 mixed=lerp(float3(.93,.91,1.06),float3(1.02,1.,.978),tint);
 float3 env=lerp(float3(1,1,1),clamp(perceptual(sun.color),.48,1.23),.34);
 float2 uv=i.uv;
 float3 p=i.rest;
 float lum=dot(c,float3(.30,.56,.14));
 float sparkle=0;
 if(_Finish==1){
  float depth=faceSDF(tex2D(_FaceShadowMap,uv),normalize(sun.direction+float3(0,0,.00001)),n);
  float shade=saturate(oc*.74+contact*.43);
  float browShade=smoothstep(1.455,1.526,p.y);
  float underHair=smoothstep(.075,.43,shade)*(.33+.67*browShade);
  float soft=saturate(depth+underHair*.36+.15*shade+.24*(1-smoothstep(-.77,.01,n.y)));
  float3 up=normalize(_StationHeadUpWS.xyz),front=normalize(_StationHeadForwardWS.xyz);
  float3 right=normalize(cross(up,front));
  float2 film=(p.xy-float2(-.125,1.36))*4;
  film+=float2(dot(l,right)*.031,.011+.038*dot(l,up));
  float hairCast=tex2Dlod(_Fringe,float4(film,0,2.36)).r;
  hairCast*=smoothstep(1.445,1.495,p.y)*smoothstep(.035,.066,p.z);
  soft=saturate(.86*soft+.60*smoothstep(.06,.63,hairCast));
  float3 rose=lerp(float3(.93,.765,.78),float3(.895,.725,.798),depth);
  material=c*lerp(float3(1.016,1.006,.999),rose,soft);
  material*=1-shade*float3(.058,.095,.092);
  material+=float3(.03,-.012,-.008)*edge + hot*.017*k + rim*.062;
  material*=lerp(.96,1.,shadowGate);
  env=lerp(1,env,.5);
  float stone=mark.a*smoothstep(.16,.4,mark.r-mark.g);
  float prism=vignetteLine(p.x*85.+p.y*41.-62.7+v.x*.36,.19);
  float2 cheek=float2((abs(p.x)-.05)*46,(p.y-1.46)*90);
  float blush=exp2(-.5*dot(cheek,cheek))*smoothstep(.035,.066,p.z);
  material+=blush*float3(.009,-.028,-.027);
  // The ink pass already defines the profile. Keep the grazed cheek clean on the key side.
  float grazingShade=smoothstep(.805,.974,side)*lerp(.46,.115,smoothstep(-.38,.19,nl));
  material*=lerp(1.,float3(.77,.605,.626),grazingShade);
  material=lerp(material,material*float3(1.09,.81,.86)+hot*(.063+.45*prism+.19*pow(nh,36)),stone);
 }else if(_Finish==2){
  float kind=smoothstep(-.02,.16,nl-oc*.28);
  float3 warmth=lerp(float3(.997,.843,.827),float3(1,.988,.98),.61*kind+.39*roll);
  material=c*warmth*lerp(1.,float3(.928,.802,.82),saturate(.97*oc+.33*contact));
  material+=hot*(.018*k+.021*pow(nh,12)) + rim*.11 + float3(.055,.009,.001)*fres;
  material*=lerp(.94,1.,shadowGate);
  material=lerp(material,float3(.99,.862,.813),.19*smoothstep(1.24,1.37,p.y));
 }else if(_Finish==3){
  // Strand groups are evaluated in a skinned tangent frame, never a fixed world-height stripe.
  float4 guide=i.hair;
  float valid=step(.5,guide.w);
  float3 normal0=normalize(i.n);
  float3 across=SafeNormalize(t-normal0*dot(t,normal0));
  float3 along=cross(normal0,across)*i.tang.w;
  float3 shell=SafeNormalize(normal0*sqrt(saturate(1-dot(guide.xy,guide.xy)))+across*guide.x+along*guide.y);
  shell*=dot(shell,v)<0?-1.:1.;
  float3 groupN=SafeNormalize(lerp(n,shell,valid));
  // Keep the tip degradation and dye gradient. Compress the specular stripe already in the albedo.
  float blue=smoothstep(-.02,.176,c.g-c.r);
  float value=dot(c,float3(.31,.51,.18));
  float3 dye=c*lerp(1.,.854,blue);
  float excess=max(0.,value-.218-.095*blue);
  dye-=excess*float3(.95,.92,1.11);
  dye=lerp(dye,float3(.22,.203,.395),.095*(1-blue));
  float lockId=floor(guide.w);
  float seed=frac(lockId*.618034);
  float u=lerp(uv.x*24.,guide.z,valid);
  float run=lerp(uv.y,frac(guide.w),valid);
  float w=abs(fwidth(u));
  float visible=1-smoothstep(.055,.22,w);
  float feather=1-smoothstep(.01,.06,w);
  float split=u+.105*sq(run-.36)*(seed-.52)+.018*run;
  float filaments=flowTooth(split*5.45+seed*7.2);
  float thread=flowTooth(split*18.+seed*41.);
  float fineness=(filaments-.48)*visible+.54*(thread-.5)*feather;
  float top=smoothstep(1.41,1.61,p.y);
  float lit=dot(groupN,l);
  float bend=.143*(dot(n,l)-lit)+.038*visible*filaments;
  float splitLight=smoothstep(-.054,.056,lit+bend+.12-.40*oc);
  float wrapped=saturate(.51+.51*lit);
  float sky=saturate(.46+.54*groupN.y);
  float gNV=saturate(dot(groupN,v));
  float3 ambientHair=clamp(perceptual(SampleSH(groupN)),.12,.84);
  float3 diffuse=lerp(float3(.551,.536,.728),float3(1.136,1.120,1.105),splitLight*.79+wrapped*.21);
  float3 base=dye*diffuse;
  float unlit=1.-splitLight*shadowGate;
  base+=float3(.036,.031,.05)*sky;
  base+=unlit*(ambientHair*float3(.040,.044,.06)+float3(.025,.019,.034))*(.5+.5*sky);
  // Restrained broken accents. Preserve a broad unlit rest area on each lock.
  float cuts=flowTooth(split*3.8+seed*3.71);
  float rake=saturate(.91-abs(u-.5)*.89);
  float floaty=dot(groupN,h)*.29+dot(groupN,v)*.18;
  float arc=lerp(groupN.y,n.y,.23)-.30+.26*(floaty-.21)-.055*dot(l,v)+.095*(seed-.5);
  arc+=visible*(.092*(cuts-.52)+.045*fineness);
  // Limit the tighter facets to the crown. Preserve derivative filtering at distance.
  float crest=smoothstep(1.503,1.558,p.y)*smoothstep(-.15,-.061,p.z)*valid;
  float rollCut=1.-smoothstep(.038+crest*.003,.075-crest*.009+min(.13,fwidth(arc)),abs(arc));
  float flowMask=lerp(.69,.23+.77*smoothstep(.19,.65,cuts+.35*fineness),visible);
  float lobes=rollCut*flowMask*top*smoothstep(.22,.83,gNV)*rake;
  lobes*=(.29+.71*smoothstep(-.52,.42,lit))*smoothstep(1.447,1.555,p.y);
  float splitShade=1-smoothstep(.026,.09,min(u,1-u));
  float subtle=(seed-.53)*.040*valid+.037*fineness*visible;
  float film=(1-smoothstep(.012,.1,abs(cuts-.47)))*visible;
  base*=1-(.107*splitShade+.028*film)*_Fiber;
  float sea=pow(saturate(1.-gNV),2.)*smoothstep(-.8,.22,lit);
  base+=_Rim*sea*float3(.047,.058,.12)*(1.-oc);
  base+=_Fiber*(.022+seed*.016)*smoothstep(.32,.39,filaments+.24*thread)*visible*sky*float3(.69,.725,1.);
  base*=1-.17*smoothstep(.14,.63,oc);
  
  // Split glossy accents into a few more opaque shapes, leaving intervening locks matte.
  float planeAngle=groupN.y*.75+.25*n.y;
  float offset=.046*abs(cuts-.5)+.040*fineness;
  float bandKey=planeAngle-.297+.102*dot(l,v)-.062*seed+offset;
  float comb=1-smoothstep(.020+.002*crest,.053-.009*crest+min(.135,fwidth(bandKey)),abs(bandKey));
  float shape=smoothstep(.04,.17,u)*(1.-smoothstep(.80,.944,u));
  float tooth=smoothstep(.14+.065*crest,.70-.050*crest,filaments-.21*thread);
  float crownBreak=comb*shape*top*lerp(.46,.21+.79*tooth,visible)*smoothstep(.40,.81,gNV);
  float glint=max(crownBreak*(.44+.45*wrapped),lobes*.87);
  base*=1.-crest*(1.-wrapped)*float3(.039,.079,.012);
  glint*=1.+.105*crest;
  base+=_Fiber*(subtle*float3(.74,.74,1.)+glint*float3(.202,.197,.289));
  // Separate long locks with neighbouring cool and warm planes rather than white highlights.
  float bank=smoothstep(.04,.29,u)*(1.-smoothstep(.56,.89,u));
  
  float pocket=saturate(.22+.78*sky)*smoothstep(.095,.25,gNV);
  float longSilk=(1.-top)*(.34+.66*wrapped);
  base+=_Fiber*longSilk*pocket*((bank-.31)*float3(.043,.044,.076)+float3(.020,.024,.049)*(seed-.45));
  base+=_Fiber*top*sky*float3(.040,.038,.061)*(.45+.55*bank);
  base+=_Rim*float3(.090,.097,.148)*smoothstep(.68,.913,side)*smoothstep(-.23,.48,nl)*(.5+.5*sky);
  // Edges borrow sky colour from the scene. Retain the clump contact below.
  float rimMask=smoothstep(.53,.94,1-gNV)*smoothstep(-.34,.7,lit)*(.62+.38*sky);
  base+=_Rim*rimMask*lerp(float3(.082,.13,.22),float3(.152,.158,.227),top);
  base*=1.-.114*smoothstep(.80,.99,side);
  material=base*lerp(1.,ao,.80)*lerp(.94,1.,shadowGate);
 }else if(_Finish==4||_Finish==5||_Finish==11||_Finish==10){
  // Brushed yarn, rib valleys, socks and satin bow have different response.
  bool rib=_Finish==5;
  bool satin=_Finish==10;
  float yarn=satin?0.:(clothGrid(uv,538)+clothGrid(uv,313)*.45);
  float groove=rib?(mask.r-.50)*.86:(_Finish==4?(mask.r-.5)*.6:0);
  float wide=satin?0.:clothGrid(uv,145);
  float3 nlField=normalize(n+.047*_Fiber*(t*wide+fiber*yarn));
  float gentle=smoothstep(-.01,.068,dot(nlField,l)-.33*oc);
  float flap=smoothstep(.23,.32,dot(nlField,l)+n.y*.32-.24*oc);
  float fuzz=(.06+.94*sideLight)*pow(side,1.93);
  float drape=saturate(.34*gentle+.42*roll+.24*flap);
  float3 body=c*lerp(float3(.38,.33,.51),float3(1.035,1.016,1.027),drape);
  body+=cool*(.006+.026*facing)*drape;
  if(satin){
   float backlit=(1.-smoothstep(-.48,.22,nl))*saturate(.52-.81*dot(l,v));
   float fold=1-smoothstep(.035,.42,abs(refl.y-.42+.21*refl.x));
   float skylight=.111+.062*saturate(.46+.54*n.y)+.094*fold+.067*edge;
   body+=cool*(.085*pow(nh,16)+backlit*skylight);
  }
  if(_Finish==11)body*=.9;
  body=(body*(1+groove)+(_Fiber*.012*yarn)*(drape+.12))*ao;
  body*=float3(.93,.934,.926);
  if(_Finish==4||rib){
   float shade=smoothstep(-.10,.04,n.y+.18-.51*oc+.17*nl);
   body*=lerp(float3(.715,.742,.8),float3(1.05,1.04,1.046),shade);
   body+=.026*cool*flap*facing;
   body*=1-.14*smoothstep(.18,.7,oc);
   // Sky bounce on the unlit yarn. Keep the contact valleys and the weave readable.
   float ambient=(.013+.049*facing+.014*shade)*(1-.63*oc);
   float unlit=1.-smoothstep(.03,.69,drape*shadowGate);
   body+=float3(.81,.816,.99)*ambient*unlit*lerp(.91,1.32,saturate(lum*3.4))*(1.+.85*groove);
  }
  material=(body+cool*fuzz*.113*(1-oc)*_Rim)*lerp(.73,1.,shadowGate);
  material*=1-.34*smoothstep(.72,.96,side);
 }else if(_Finish==12||_Finish==13||_Finish==14||_Finish==15){
  // A long reflected strip and its hard core belong to leather, never to rubber.
  float strap=_Finish==12?1.:.57;
  float reflectance=_Finish==15?.09:strap;
  float horizon=smoothstep(-.28,.3,refl.y);
  float window=vignetteLine(refl.y-.27-.16*refl.x,.205)*smoothstep(-.35,.26,refl.x+refl.z*.32);
  float stripeEdge=vignetteLine(refl.y-.45-.18*refl.x,.033);
  float rough=_Finish==12?.28:.39;
  float d=sq(rough)/(sq(sq(nh)*(sq(rough)-1.)+1.)+.0001);
  float spec=saturate(d*.032)*.46+pow(nh,150)*.37+window*.25+stripeEdge*.17;
  float3 body=c*lerp(.6,1.13,roll)+cool*(horizon*.058+spec)*reflectance;
  material=(body+cool*(.11*reflectance+.037)*fres*_Rim)*ao*lerp(.8,1.,shadowGate);
 }else if(_Finish==17||_Finish==18){
  // Warm enamel and silver, deliberately separated bands for small cuts and pins.
  float wave=refl.y+.15*refl.x;
  float envSpec=.55+.29*smoothstep(-.06,.07,wave)+.17*smoothstep(.23,.46,wave);
  envSpec+=vignetteLine(wave+.43,.105)*.44;
  float3 metal=lerp(c,c*float3(1.15,.993,.842),_Finish==17?.47:0.);
  if(_Finish==18)metal=lerp(c,c*cool,.34);
  material=metal*envSpec+cool*.23*vignetteLine(wave-.70,.15)+lerp(cool,hot,.75)*(.64*pow(nh,26)+.33*vignetteLine(wave-.28,.085)+.26*fres);
  material*=lerp(1.,ao,.53)*lerp(.75,1.,shadowGate);
 }else if(_Finish==19||_Finish==20){
  float noise=sin(uv.x*525.5+sin(uv.y*31+uv.x*226.)*2.2)*.58+.42*sin(uv.x*1084.+uv.y*31.);
  noise*=1-smoothstep(.0012,.006,length(fwidth(uv.x)));
  float flock=smoothstep(-.13,.16,nl+noise*.08-oc*.33)*.58+.42*roll;
  material=(c*lerp(float3(.69,.52,.57),float3(1.05,1.018,.963),flock)+noise*.026*_Fiber)*ao;
  if(_Finish==19)material+=float3(.175,.048,.011)*edge*saturate(-nl)*(1-oc);
  material+=(float3(1,.758,.57)*pow(side,1.66)*(.07+.22*sideLight))*(1-oc)*_Rim;
  material*=lerp(.82,1.,shadowGate);
 }else{
  float cotton=_Finish==6?1.:0.;
  float3 dark=lerp(float3(.43,.46,.703),float3(.79,.745,.839),cotton);
  float grad=smoothstep(-.05,.08,nl-.43*oc);
  float3 plane=c*lerp(dark,float3(1.02,1.01,1.),grad*.63+roll*.37);
  float stitch=clothGrid(uv,411)*.012*_Fiber;
  float rollRim=pow(side,2.)*(.1+.9*sideLight);
  float gloss=(_Finish==9?.036:.045)*pow(nh,9);
  material=(plane*lerp(mixed,1.,cotton*.77)+gloss*cool+stitch+cool*rollRim*.114*_Rim)*lerp(ao,1.,.22*cotton);
  material*=lerp(.78,1.,shadowGate);
  float pleat=smoothstep(.27,.33,nl-.18*oc);
  if(_Finish==6){
   float indirect=saturate(.54-.89*dot(l,v))*(1-smoothstep(-.22,.15,nl-.29*oc)*shadowGate);
   float3 room=clamp(perceptual(SampleSH(n)),.15,.75);
   // More probe colour in cotton shadows while holding the previous lightness.
   float3 paper=lerp(float3(.918,.875,.946),room,.085);
   float3 bounce=lerp(float3(.918,.875,.946),room,.205);
   float3 luma=float3(.299,.587,.114);
   bounce*=dot(paper,luma)/max(.01,dot(bounce,luma));
   float3 floorTone=c*bounce*lerp(.90,1.,roll*.62+.38*facing)*lerp(.87,1.,ao);
   material+=indirect*(.82*max(0,floorTone-material)+float3(.027,.019,.021)*c*(1.-oc));
  }
  if(_Finish==9)material*=.82+.18*pleat;
  if(_Finish==7||_Finish==8)material*=.865+.135*smoothstep(.26,.38,nl);
  material*=1-.32*smoothstep(.72,.96,side);
 }
 return displayColor(saturate(material*env));
}
