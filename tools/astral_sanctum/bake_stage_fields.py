"""Author the linear data lookups used by the battle stage (Python + numpy + Pillow).
No noise generation or warmup is required by the game. Keep shader atlas constants in sync.
"""
from pathlib import Path
import sys
import numpy as np
from PIL import Image

OUT = Path(__file__).resolve().parents[2] / 'asset/Environment/AstralSanctum/Realtime/Fields'
OUT.mkdir(exist_ok=True)

def fract(x): return x - np.floor(x)

def hash31(x, y, z):
    x,y,z = (fract(q.astype(np.float32)*np.float32(.1031)) for q in (x,y,z))
    t = x*(y+33.33)+y*(z+33.33)+z*(x+33.33)
    return fract(((x+t)+(y+t))*(z+t))

def noise(x,y,z,period=None):
    x,y,z = np.broadcast_arrays(*(np.asarray(c,dtype=np.float32) for c in (x,y,z)))
    a,b,c = (np.floor(q).astype(np.int32) for q in (x,y,z))
    u,v,w = (q*q*(3-2*q) for q in (fract(x),fract(y),fract(z)))
    def h(i,j,k):
        coord=(a+i,b+j,c+k)
        return hash31(*(n%period if period else n for n in coord))
    def lerp(l,r,t):return l+(r-l)*t
    return lerp(lerp(lerp(h(0,0,0),h(1,0,0),u),lerp(h(0,1,0),h(1,1,0),u),v),lerp(lerp(h(0,0,1),h(1,0,1),u),lerp(h(0,1,1),h(1,1,1),u),v),w)

def fbm(x,y,z,period=None):
    result, weight = 0., .53
    for octave in range(4):
        result += weight*noise(x,y,z,period << octave if period else None)
        f=2 if period else 2.09
        x,y,z=x*f+7.3,y*f+2.6,z*f+5.1
        weight*=.47
    return result

def u8(a): return (np.clip(a,0,1)*255+.5).astype(np.uint8)

def bake_cloud_volume():
    # R: density. G: offset-lighting difference. B: detail. Wrap the one-texel gutters.
    N, P, cols = 96, 16, 12
    axis=np.arange(N,dtype=np.float32)*P/N; x,y=np.meshgrid(axis,axis)
    atlas=np.empty(((N//cols)*(N+2),cols*(N+2),3),dtype=np.uint8)
    for i,z in enumerate(axis):
        n=fbm(x,y,z,P)
        shade=.50+3.1*(n-fbm(x-.22,y+.28,z+.09,P))
        detail=fbm(x*2+4.2,y*2+4.2,z*2+4.2,P)
        tile=np.pad(u8(np.stack([n,shade,detail],axis=-1)),((1,1),(1,1),(0,0)),mode='wrap')
        ox=(i%cols)*(N+2); oy=(i//cols)*(N+2)
        atlas[oy:oy+N+2,ox:ox+N+2]=tile
    Image.fromarray(atlas).save(OUT/'cloud_volume.png', optimize=True)


def bake_stone_relief():
    size = 1024
    axis = np.arange(size, dtype=np.float32) / size
    x, y = np.meshgrid(axis, axis, sparse=True)
    grain = 0.5 + sum(
        amplitude * (noise(x * period + 0.37, y * period + 0.68, depth, period) - 0.5)
        for period, depth, amplitude in [(44, 12.9, 0.34), (97, 9.7, 0.43), (209, 5.2, 0.32)]
    )
    pits = np.zeros((size, size), dtype=np.float32)
    rng = np.random.default_rng(729641)
    for count, width in [(420, (3.0, 10.0)), (80, (10.0, 21.0))]:
        for _ in range(count):
            center_x, center_y = rng.uniform(0, size, 2)
            x_radius = rng.uniform(*width)
            y_radius = x_radius * rng.uniform(0.55, 1.0)
            phase = rng.uniform(0, 2 * np.pi)
            extent = int(np.ceil(x_radius * 1.4))
            cols = np.arange(int(center_x) - extent, int(center_x) + extent + 1)
            rows = np.arange(int(center_y) - extent, int(center_y) + extent + 1)
            dx, dy = np.meshgrid(cols - center_x, rows - center_y, sparse=True)
            u = (dx * np.cos(phase) + dy * np.sin(phase)) / x_radius
            v = (dy * np.cos(phase) - dx * np.sin(phase)) / y_radius
            angle = np.arctan2(v, u)
            boundary = 1 + 0.16 * np.sin(3 * angle + phase) + 0.09 * np.cos(5 * angle - phase)
            radius = np.hypot(u, v) / boundary
            bowl = np.maximum(1 - radius * radius, 0) ** 1.7
            tile = np.ix_(rows % size, cols % size)
            pits[tile] = np.maximum(pits[tile], rng.uniform(0.35, 0.94) * bowl)

    # R: masonry height. G: shallow grain for polished paving. B: pit depth for roughness.
    height = 0.58 + 0.48 * (grain - 0.5) - 0.52 * pits
    Image.fromarray(u8(np.stack((height, grain, pits), axis=-1))).save(OUT/'marble_fields.png', optimize=True)


if __name__ == '__main__':
    if '--stone-relief-only' not in sys.argv:
        bake_cloud_volume()
    bake_stone_relief()
