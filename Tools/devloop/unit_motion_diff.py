import os,sys
from PIL import Image
import numpy as np
a,b=sys.argv[1],sys.argv[2]
def classes(img):
    r,g,b_=img[...,0].astype(int),img[...,1].astype(int),img[...,2].astype(int)
    c=np.zeros(r.shape,dtype=np.uint8)
    c[(r>200)&(g<140)&(b_>120)]=1            # pink jacket
    c[(b_>150)&(r<130)&(g<140)]=2            # blue trousers
    c[(g>180)&(b_>170)&(r<150)]=3            # cyan hands/feet
    c[(r>225)&(g>210)&(b_>195)]=4            # cream head/bulge
    c[(r>150)&(g<110)&(b_<110)]=5            # red eyebrows
    c[(r>100)&(r<190)&(g<110)&(b_>140)]=6    # purple neck
    return c
rows=[]
for f in sorted(os.listdir(a)):
    if not f.endswith('.png') or not os.path.exists(os.path.join(b,f)): continue
    x=classes(np.asarray(Image.open(os.path.join(a,f)).convert('RGB')))
    y=classes(np.asarray(Image.open(os.path.join(b,f)).convert('RGB')))
    worst=(0,0,-1,(0,0))
    for cidx in range(8):
        cx=x[:,cidx*256:cidx*256+200]; cy=y[:,cidx*256:cidx*256+200]
        best=None
        for dy in range(-4,5):
            for dx in range(-4,5):
                sy=np.roll(np.roll(cy,dy,axis=0),dx,axis=1)
                both=(cx>0)|(sy>0)
                mism=int(((cx!=sy)&both).sum()); tot=int(both.sum())
                if best is None or mism<best[0]: best=(mism,tot,(dx,dy))
        frac=best[0]/max(best[1],1)
        if frac>worst[0]: worst=(frac,best[0],cidx,best[2])
    rows.append((round(worst[0],4),worst[1],worst[2],worst[3],f))
rows.sort(reverse=True)
for r in rows[:8]: print(r)
print('clips',len(rows),'max mismatch fraction',rows[0][0])
