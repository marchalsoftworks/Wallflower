import numpy as np, struct
from PIL import Image
from numba import njit
from pathlib import Path
pal=np.array([(v>>8&15,v>>4&15,v&15) for v in struct.unpack('<16H',Path(str(Path(__file__).with_name('GS_Palette.bin'))).read_bytes()[:32])])*17./255
colors=np.array([[pal[[8,12,0,4][p]+(v>>(6-2*p)&3)] for p in range(4)] for v in range(256)])
means=colors.mean(1); residual=colors-means[:,None,:]; texture=((residual[:,:,0]-residual[:,:,1])**2+(residual[:,:,2]-residual[:,:,1])**2).mean(1)
@njit
def convert(src,colors,means,residual,texture,old=False,diffusion=.5):
 h,w,_=src.shape; errors=np.zeros((h,w//4,3)); out=np.zeros((h,w//4),np.uint8)
 for y in range(h):
  direction=1 if y%2==0 else -1
  for n in range(w//4):
   x=n if direction==1 else w//4-1-n
   pix=src[y,x*4:x*4+4]; target=np.zeros(3)
   for c in range(3): target[c]=pix[:,c].mean()
   want=np.minimum(1,np.maximum(0,target+errors[y,x]))
   edge=0.
   for p in range(3):
    for c in range(3): edge=max(edge,abs(pix[p,c]-pix[p+1,c]))
   chroma=target.max()-target.min(); best=0; bestcost=1e9
   for v in range(256):
    r,g,b=want-means[v]; l=.2126*r+.7152*g+.0722*b
    if old:
     cost=3*l*l+1.2*(r*r+g*g+b*b)
     ar,ab=means[v,0]-means[v,1],means[v,2]-means[v,1]
     cost+=.2*.25*max(0,1-chroma/(24/255))*(ar*ar+ab*ab)
     for p in range(4):
      rr,gg,bb=pix[p]-colors[v,p]; ll=.2126*rr+.7152*gg+.0722*bb
      cost+=(.025+.16*min(1,edge/(80/255)))*ll*ll
     for p in range(3):
      rr,gg,bb=colors[v,p]-colors[v,p+1]; ll=.2126*rr+.7152*gg+.0722*bb
      cost+=.15*.003*(ll*ll+.15*((rr-gg)**2+(bb-gg)**2))
    else:
     cost=r*r+g*g+b*b+.4*l*l+.008*(1-chroma)*texture[v]
     # Detail and phase distribution are weak terms, not competing color objectives.
     for p in range(4):
      rr,gg,bb=(pix[p]-target)-residual[v,p]; ll=.2126*rr+.7152*gg+.0722*bb
      cost+=.012*edge*ll*ll
      if y>0:
       oldv=out[y-1,x]; rr,gg,bb=residual[v,p]+residual[oldv,p]
       cost+=.0015*(rr*rr+gg*gg+bb*bb)
     cost+=1e-9*((v*73+x*19+y*31)&255)
    if cost<bestcost: bestcost=cost;best=v
   out[y,x]=best
   e=(want-means[best])*diffusion
   if not old: e=np.minimum(.25,np.maximum(-.25,e))
   if 0<=x+direction<w//4: errors[y,x+direction]+=e*7/16
   if y+1<h:
    if 0<=x-direction<w//4:errors[y+1,x-direction]+=e*3/16
    errors[y+1,x]+=e*5/16
    if 0<=x+direction<w//4:errors[y+1,x+direction]+=e/16
 return out
src=np.asarray(Image.open(str(Path(__file__).with_name('reference_source.png'))).convert('RGB').resize((640,200),Image.Resampling.NEAREST))/255.
lum=src@np.array([.2126,.7152,.0722]); adjusted=np.round(255*np.clip((lum[:,:,None]+(src-lum[:,:,None])*.9-.5)*.9+.5+8/255,0,1)**(100/120))/255
for old in (True,False):
 out=convert(adjusted,colors,means,residual,texture,old,1.0)
 decoded=colors[out].reshape(200,640,3)
 # 8x4 region means in RGB code values, as a stated proxy, not CRT measurement.
 avg=lambda x:x.reshape(50,4,80,8,3).mean((1,3))
 rmse=np.sqrt(np.mean((avg(decoded)-avg(adjusted))**2))*255
 print('old' if old else 'new', 'RMSE',rmse, 'distinct bytes',len(np.unique(out)),flush=True)
 if not old:
  Path(str(Path(__file__).with_name('model_output.raw'))).write_bytes(out.tobytes()); Image.fromarray(np.uint8(decoded*255)).resize((640,400),Image.Resampling.NEAREST).save(str(Path(__file__).with_name('model_raw.png'))); Image.fromarray(np.uint8(avg(decoded)*255)).resize((640,400),Image.Resampling.BILINEAR).save(str(Path(__file__).with_name('model_average.png')))
