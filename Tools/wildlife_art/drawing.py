# The pen: one Cell a frame, in metres, with the animal standing on the bottom edge. Masks: R base, G second, B third, A shape, black = ink.
import math, sys
from PIL import Image, ImageDraw
CW,CH,SS=896,672,2
R,G,B,INK=(255,0,0,255),(0,255,0,255),(0,0,255,255),(0,0,0,255)
class Cell:
    def __init__(s,height,ink,fit=1):
        s.sx,s.lift,s.reach=1,0,height                   # a body seen from behind at an angle is the side view made shorter, its front end higher up the screen
        s.k=CH*SS/height*fit; s.w=ink/2; s.im=Image.new('RGBA',(CW*SS,CH*SS),(0,0,0,0)); s.d=ImageDraw.Draw(s.im)
    def raw(s,p): return (CW*SS/2+p[0]*s.k, CH*SS-(p[1]+s.w*1.6)*s.k)
    def turn(s,x,y): return (x*s.sx,y+max(0,x+.5*s.reach)*s.lift)
    def P(s,p): return s.raw(s.turn(*p))
    def dot(s,x,y,r,c):
        a,b=s.P((x,y)); q=r*s.k; s.d.ellipse((a-q,b-q,a+q,b+q),fill=c)
    def curve(s,pts,closed=True,n=14):
        m=len(pts); out=[]
        for i in range(m if closed else m-1):
            p0,p1,p2,p3=[pts[(i+j)%m] if closed else pts[max(0,min(m-1,i+j))] for j in (-1,0,1,2)]
            for t in range(n):
                t/=n; out.append(tuple(.5*(2*p1[a]+(p2[a]-p0[a])*t+(2*p0[a]-5*p1[a]+4*p2[a]-p3[a])*t*t+(3*p1[a]-p0[a]-3*p2[a]+p3[a])*t**3) for a in (0,1)))
        if not closed: out.append(pts[-1])
        return out
    def stroke(s,pts,w=None,c=INK):
        w=w or s.w
        for a,b in zip(pts,pts[1:]): s.cap((*a,w),(*b,w),c)
    def cap(s,a,b,c,grow=0):
        ax,ay,ar=a; bx,by,br=b; ar+=grow; br+=grow
        if ar<=0 or br<=0: return
        s.dot(ax,ay,ar,c); s.dot(bx,by,br,c); (ax,ay),(bx,by)=s.turn(ax,ay),s.turn(bx,by); l=math.hypot(bx-ax,by-ay)
        if l<1e-6: return
        nx,ny=-(by-ay)/l,(bx-ax)/l
        s.d.polygon([s.raw(p) for p in ((ax+nx*ar,ay+ny*ar),(bx+nx*br,by+ny*br),(bx-nx*br,by-ny*br),(ax-nx*ar,ay-ny*ar))],fill=c)
    def blob(s,pts,c,ink=True,smooth=True):
        q=s.curve(pts) if smooth else pts; s.d.polygon([s.P(p) for p in q],fill=c)
        if ink: s.stroke(q+[q[0]])
    def patch(s,pts,c): s.blob(pts,c,False)
    def line(s,pts,w=.8): s.stroke(s.curve(pts,False),s.w*w)
    def melt(s,hip,r,a0,a1,c):             # rubs out part of a joint's outline, so the limb grows out of the body
        for t in range(41):
            a=math.radians(a0+(a1-a0)*t/40); s.dot(hip[0]+r*math.cos(a),hip[1]+r*math.sin(a),s.w*(1.5 if 1<t<39 else 1.0),c)
    def limb(s,j,c,open_top=0):           # j = [(x,y,r)...], drawn as one sausage; open_top lets the first joint melt into the body
        for a,b in zip(j,j[1:]): s.cap(a,b,INK,s.w)
        for a,b in zip(j,j[1:]): s.cap(a,b,c,-s.w)
        if open_top: x,y,r=j[0]; s.dot(x,y+r*.18,r*open_top,c)
def ik(hip,foot,l1,l2,bend):
    dx,dy=foot[0]-hip[0],foot[1]-hip[1]; d=min(math.hypot(dx,dy),(l1+l2)*.999); a=(l1*l1-l2*l2+d*d)/(2*d); h=math.sqrt(max(0,l1*l1-a*a)); l=math.hypot(dx,dy)
    ux,uy=dx/l,dy/l; return (hip[0]+ux*a-uy*h*bend,hip[1]+uy*a+ux*h*bend),(hip[0]+ux*d,hip[1]+uy*d)
def leg(c,hip,foot,l1,l2,bend,r,col,toe,open_top=0,paw=None):
    k,f=ik(hip,foot,l1,l2,bend); a=paw if paw is not None else 0
    t=(f[0]+toe*math.cos(a),f[1]+toe*math.sin(a)); c.limb([(*hip,r[0]),(*k,r[1]),(*f,r[2]),(*t,r[2]*.92)],col,open_top); return f,t
F={'Stand':0,'StepA':1,'StepB':2,'Graze':0}   # grazing stands on the standing legs
def mv(pts,dx,dy,rot=0,piv=(0,0)):
    ca,sa=math.cos(rot),math.sin(rot); return [(piv[0]+(x-piv[0])*ca-(y-piv[1])*sa+dx,piv[1]+(x-piv[0])*sa+(y-piv[1])*ca+dy) for x,y in pts]
def sym(half): return half+[(-x,y) for x,y in half[::-1] if abs(x)>1e-6]     # the right half from top to bottom -> the whole outline
