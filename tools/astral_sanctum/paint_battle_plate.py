"""Colour the static battle plate; takes the staging directory made by bake_battle_plate.py.

The side-light and paving washes use the composition of the approved study. Coverage
and the main cast shadow come from the current mesh and the actual battle camera.
"""
from pathlib import Path
import sys

import cv2 as cv
import numpy as np
from PIL import Image


def ease(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def blur(a, sigma):
    return cv.GaussianBlur(a, (0, 0), sigma)


def paint(stage):
    src = np.asarray(Image.open(stage / 'battle_plate.png').convert('RGB'))
    h, w = src.shape[:2]
    matte = np.asarray(Image.open(stage / 'front_pier_matte.png').getchannel('A'), dtype='f') / 255
    if matte.shape != (h, w) or matte.max() == 0:
        raise ValueError('Front-column matte does not match the battle bake')
    # Keep the lighting design in the coordinate system of the original material study.
    py, px = np.mgrid[:h, :w].astype('f')
    x = (px + .5) * 1560 / w - .5
    y_pier = (py * 1375 / h + 168.5) / 1.354
    y = (py * 1375 / h - 91.1) / .978
    rng = np.random.default_rng(7224)

    def field(nx, ny):
        return cv.resize(rng.normal(0, 1, (ny, nx)).astype('f'), (w, h), interpolation=cv.INTER_CUBIC)

    wash, medium, grainfield = field(34, 25), field(75, 79), field(230, 183)
    grain = rng.normal(0, 1, (h, w)).astype('f')
    fine = field(620, 530)
    tooth = .63 * field(770, 630) + .37 * grain
    smooth = cv.bilateralFilter(src, 9, 18, 6).astype('f')
    g = smooth @ np.float32([.252, .638, .11]); ch = smooth - g[..., None]

    # Preserve the flat-capped profiles and the existing warm / cool stone contrast.
    palette = [[25,30,46],[52,55,76],[74,80,102],[102,109,131],[136,139,157],
               [165,166,180],[199,197,202],[229,224,221],[244,240,233]]
    levels = [0,42,77,108,139,168,199,227,255]
    value = g + .27 * wash + .42 * medium + .45 * grainfield
    pc = np.stack([np.interp(value, levels, channel) for channel in zip(*palette)], -1).astype('f') + ch * .28
    left = x < 780; cx = np.where(left, x, 1559 - x)
    shift = np.interp(cx, [0,16,26,46,65,88,98,123,150,166,180,203,244,300],
                     [-12,-9,0,6,5,5,0,-10,-12,-6,-2,-12,-20,-22])
    z = y_pier - shift; occl = np.where(left, ease(259,283,z-.98*x), ease(244,280,z+.67*cx))
    direct = (1-occl) * np.where(left,1,.67); recess = ease(155,55,g); lit = ease(64,205,g)
    mid = ease(72,143,g) * (1-ease(187,237,g))
    pc -= ((9+13*lit)*occl)[...,None] * [1.05,.76,.45]
    pc += (direct*(2+11*lit))[...,None] * [1,.71,.31]
    pc -= ((~left)*(3.5+13*occl*(.5+.5*lit)))[...,None] * [1,.82,.53]
    prev = cv.warpAffine(g, np.float32([[1,0,3.2],[0,1,7]]), (w,h), borderMode=cv.BORDER_REFLECT_101)
    pc -= np.clip((blur(prev,1.5)-blur(g,1.4)-7)*.22,0,12)[...,None]*[1,.86,.68]
    pc += (np.clip(g-blur(g,3.8)-2.6,0,28)*(.28+.32*direct))[...,None]*[1,.94,.8]
    pc += (np.exp(-((y_pier-610)/78)**2)*mid*np.where(left,1,.66))[...,None]*[6.3,4.7,4]
    rub = blur(abs(g-blur(g,3)),1.5); gain = .56+.44*recess+.55*ease(2,15,rub)
    pc += (gain*(1.28*tooth+.64*grain+.30*fine+.75*grainfield+.43*medium)+.62*wash)[...,None]
    pc += ((ease(.48,1.03,field(220,96))-.09)*(recess*.7+ease(3,14,rub)*.8)*3.1)[...,None]
    pc += (left*direct*mid)[...,None]*[2.8,1.1,-1.2]

    # Matte floor: retain tile joints, replace long mirror streaks with diffuse light.
    t = ease(670,1000,y); broad = blur(g,24); detail = g-blur(g,2.4)
    body = 112-10*t+(.26-.15*t)*(blur(broad,34)-100)
    body += np.clip(blur(g,2.4)-broad,-29,29)*(.43-.28*t)+np.clip(detail,-80,80)*(.80-.12*t)
    fc = body[...,None]+[-9,-2,16]+ch*.20
    depth = np.clip((y-665)/335,0,1); center = 687-145*depth; width = 430+285*depth
    pool = np.exp(-((x-center)/width)**2)*(.93-.13*depth)
    fc += pool[...,None]*[40,39,36]+np.exp(-((x-766)/319)**2-((y-693)/66)**2)[...,None]*[7.5,5,11]
    fan = (1-ease(10,72,y-(716+.144*(x+20))))*(.5+.5*ease(170,740,x))*(.45+.55*(1-ease(830,1450,x)))
    fc += fan[...,None]*[7,7,6]
    sh = np.zeros((h,w), np.uint8)
    with np.load(stage/'pier_shadow.npz') as guide:
        faces = np.round(guide['xy'][guide['tri']]*16).astype(np.int32)
    for face in faces:
        cv.fillConvexPoly(sh, face, 255, shift=4)
    sh = sh.astype('f')/255
    softness = ease(708,920,y); shadow = (1-softness)*blur(sh,1.15)+softness*blur(sh,9.4)
    fc -= (shadow*(1-ease(744,964,y)*.30)*(.70+.30*pool))[...,None]*[31,26,15]
    # Contact follows the lowest visible stone in each column of pixels; no old buttress silhouette.
    base_y = h-1-np.argmax(matte[::-1]>.5,axis=0); valid=(matte>.5).any(axis=0)
    contact=np.exp(-((py-base_y)/8.5)**2)*valid
    fc -= blur(contact.astype('f'),2)[...,None]*[14,12,9]
    gold = ease(4,23,src[:,:,0].astype('f')-src[:,:,2])*ease(0,12,abs(detail))
    fc += (gold*(.55+.60*pool)*(1-.55*shadow))[...,None]*[19,9,-5]
    fc += (ease(4,18,detail)*np.exp(-((y-694)/22)**2)*pool)[...,None]*[9,8,8]
    mar=.65*field(16,26)+.36*field(36,62); striae=.55*field(57,330)+.24*field(130,620); flat=field(40,135)
    fc += ((.63*mar+.47*striae+.46*grainfield+.56*tooth+.79*grain+.33*fine)*(.81+.23*depth))[...,None]
    fc += (ease(.39,1.04,.30*mar+.74*striae+.22*flat)*pool*(1-.7*shadow))[...,None]*[4.8,4.4,4.8]
    fc += ((1.55*striae+.39*tooth)*(.55+.65*pool+.6*4*shadow*(1-shadow))+grain*(.35+.35*depth))[...,None]
    fc += (pool*(1-shadow)*.7)[...,None]*[4.2,2.,-.5]
    floor=ease(669,701,y)[...,None]; m=matte[...,None]
    art=(1-m)*((1-floor)*src+floor*fc)+m*pc
    Image.fromarray(np.uint8(np.clip(art+.5,0,255))).save(stage/'battle_plate_painted.png')


if __name__ == '__main__':
    paint(Path(sys.argv[1]))
