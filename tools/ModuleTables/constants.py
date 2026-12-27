# Looks for every long constant of the library in the exe: in its code (movz and movk) or in its data. What is left is a mask that the compiler builds in another way, or an address in a text.
# usage: constants.py <image>.bin
import os,sys,re,glob,struct,numpy as np
d=open(sys.argv[1],'rb').read(); w=np.frombuffer(d[:len(d)&~3],'<u4'); have=set(); reg={}
op=w&0x7f800000; idx=np.nonzero((op==0x52800000)|(op==0x72800000)|(op==0x12800000))[0]; last={}
for i in idx.tolist():
    x=int(w[i]); r=x&31; hw=x>>21&3; imm=(x>>5&0xffff)<<16*hw; k=x&0x7f800000; sf=x>>31; m=(1<<64)-1 if sf else 0xffffffff
    if k==0x52800000: v=imm
    elif k==0x12800000: v=~imm&m
    else:
        if r not in last or i-last[r][1]>40: continue
        v=last[r][0]&~(0xffff<<16*hw)|imm
    last[r]=(v,i); have.add(v); have.add(-v&(1<<64)-1); have.add(~v&(1<<64)-1)
R=os.path.join(os.path.dirname(os.path.abspath(__file__)),'..','..','src',''); n=0
for f in glob.glob(R+'**/*.cs',recursive=True):
    if 'obj' in f: continue
    for no,l in enumerate(open(f,encoding='utf8'),1):
        code=l.split('//')[0]
        for h in re.findall(r'(?<![\w])0x([0-9a-fA-F]{7,16})(?!\w)',code):
            v=int(h,16)
            if v.bit_count()<6: continue
            n+=1
            if v in have or (v|0) in have: continue
            b=struct.pack('<Q' if v>>32 else '<I',v)
            if v>>32 and b in d: continue
            alt=[v-1,v+1]
            print(f[len(R):],no,hex(v),'in data' if b in d else 'NOT FOUND', 'neighbour' if any(a in have for a in alt) else '')
print(n,'constants')
