/* Original, locally generated extruded geometry. No remote code, fonts or images. */
(function () {
    'use strict';
    if(window.Comfort67)return;
    var current=null,mesh=null;
    var DURATION=30000,FRAME=34;
    function now(){return Date.now?Date.now():(new Date()).getTime();}
    function clamp(value,low,high){return Math.max(low,Math.min(high,value));}
    function smooth(value){value=clamp(value,0,1);return value*value*(3-2*value);}
    function point(x,y){return [x,y];}
    function curve(points,a,b,c,count){
        var p=points[points.length-1],i,t,u;
        for(i=1;i<=count;i++){
            t=i/count;u=1-t;
            points.push(point(u*u*u*p[0]+3*u*u*t*a[0]+3*u*t*t*b[0]+t*t*t*c[0],u*u*u*p[1]+3*u*u*t*a[1]+3*u*t*t*b[1]+t*t*t*c[1]));
        }
    }
    function six(){
        var outer=[point(-0.20,-1.47)];
        curve(outer,point(-0.65,-1.75),point(-1.30,-1.56),point(-1.60,-1.02),7);
        curve(outer,point(-1.87,-0.56),point(-1.92,0.19),point(-1.74,0.83),7);
        curve(outer,point(-1.56,1.43),point(-0.91,1.65),point(-0.38,1.32),7);
        curve(outer,point(0.12,1.03),point(0.26,0.34),point(-0.02,-0.16),7);
        curve(outer,point(-0.27,-0.62),point(-0.86,-0.77),point(-1.27,-0.40),7);
        curve(outer,point(-1.22,-0.88),point(-0.91,-1.16),point(-0.57,-1.10),7);
        curve(outer,point(-0.44,-1.09),point(-0.36,-1.04),point(-0.28,-1.00),3);
        outer.push(point(-0.04,-1.35));
        var hole=[],i,t;
        for(i=0;i<28;i++){
            t=i*Math.PI*2/28;
            hole.push(point(-0.86+0.42*Math.cos(t),0.46+0.51*Math.sin(t)));
        }
        return [outer,hole];
    }
    function seven(){
        // A broad cap and angled descending stem keep the silhouette readable
        // throughout the orbit, including a glance from either side in VR.
        return [[point(0.46,-1.51),point(2.39,-1.51),point(2.39,-1.02),point(1.17,1.49),point(0.51,1.49),point(1.75,-0.97),point(0.46,-0.97)]];
    }
    function triangle(target,a,b,c,colour,kind){target.push({p:[a,b,c],colour:colour,kind:kind});}
    function vertex(p,z){return [p[0],p[1],z];}
    function inset(contour,hole){
        var x=0,y=0,i,dx,dy,length,out=[];
        for(i=0;i<contour.length;i++){x+=contour[i][0];y+=contour[i][1];}
        x/=contour.length;y/=contour.length;
        for(i=0;i<contour.length;i++){
            dx=x-contour[i][0];dy=y-contour[i][1];length=Math.sqrt(dx*dx+dy*dy)||1;
            out.push(point(contour[i][0]+dx/length*(hole?-0.037:0.037),contour[i][1]+dy/length*(hole?-0.037:0.037)));
        }
        return out;
    }
    function faces(target,contours,z,colour,kind){
        // Scanline trapezoids tessellate the original concave outline and the
        // counter of the 6 without relying on a browser tessellator or WebGL.
        var levels=[],edges=[],i,j,k,p,q,ys,y0,y1,mid,active,left,right,a,b,c,d;
        for(i=0;i<contours.length;i++)for(j=0;j<contours[i].length;j++){
            p=contours[i][j];q=contours[i][(j+1)%contours[i].length];
            levels.push(p[1]);
            if(Math.abs(p[1]-q[1])>0.000001)edges.push({a:p,b:q});
        }
        levels.sort(function(a,b){return a-b;});ys=[];
        for(i=0;i<levels.length;i++)if(i===0||Math.abs(levels[i]-levels[i-1])>0.000001)ys.push(levels[i]);
        function at(edge,y){return edge.a[0]+(edge.b[0]-edge.a[0])*(y-edge.a[1])/(edge.b[1]-edge.a[1]);}
        for(i=0;i<ys.length-1;i++){
            y0=ys[i];y1=ys[i+1];mid=(y0+y1)/2;active=[];
            for(j=0;j<edges.length;j++)if(mid>Math.min(edges[j].a[1],edges[j].b[1])&&mid<Math.max(edges[j].a[1],edges[j].b[1]))active.push(edges[j]);
            active.sort(function(a,b){return at(a,mid)-at(b,mid);});
            for(k=0;k+1<active.length;k+=2){
                left=active[k];right=active[k+1];
                a=[at(left,y0),y0,z];b=[at(right,y0),y0,z];c=[at(right,y1),y1,z];d=[at(left,y1),y1,z];
                triangle(target,a,b,c,colour,kind);triangle(target,a,c,d,colour,kind);
            }
        }
    }
    function extrude(target,contours,colour){
        var front=[],depth=0.34,bevel=0.045,i,j,a,b,ia,ib;
        for(i=0;i<contours.length;i++)front.push(inset(contours[i],i>0));
        faces(target,front,depth,colour,'front');faces(target,contours,-depth,colour,'back');
        for(i=0;i<contours.length;i++)for(j=0;j<contours[i].length;j++){
            a=contours[i][j];b=contours[i][(j+1)%contours[i].length];ia=front[i][j];ib=front[i][(j+1)%front[i].length];
            triangle(target,vertex(a,-depth),vertex(b,-depth),vertex(b,depth-bevel),colour,'side');
            triangle(target,vertex(a,-depth),vertex(b,depth-bevel),vertex(a,depth-bevel),colour,'side');
            triangle(target,vertex(a,depth-bevel),vertex(b,depth-bevel),vertex(ib,depth),colour,'bevel');
            triangle(target,vertex(a,depth-bevel),vertex(ib,depth),vertex(ia,depth),colour,'bevel');
        }
    }
    function makeMesh(){
        var result=[];
        extrude(result,six(),[169,218,231]);extrude(result,seven(),[210,185,248]);
        return result;
    }
    function rotate(p,yaw,pitch,roll){
        var x=p[0]-0.25,y=p[1],z=p[2],a=x*Math.cos(yaw)+z*Math.sin(yaw),b=-x*Math.sin(yaw)+z*Math.cos(yaw);
        x=a;z=b;a=y*Math.cos(pitch)-z*Math.sin(pitch);b=y*Math.sin(pitch)+z*Math.cos(pitch);y=a;z=b;
        a=x*Math.cos(roll)-y*Math.sin(roll);b=x*Math.sin(roll)+y*Math.cos(roll);
        return [a,b,z];
    }
    function colour(rgb,value){return 'rgb('+Math.round(clamp(rgb[0]*value,0,255))+','+Math.round(clamp(rgb[1]*value,0,255))+','+Math.round(clamp(rgb[2]*value,0,255))+')';}
    function ellipse(ctx,x,y,rx,ry,centre,edge){
        ctx.save();ctx.translate(x,y);ctx.scale(rx,ry);
        var gradient=ctx.createRadialGradient(0,0,0,0,0,1);
        gradient.addColorStop(0,centre);gradient.addColorStop(1,edge);
        ctx.beginPath();ctx.arc(0,0,1,0,Math.PI*2);ctx.fillStyle=gradient;ctx.fill();ctx.restore();
    }
    function backdrop(ctx,w,h,time){
        ctx.fillStyle='#141923';ctx.fillRect(0,0,w,h);
        var g=ctx.createRadialGradient(w*0.47,h*0.42,0,w*0.47,h*0.42,w*0.58);
        g.addColorStop(0,'#344053');g.addColorStop(0.52,'#212735');g.addColorStop(1,'#141923');
        ctx.fillStyle=g;ctx.fillRect(0,0,w,h);
        // Stable broad lights, rather than flashing stars or a strobe effect.
        ellipse(ctx,w*0.22,h*0.34,w*0.38,h*0.56,'rgba(91,183,198,0.12)','rgba(91,183,198,0)');
        ellipse(ctx,w*0.79,h*0.42,w*0.42,h*0.58,'rgba(155,116,217,0.16)','rgba(155,116,217,0)');
        ctx.strokeStyle='rgba(163,185,217,0.08)';ctx.lineWidth=1;
        var i,y,spread;
        for(i=0;i<6;i++){
            y=h*(0.73+i*i*0.008);
            ctx.beginPath();ctx.moveTo(0,y);ctx.lineTo(w,y);ctx.stroke();
        }
        for(i=-5;i<=5;i++){
            spread=i*w*0.09;ctx.beginPath();ctx.moveTo(w*0.5+spread*0.28,h*0.73);ctx.lineTo(w*0.5+spread*1.5,h);ctx.stroke();
        }
        ellipse(ctx,w*0.51,h*0.81,w*0.35,h*0.075,'rgba(0,0,0,0.46)','rgba(0,0,0,0)');
        // Two continuously drifting orbit lines provide a quiet sense of scale.
        ctx.strokeStyle='rgba(182,198,224,0.11)';ctx.lineWidth=1.2;
        var angle=-0.30+Math.sin(time*0.13)*0.04,x,yy,a;
        ctx.beginPath();
        // Project the arc into pixel coordinates, retaining a one-pixel stroke.
        // Scaling a canvas path would also scale lineWidth into a wide band.
        for(i=0;i<=64;i++){
            a=0.13+(Math.PI*1.18-0.13)*i/64;x=Math.cos(a)*w*0.40;yy=Math.sin(a)*h*0.21;
            x=w*0.50+x*Math.cos(angle)-yy*Math.sin(angle);y=h*0.52+Math.cos(a)*w*0.40*Math.sin(angle)+yy*Math.cos(angle);
            if(i===0)ctx.moveTo(x,y);else ctx.lineTo(x,y);
        }
        ctx.stroke();
    }
    function render(state,elapsed){
        var ctx=state.context,w=state.canvas.width,h=state.canvas.height,t=elapsed/1000;
        backdrop(ctx,w,h,t);
        var entrance=smooth(elapsed/650),exit=smooth((DURATION-elapsed)/450),size=(0.88+entrance*0.12)*exit;
        var spin=state.reducedMotion?0:smooth(((t%9)-7.0)/1.8)*Math.PI*2;
        var yaw=-0.30+(state.reducedMotion?0:Math.sin(t*0.65)*0.38)+spin,pitch=-0.08+(state.reducedMotion?0:Math.sin(t*0.43)*0.12),roll=-0.055+(state.reducedMotion?0:Math.sin(t*0.37)*0.025);
        var focal=Math.min(w/5.8,h/4.9)*7.7*size,facesOut=[],i,j,face,p,a,b,u,v,nx,ny,nz,length,light,points,projected,depth;
        for(i=0;i<mesh.length;i++){
            face=mesh[i];points=[];depth=0;projected=[];
            for(j=0;j<3;j++){
                p=rotate(face.p[j],yaw,pitch,roll);points.push(p);depth+=p[2];
                projected.push([w*0.5+p[0]*focal/(7.7-p[2]),h*(0.48+(state.reducedMotion?0:Math.sin(t*1.15)*0.012))+p[1]*focal/(7.7-p[2])]);
            }
            a=points[0];b=points[1];p=points[2];u=[b[0]-a[0],b[1]-a[1],b[2]-a[2]];v=[p[0]-a[0],p[1]-a[1],p[2]-a[2]];
            nx=u[1]*v[2]-u[2]*v[1];ny=u[2]*v[0]-u[0]*v[2];nz=u[0]*v[1]-u[1]*v[0];length=Math.sqrt(nx*nx+ny*ny+nz*nz);
            if(length<0.000001)continue;
            // Double-sided tessellation also keeps the open counter correct
            // while the numerals turn; depth sorting hides their rear surfaces.
            nx/=length;ny/=length;nz/=length;
            if(nz<0){nx=-nx;ny=-ny;nz=-nz;}
            light=0.44+Math.max(0,-nx*0.38-ny*0.44+nz*0.80)*0.59;
            if(face.kind==='side')light*=0.61;
            else if(face.kind==='bevel')light=Math.min(1.16,light*1.11);
            else if(face.kind==='back')light*=0.72;
            facesOut.push({p:projected,z:depth/3,fill:colour(face.colour,light)});
        }
        facesOut.sort(function(a,b){return a.z-b.z;});
        ctx.lineWidth=0.45;ctx.lineJoin='round';ctx.globalAlpha=entrance*exit;
        for(i=0;i<facesOut.length;i++){
            face=facesOut[i];ctx.beginPath();ctx.moveTo(face.p[0][0],face.p[0][1]);ctx.lineTo(face.p[1][0],face.p[1][1]);ctx.lineTo(face.p[2][0],face.p[2][1]);ctx.closePath();
            ctx.fillStyle=face.fill;ctx.strokeStyle=face.fill;ctx.fill();ctx.stroke();
        }
        ctx.globalAlpha=1;
    }
    function stop(reason){
        var state=current;if(!state)return;
        current=null;
        if(state.timer!==null)clearTimeout(state.timer);
        document.removeEventListener('keydown',state.key,true);
        document.removeEventListener('visibilitychange',state.visibility,false);
        window.removeEventListener('beforeunload',state.unload,false);
        if(state.stage.parentNode)state.stage.parentNode.removeChild(state.stage);
        state.canvas.width=1;state.canvas.height=1;
        if(state.onStop)try{state.onStop(reason||'cancel');}catch(ignored){}
    }
    function start(options){
        options=options||{};
        if(current)return true;
        // The support action is part of the main menu only; login/keyboard/HUD
        // contexts cannot create a layer over sensitive or gameplay input.
        if(window.__comfortContext && window.__comfortContext!=='main')return false;
        var parent=options.root||document.querySelector('.wrapper');
        if(!parent || !parent.appendChild || document.hidden)return false;
        var stage=document.createElement('div'),canvas=document.createElement('canvas'),ctx,bounds;
        try{
            ctx=canvas.getContext&&canvas.getContext('2d');
            if(!ctx || typeof ctx.createRadialGradient!=='function' || typeof ctx.arc!=='function' || typeof ctx.save!=='function')return false;
            bounds=parent.getBoundingClientRect();
        }catch(unavailable){return false;}
        if(!bounds || typeof bounds.width!=='number' || typeof bounds.height!=='number' || !isFinite(bounds.width) || !isFinite(bounds.height) || bounds.width<1 || bounds.height<1)return false;
        var ratio=Math.min(1280/bounds.width,720/bounds.height,1);
        canvas.width=Math.max(1,Math.round(bounds.width*ratio));canvas.height=Math.max(1,Math.round(bounds.height*ratio));
        stage.id='comfort-67-stage';stage.setAttribute('aria-label','67');
        stage.style.cssText='position:absolute;left:0;top:0;width:100%;height:100%;z-index:1000;overflow:hidden;background-color:#141923;pointer-events:auto;border-radius:22px;';
        canvas.style.cssText='position:absolute;left:0;top:0;width:100%;height:100%;pointer-events:none;';
        stage.appendChild(canvas);
        var state={stage:stage,canvas:canvas,context:ctx,parent:parent,started:now(),timer:null,reducedMotion:options.reducedMotion===true,onStop:typeof options.onStop==='function'?options.onStop:null};
        state.key=function(event){if(event.key==='Escape'||event.keyCode===27||event.which===27)stop('escape');};
        state.visibility=function(){if(document.hidden)stop('hidden');};
        state.unload=function(){stop('unload');};
        function tick(){
            if(current!==state)return;
            if(document.hidden || !stage.parentNode){stop('hidden');return;}
            try{
                if(document.documentElement && typeof document.documentElement.contains==='function' && !document.documentElement.contains(parent)){stop('hidden');return;}
            }catch(detachedError){stop('unavailable');return;}
            var elapsed=now()-state.started;
            if(elapsed>=DURATION){stop('complete');return;}
            try{render(state,elapsed);}catch(error){stop('unavailable');return;}
            if(current===state)state.timer=setTimeout(tick,FRAME);
        }
        try{
            if(!mesh)mesh=makeMesh();
            current=state;parent.appendChild(stage);
            document.addEventListener('keydown',state.key,true);
            document.addEventListener('visibilitychange',state.visibility,false);
            window.addEventListener('beforeunload',state.unload,false);
            tick();
            return current===state;
        }catch(error){
            if(current===state)stop('unavailable');
            else if(stage.parentNode)stage.parentNode.removeChild(stage);
            return false;
        }
    }
    window.Comfort67={start:start,stop:stop,isActive:function(){return current!==null;}};
})();
