# Draws the animals' sheet. Run: python Tools/wildlife_art/draw_animals.py <folder>  -> Wildlife.png (copy to Assets/Art/Wildlife) and preview.png (coloured). Needs Pillow.
# The colours and cell heights the game uses are in WildlifeArtBuilder.cs; PAL here is only for the preview.
import sys
from drawing import *
import side_views as side, end_views as end
COLUMNS,ROWS=9,10
QUAD=('Stand','StepA','StepB')
FRAMES=[('Bird',side.bird,('Stand','StepA','StepB','WingsUp','WingsDown')),('Rabbit',side.rabbit,QUAD),('Squirrel',side.squirrel,QUAD),('Deer',side.deer,QUAD),('Wolf',side.wolf,QUAD),('Bear',side.bear,QUAD),('Deer',side.deer,('Graze',)),('Rabbit',side.rabbit,('Graze',))]
EXTRA=dict(Bird=('WingsUp','WingsDown'),Rabbit=('Graze',),Deer=('Graze',))
FRAMES=[(n,fn,fs,'') for n,fn,fs in FRAMES]
# The other views, in the order WildlifeArtBuilder lists them. New frames go at the end, so the cells before them never move.
for view,draw in (('Front',lambda n:getattr(end,n+'_front')),('Away',lambda n:lambda f:getattr(side,n)(f,True)),('Back',lambda n:getattr(end,n+'_back'))):
    FRAMES+=[(n,draw(n.lower()),QUAD+EXTRA.get(n,()),view) for n in ('Bird','Rabbit','Squirrel','Deer','Wolf','Bear')]
PAL=dict(Bird=((72,79,95),(45,50,63),(208,118,70)),Rabbit=((158,130,100),(122,96,74),(228,212,184)),Squirrel=((174,92,48),(130,64,34),(234,212,176)),
 Deer=((164,112,64),(118,78,48),(234,214,178)),Wolf=((117,121,129),(76,79,89),(202,202,198)),Bear=((100,66,46),(68,45,32),(172,132,92)))
def shade(px,p):
    from PIL import ImageChops as X
    r,g,b,a=px.split(); m=[X.add(X.add(r.point(lambda v,k=k:v*p[0][k]//255),g.point(lambda v,k=k:v*p[1][k]//255)),b.point(lambda v,k=k:v*p[2][k]//255)) for k in range(3)]
    return Image.merge('RGBA',(*m,a))
if __name__=='__main__':
    out=sys.argv[1]; cells=[(n+' '+v+f,n,fn(f).im.resize((CW,CH),Image.BOX)) for n,fn,fs,v in FRAMES for f in fs]
    sheet=Image.new('RGBA',(COLUMNS*CW,ROWS*CH))
    for k,(nm,n,im) in enumerate(cells): sheet.paste(im,((k%COLUMNS)*CW,(k//COLUMNS)*CH))
    sheet.save(out+'/Wildlife.png',optimize=True)
    pre=Image.new('RGB',(COLUMNS*240,ROWS*180),(92,108,56))
    for k,(nm,n,im) in enumerate(cells):
        t=shade(im,PAL[n]).resize((240,180),Image.LANCZOS); pre.paste(t,((k%COLUMNS)*240,(k//COLUMNS)*180),t); ImageDraw.Draw(pre).text(((k%COLUMNS)*240+6,(k//COLUMNS)*180+4),nm,fill='white')
        bb=im.getchannel('A').getbbox()
        if bb[0]<6 or bb[1]<6 or bb[2]>CW-6 or bb[3]>CH-1: print('TOUCHES EDGE',nm,bb)
    pre.save(out+'/preview.png'); print(len(cells))
