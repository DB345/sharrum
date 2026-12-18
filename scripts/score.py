"""Render the original Meridian score and interface cues with NumPy, SciPy and FFmpeg."""
from pathlib import Path
import subprocess
import numpy as np
from scipy import signal

OUT = Path(__file__).resolve().parents[1]/'client/audio'
OUT.mkdir(exist_ok=True)
R = 32000
rng = np.random.default_rng(1999)
tau = np.pi*2

def start(seconds):
    global mix
    mix = np.zeros((round(seconds*R),2))

def layer(at,x,pan):
    n = len(mix)
    i = int(at*R)%n
    v = x[:,None]*np.sqrt([1-pan,1+pan])
    count = min(n-i,len(v))
    mix[i:i+count] += v[:count]
    if count<len(v): mix[:len(v)-count] += v[count:]

def note(at,midi,duration,vel,voice,pan=0):
    t = np.arange(round(duration*R))/R
    f = 440*2**((midi-69)/12)
    phase = tau*f*t
    if voice == 'felt':
        env = (1-np.exp(-t*220))*np.exp(-t*1.8)
        x = np.sin(phase)+.34*np.sin(2.002*phase)+.16*np.sin(3.01*phase)*np.exp(-4*t)+.08*np.sin(5.04*phase)*np.exp(-9*t)
    elif voice == 'bell':
        env = (1-np.exp(-t*130))*np.exp(-t*2.6)
        x = np.sin(phase)+.32*np.sin(2.004*phase)+.13*np.sin(4.19*phase)*np.exp(-t*4)
    elif voice == 'pulse':
        env = (1-np.exp(-t*60))*np.exp(-t*6)
        x = np.sin(phase)+.5*np.sin(2*phase)+.22*np.sin(3*phase)
    else:
        env = np.sin(np.pi*t/duration)**.85
        phase += .12*np.sin(30*t+pan*6)
        x = sum(np.sin(phase*h+rng.uniform(0,tau))/h**1.6 for h in range(1,7))
        x += .59*np.sin(phase*1.0035)+.49*np.sin(phase*.997)
    layer(at,x*env*vel*np.clip((duration-t)*14,0,1),pan)

def hit(at,duration,pitch,amp,pan=0,cutoff=430):
    t = np.arange(round(duration*R))/R
    noise = signal.sosfilt(signal.butter(2,cutoff,fs=R,output='sos'),rng.normal(size=len(t)))
    x = .48*np.sin(tau*pitch*(t+.024*(1-np.exp(-42*t))))+noise*2.4
    layer(at,amp*x*np.exp(-t*6/duration)*np.minimum(1,t*600),pan)

def save(name,room,peak):
    for ch in range(2):
        t = np.arange(round(room*R))/R
        ir = rng.normal(size=len(t))*np.exp(-6*t/room)
        ir[:500] = 0
        ir *= .53/np.linalg.norm(ir)
        wet = signal.fftconvolve(mix[:,ch],ir)
        mix[:,ch] += wet[:len(mix)]
        if name in ('Dawn','Accord','Frontier'):
            mix[:len(wet)-len(mix),ch] += wet[len(mix):]
    x = np.tanh(mix*(.96/np.max(abs(mix))))*peak
    subprocess.run(['ffmpeg','-loglevel','error','-y','-f','f32le','-ar',str(R),'-ac','2','-i','-','-c:a','libvorbis','-q:a','4',str(OUT/(name+'.ogg'))],input=x.astype('<f4').tobytes(),check=True)

# Sixteen 4/4 bars. The opening descending fourth returns above the final cadence.
voicings = [(38,45,53,57,64),(34,41,50,57,62),(41,48,53,57,60),(36,43,52,55,62),
            (31,43,50,58,65),(33,40,52,57,60),(29,41,48,57,64),(33,45,52,55,61)]
melody = [74,69,72,77,76,72,69,67,70,74,81,79,77,74,72,69]
for name,order,beat in [('Dawn',[0,1,2,3,4,0,1,7,0,2,3,5,4,1,7,0],.84),
                        ('Accord',[2,6,1,3,2,5,4,3,6,3,0,1,4,5,1,3],1.0),
                        ('Frontier',[0,0,1,7,0,4,1,7,0,3,4,5,1,4,7,7],.68)]:
    start(64*beat)
    for bar,k in enumerate(order):
        chord = voicings[k]
        at = bar*beat*4
        intensity = .65+.34*np.sin(np.pi*bar/16)
        for j,pitch in enumerate(chord):
            note(at-beat*.64,pitch,beat*5.75,(.24 if j else .40)*intensity,'bow',[-.04,.24,-.51,.55,-.24][j])
        for j in range(8):
            if name=='Accord' and j in (1,4,7): continue
            pitch = chord[[1,2,3,4,2,3,4,3][j]]
            note(at+j*beat*.5,pitch+(12 if name!='Frontier' else 0),beat*1.9,.17 if j%2 else .24,'pulse' if name=='Frontier' else 'felt',.34*np.cos(j*2))
        if bar%4!=3:
            pitch = melody[bar] if name=='Dawn' else chord[3]+12
            note(at,pitch,beat*3.8,.31,'felt',-.18)
            note(at+beat*2.5,chord[4]+12,beat*2.4,.15,'bell',.4)
            if bar>=6: note(at-beat*.25,pitch-12,beat*4.1,.19,'bow',-.25)
        if name=='Frontier' or (name=='Dawn' and 4<=bar<14):
            for j in ([0,1.5,2,3.5] if name=='Frontier' else [0,3.5]):
                hit(at+j*beat,1.45 if j==0 else .68,52 if j==0 else 78,.56 if j==0 else .25)
            if name=='Frontier':
                for j in (1,3,3.25): hit(at+j*beat,.23,151,.11,.42,2700)
    save(name,2.6,.93)
for name,keys in {'Click':[74],'Alert':[69,76,81],'Intel':[83,81,76],'Convoy':[50,57],'Province':[62,69],'Army':[50,53,57],'Join':[62,69,74]}.items():
    start(.14 if name=='Click' else 1.55)
    hit(0,.074,236,.22,0,1950)
    for j,key in enumerate(keys):
        note(.004+j*.118,key,.115 if name=='Click' else 1.08,.34,'pulse' if name in ('Click','Army') else 'bell',.13*j)
    save(name,.09 if name=='Click' else .51,.61)
for name,dur,hits in [('Battle',2.8,[0,.38,.89,1.42]),('Strike',2.1,[0,.13]),('Nuclear',6,[0,.16,.66,1.37])]:
    start(dur)
    for j,at in enumerate(hits):
        hit(at,(dur-at)*.94,44+7*j,.78/(1+j*.32),.26*(-1)**j,340)
        hit(at,.26,101,.32,0,2300)
    save(name,1.1,.83)
