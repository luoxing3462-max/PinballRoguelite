// D2. Positions use the same 941-wide counter and hinge origins as OpeningRally.
function openingRally(group, done) {
  const add=(name,attrs,parent=group)=>{
    const node=document.createElementNS(group.namespaceURI,name);
    for(const [k,v] of Object.entries(attrs)) node.setAttribute(k,v);
    parent.appendChild(node);
    return node;
  };
  const art=(file,w,h,x=0,y=0)=>add("image",{
    href:"Opening/"+file+".png",width:w,height:h,x:x-w/2,y:y-h/2,preserveAspectRatio:"none"
  });
  function at(node,x,y,scale=1,angle=0,opacity=1) {
    node.setAttribute("transform","translate("+x+" "+y+") rotate("+angle+") scale("+scale+")");
    node.setAttribute("opacity",clamp(opacity));
  }
  const clamp=x=>Math.min(1,Math.max(0,x));
  function ease(a,b,t){const f=clamp((t-a)/(b-a));return f*f*(3-2*f);}
  const {sin,cos,PI,floor,exp}=Math;
  const beat=146/180;
  function glint(){
    return add("path",{d:"M0 -16 Q2 -2 13 0 Q2 2 0 16 Q-2 2 -13 0 Q-2 -2 0 -16",fill:"#ffffed",stroke:"#ffab18","stroke-width":1});
  }
  const defs=add("defs",{});
  function band(width,height,y,a,b,opacity=1,parent=group,x=470.5) {
    const id="rally"+a+b;
    if(!defs.querySelector("#"+id)){
      const grad=add("linearGradient",{id,x1:0,y1:0,x2:0,y2:1},defs);
      add("stop",{offset:0,"stop-color":"#"+a},grad);
      add("stop",{offset:1,"stop-color":"#"+b},grad);
    }
    add("rect",{x:x-width/2,y,width,height,rx:height/2,fill:"url(#"+id+")",opacity},parent);
  }
  band(274,76,313,"b35321","be5815",.216);
  band(270,76,308,"ffb433","e78023");
  band(270,74,304,"fffcea","ffdb82");
  band(264,68,307,"ffc137","ffaa26");
  band(256,60,311,"fffdf0","ffe2af");
  for(const side of [-1,1])for(let i=0;i<3;i++){
    const width=80-22*i,x=470.5+side*(149+width/2),y=341+(i-1)*16;
    band(width,8,y-3,"fff4ce","ffe6a1",1,group,x);
    band(width,7,y-4,"ffbf27","ed8217",1,group,x);
  }
  const twinkles=Array.from({length:4},glint);
  const wings=[0,1].map(i=>{
    add("ellipse",{cx:i?768:173,cy:292,rx:185,ry:43.5,fill:"url(#rallyShadow)"});
    // Same base span, painted pivot, uniform scale and stationary cap as Cabinet.MountWing.
    const unit=1.58, scale=134.1*unit/Math.hypot(153,i?31:30);
    const wing=art(i?"RightWing":"LeftWing",216*scale,96*scale,(i?-76:76)*scale,16*scale);
    art("Hinge",35*unit,35*unit,i?858:83,244);
    // Exclude the cabinet's rail and felt outside the original blade silhouette.
    const pin=[i?184.5:32.5,32.5],tip=i?[32,63.4]:[184.3,61.8];
    const axis=Math.atan2(tip[1]-pin[1],tip[0]-pin[0]);
    const outline=[];
    for(const [center,radius,offset] of [[tip,11.35,-.5],[pin,20.6,.5]]){
      for(let k=0;k<=28;k++){
        const a=axis+Math.PI*(offset+k/28);
        outline.push([(center[0]-(i?184:32)+radius*Math.cos(a))*scale,
                      (center[1]-32+radius*Math.sin(a))*scale].join(","));
      }
    }
    const clip=add("clipPath",{id:"rallyEdge"+i});
    add("polygon",{points:outline.join(" ")},clip);
    wing.setAttribute("clip-path","url(#rallyEdge"+i+")");
    return wing;
  });
  const stars=[0,1,2].map(()=>({
    dim:art("VictoryEmptyStar",108,104),gold:art("VictoryGoldStar",108,104),glint:glint(),start:null
  }));
  const digits=add("g",{"text-anchor":"middle","font-size":114,"stroke-linejoin":"round"});
  const numbers=[["#883606",10,9],["#ffb010",8,5],["#6b2609",8,0],["#fff9e9",1,0]].map(([c,w,y])=>
    add("text",{x:0,y:y+40,fill:c,stroke:c,"stroke-width":w},digits));
  const caption=add("text",{id:"status",role:"status",x:470.5,y:356,style:"font-size:43px"});
  const tail=Array.from({length:12},()=>add("circle",{r:9,fill:"#fffce7"}));
  const ball=art("Marble",90,90);
  const sparks=Array.from({length:14},glint);
  let target=0,shown=0,end=null,previous=performance.now(),phase=0,last=-1;
  function flight(t){
    const u=end===null?t:Math.min(t,end),q=u-floor(u);
    let y=162-666*q*(1-q);
    if(end!==null&&t>=end){
      const dt=(t-end)*beat;
      y+=34*ease(.113,.453,dt)-16*sin(PI*clamp(dt/.37));
    }
    return [203+535*(floor(u)%2?1-q:q),y];
  }
  function draw(time){
    if(!group.isConnected||group.style.display==="none")return;
    const delta=Math.max(0,Math.min(.08,(time-previous)*.001));
    previous=time;
    phase+=delta/beat;
    shown=Math.min(target,shown+delta/(1.85*beat));
    if(shown>=1&&end===null)end=Math.max(2,Math.ceil(phase-.025));
    const finish=end===null?-1:(phase-end)*beat;
    const percent=floor(shown*100);
    if(last!==percent){
      numbers.forEach(n=>n.textContent=percent+"%");
      caption.textContent=percent===100?"加载完成":"加载中";
      last=percent;
    }
    const f=finish>=0?finish/beat:phase%1;
    const pulse=sin(clamp(f/.36)*PI)*exp(-3*f);
    twinkles.forEach((node,k)=>{
      const side=k%2?1:-1,high=k<2,t=.5+.5*cos(phase*PI+k*2.3);
      at(node,470.5+side*(high?180:249),(high?127:341)-4*t,(high?1:.82)*(.68+.48*t),11*side*t,.64+.36*t);
    });
    at(digits,470.5,232-5*pulse,(percent===100?.89:1)*(1+.04*pulse));
    stars.forEach((s,i)=>{
      if(s.start===null&&shown*3>=i+1)s.start=phase;
      const dt=s.start===null?-1:phase-s.start;
      const hit=sin(PI*clamp(dt/.46))*exp(-dt*2);
      const x=470.5+(i-1)*99,y=i===1?119:135,tilt=(i-1)*13,scale=i===1?1:.83,lit=ease(-.05,.045,dt);
      at(s.dim,x,y,scale,tilt,.85*(1-lit));
      at(s.gold,x,y-14*hit,scale*(1+.24*hit),tilt+8*hit,lit);
      at(s.glint,x+26,y-14*hit-32,2*hit,dt*42,hit*2);
    });
    wings.forEach((w,i)=>{
      const dt=(phase-i+2.36)%2-.36;
      const swing=ease(-.18,.1,dt)*(1-ease(.11,.5,dt));
      const anticipation=ease(-.35,-.17,dt)*(1-ease(-.17,0,dt));
      let turn=-3-24*swing+4*anticipation;
      if(end!==null&&end%2===i)turn+=(-3-turn)*ease(-.16,.58,phase-end);
      at(w,i?858:83,244,1,(i?-1:1)*turn);
    });
    tail.forEach((n,i)=>{
      const z=(i+1)/12;
      at(n,...flight(Math.max(0,phase-.157*z/beat)),2.28*(1-z)+.12,0,(1-z)*.79*(1-ease(.013,.273,finish)));
    });
    at(ball,...flight(phase),1,18*sin(phase*PI));
    sparks.forEach((n,k)=>{
      const i=k%7,stop=floor(phase),u=clamp((phase-stop-.008*i)/.45);
      const a=PI*(1.08+i*.14),r=44+ease(0,1,u)*78;
      let x=(stop%2?738:203)+r*cos(a),y=192+r*sin(a),v=Math.max(0,sin(PI*u));
      if(k>=7){x=470+cos(a)*189;y=240+sin(a)*178;v*=ease(-.066,.033,finish);}
      at(n,x,y,v*(.64+(i%3)*.38),26*u,v*2);
    });
    if(finish>=.55)done();
    else requestAnimationFrame(draw);
  }
  draw(previous);
  return value=>{target=Math.max(target,clamp(value/100));};
}
