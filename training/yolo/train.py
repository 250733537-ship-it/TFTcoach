"""CPU-only training. No game screenshots as input. 8-bit procedural UI tensors with varied scales and hard negatives."""
from pathlib import Path
import os,random,time
import numpy as np
import torch,cv2,onnx
from ultralytics.nn.tasks import DetectionModel
from ultralytics.cfg import get_cfg
from ultralytics.utils.loss import v8DetectionLoss
home=Path(__file__).resolve().parent
(home/'out').mkdir(exist_ok=True)
torch.set_num_threads(5)
cv2.setNumThreads(1)
random.seed(104);torch.manual_seed(104);np.random.seed(104)
rand=random.randint
N=160
# YOLOv8 single stride-8 Detect head. The same grid handles any number of units.
cfg=dict(nc=2,backbone=[[-1,1,'Conv',[12,3,2]],[-1,1,'Conv',[24,3,2]],[-1,1,'C2f',[24,True]],[-1,1,'Conv',[32,3,2]],[-1,1,'C2f',[32,True]],[-1,1,'SPPF',[32,5]]],head=[[[5],1,'Detect',['nc']]])
model=DetectionModel(cfg,ch=3,verbose=False)
model.args=get_cfg()
model.names={0:'friendly',1:'enemy'}
model=model.to(memory_format=torch.channels_last)
loss=v8DetectionLoss(model)
def scene():
    # Height-normalized scan band at 480 px, 2x supersampling.
    im=cv2.resize(np.random.randint(12,201,(rand(3,9),rand(3,9),3),np.uint8),(N*2,N*2))
    for _ in range(32):
        x,y=rand(0,320),rand(0,320)
        c=tuple(rand(0,200) for _ in range(3))
        cv2.line(im,(x,y),(x+rand(-60,60),y+rand(-60,60)),c,rand(1,22))
    # Other colored horizontal strokes and dark rectangular HUD elements
    for _ in range(6):
        x,y=rand(0,310),rand(0,310)
        cv2.rectangle(im,(x,y),(x+rand(6,130),y+rand(1,28)),(rand(0,110),rand(0,195),rand(0,160)),-1)
    data=[]
    for _ in range(rand(1,9)):
        x,y=rand(40,275),rand(15,289)
        if any(abs(x-p[0])<74 and abs(y-p[1])<16 for p in data):continue
        w=rand(50,72); h=rand(4,6);x0=x-w//2
        t=random.choices([0,1,2],[.56,.30,.14])[0]
        c=[(rand(0,24),rand(128,242),rand(0,35)),(rand(132,231),rand(0,35),rand(0,35)),(rand(0,52),rand(127,229),rand(175,255))][t]
        y0=y-h//2
        dark=(rand(0,6),rand(4,15),rand(8,25))
        cv2.rectangle(im,(x0-4,y0-rand(1,3)),(x0+w+2,y0+h+rand(3,7)),dark,-1)
        k=random.choice([(190,143,64),(171,193,205),(255,206,40),(103,248,245)])
        for i in reversed(range(random.choice([1,1,1,2,3]))):
            x1=x0-6-4*i
            cv2.line(im,(x1-3,y+1),(x1+2,y-4),dark,6)
            cv2.line(im,(x1-3,y+1),(x1+2,y+6),dark,6)
            cv2.line(im,(x1-3,y+1),(x1+2,y-4),k,2)
            cv2.line(im,(x1-3,y+1),(x1+2,y+6),k,2)
        n=int(w*random.choice([1,1,1,.99,random.uniform(.19,.99)]))
        im[y0:y0+h,x0:x0+n]=c
        gap=rand(6,25)
        im[y0:y0+h,x0+gap:x0+n:gap]//=rand(2,5)
        if rand(0,2):im[y0+h+2:y0+h+4,x0:x0+rand(2,w)]=(3,rand(65,155),rand(150,230))
        for j in range(rand(0,3)):
            fx=x0+21*j;fy=y+9
            cv2.rectangle(im,(fx-1,fy-1),(fx+21,fy+21),(4,5,6),-1)
            im[fy:fy+20,fx:fx+20]=cv2.resize(np.random.randint(0,255,(6,6,3),np.uint8),(20,20))
        data.append((x,y,w,int(t==1)))
    if random.random()<.6:im=cv2.GaussianBlur(im,(5,5),random.uniform(.3,1.18))
    im=cv2.resize(im,(N,N),interpolation=cv2.INTER_AREA)
    return im,[[c,x/(2*N),y/(2*N),w/(2*N),14/N] for x,y,w,c in data]
start=time.time()
# cache data in RAM
S=608
imgs,ann=zip(*(scene() for _ in range(S)))
imgs=torch.from_numpy(np.stack(imgs)).float()/255.
def batch(ids):
    y=torch.tensor([[b,*g]for b,i in enumerate(ids)for g in ann[i]],dtype=torch.float32)
    return dict(img=imgs[ids].permute(0,3,1,2),batch_idx=y[:,0],cls=y[:,1:2],bboxes=y[:,2:])
opt=torch.optim.AdamW(model.parameters(),lr=.003,weight_decay=.0003)
epochs=26
sched=torch.optim.lr_scheduler.CosineAnnealingLR(opt,epochs,eta_min=.00035)
print('images',S,'labels',sum(map(len,ann)),'params',sum(t.numel()for t in model.parameters()),flush=True)
for ep in range(epochs):
    ids=np.random.permutation(576).tolist()
    model.train()
    for i in range(0,len(ids),16):
        b=batch(ids[i:i+16]);opt.zero_grad(set_to_none=True)
        l,ls=loss(model(b['img']),b)
        l.sum().backward()
        torch.nn.utils.clip_grad_norm_(model.parameters(),10)
        opt.step()
    sched.step()
    model.eval()
    with torch.no_grad():
        b=batch(list(range(576,S)))
        p=model(b['img'])[0]
        from ultralytics.utils.nms import non_max_suppression
        boxes=non_max_suppression(p,.35,.4,nc=2)
        right=total=0
        for j,pred in enumerate(boxes):
            a=np.array(ann[576+j])
            total+=len(pred)
            for r in pred:
                xy=((r[:2]+r[2:4])/2).numpy()
                if len(a) and ((np.linalg.norm(a[:,1:3]*N-xy,axis=1)<5)&(a[:,0]==float(r[5]))).any():right+=1
        print(ep+1,ls.tolist(),'matched',right,'predicted',total,'labels',len(b['cls']),'secs',round(time.time()-start,1),flush=True)
    if ep+1 in {10,18,epochs}:
        from copy import deepcopy
        export=deepcopy(model).to(memory_format=torch.contiguous_format).cpu().eval().fuse(verbose=False)
        export.model[-1].export=True;export.model[-1].format='onnx'
        dest=home/'out'/'bars.onnx'
        torch.onnx.export(export,torch.zeros([1,3,352,672]),str(dest),opset_version=13,input_names=['images'],output_names=['bars'],do_constant_folding=True)
        onnx.checker.check_model(onnx.load(str(dest)))
        print(dest.stat().st_size,flush=True)
