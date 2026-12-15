"""Paint the StageCamera plate using its supersampled Godot geometry pass."""
from pathlib import Path
import sys

import cv2 as cv
import numpy as np
from PIL import Image


def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t*t*(3 - 2*t)


def mix(a, b, amount):
    t = amount[..., None]
    return a*(1 - t) + b*t


def ramp(value, stops):
    keys, colors = zip(*stops)
    return np.stack([np.interp(value, keys, c) for c in zip(*colors)], -1).astype('f')


def geometry(guide, w, h):
    if guide.shape != (2*h, 2*w, 3):
        raise ValueError('Use a 2x guide from the matching battle camera')

    def resolve(a):
        return cv.resize(a, (w, h), interpolation=cv.INTER_AREA)

    # Decode the viewport's sRGB transfer before comparing facing directions and depths.
    lut = np.arange(256, dtype='f') / 255
    lut = np.where(lut <= .04045, lut / 12.92, ((lut+.055)/1.055)**2.4)
    z = lut[guide[..., 2]] * 128
    sky = resolve((z > 126).astype('f'))
    nx, ny = (lut[resolve(guide[..., i])] * 2 - 1 for i in (0, 1))
    kernel = cv.getStructuringElement(cv.MORPH_CROSS, (3, 3))
    dz = cv.morphologyEx(z, cv.MORPH_GRADIENT, kernel)
    outer = resolve(smooth(.055, .18, dz / np.maximum(z, 1)))
    crease = np.maximum(*(cv.morphologyEx(guide[..., i], cv.MORPH_GRADIENT, kernel) for i in (0, 1)))
    inner = resolve(smooth(45, 115, crease.astype('f')))
    return resolve(z), nx, ny, sky, outer, inner


def starfield(x, y, rng):
    h, w = y.size, x.size
    # No terrestrial horizon: the only broad light in the sky is the eclipse.
    radius = np.hypot((x-.5)*w/h, y-.075)
    sky = ramp(radius, [(0, (68, 82, 105)), (.17, (40, 51, 72)),
                        (.32, (18, 25, 40)), (.55, (9, 13, 23)), (.80, (5, 8, 15))])
    # Keep distant pinpoints visible through the lowest arches at battle resolution.
    stars = np.zeros((h, w), 'f')
    for j in range(2300):
        px, py = rng.integers([0, 0], [w, h//2])
        strength = .14 + .86*rng.random()**3
        stars[py, px] = strength
        if strength > .96:
            for dx, dy in ((3, 0), (0, 5)):
                cv.line(stars, (px-dx, py-dy), (px+dx, py+dy), .26, 1)
            stars[py, px] = 1.5
    sparkle = cv.GaussianBlur(stars, (0, 0), .64)*2.75 + cv.GaussianBlur(stars, (0, 0), 2.4)*2.5
    sky += sparkle[..., None] * (179, 197, 222)
    return sky


def paint(stage):
    src = np.asarray(Image.open(stage / 'battle_plate_cinema.png').convert('RGB'))
    guide = np.asarray(Image.open(stage / 'anime_geometry.png').convert('RGB'))
    h, w = src.shape[:2]
    z, nx, ny, sky, silhouette, crease = geometry(guide, w, h)
    rng = np.random.default_rng(1927)
    x, y = np.linspace(0, 1, w, dtype='f')[None, :], np.linspace(0, 1, h, dtype='f')[:, None]
    base = cv.bilateralFilter(src, 11, 24, 6).astype('f')
    g = base @ np.float32([.25, .65, .10])
    chroma = base - g[..., None]
    # Broad shadow families with small transitions, keeping the altar's gold inlay.
    value = g + 11*ny - 7*nx
    stone = ramp(value, [
        (0, (8, 10, 16)), (33, (15, 18, 26)), (38, (23, 28, 39)),
        (65, (30, 36, 47)), (71, (44, 51, 64)), (102, (54, 63, 78)),
        (108, (72, 82, 98)), (145, (84, 94, 108)), (152, (103, 113, 126)),
        (192, (125, 135, 146)), (202, (163, 168, 178)), (255, (210, 220, 235))])
    stone += chroma*.20
    # Give both banks of towers the same cool fill, preserving the small windows.
    mist = smooth(46, 106, z) * (1 - smooth(100, 166, g))
    stone = mix(stone, (53, 64, 83), mist*.70)
    # Long hard-edged shadows across the slabs, fading into the hand area.
    floor = smooth(.509, .542, y) * smooth(.38, .86, ny)
    paving = ramp(g, [(0, (10, 12, 18)), (40, (24, 28, 38)), (54, (30, 36, 48)),
                      (60, (42, 49, 62)), (91, (54, 65, 81)), (98, (72, 82, 96)),
                      (150, (108, 119, 134)), (227, (175, 186, 203))])
    stripe = x + 1.13*(y-.57)
    beam = smooth(.13, .14, stripe)*smooth(.63, .59, stripe) + .52*smooth(.68, .69, stripe)*smooth(.77, .76, stripe)
    paving += chroma*.18 + (beam*smooth(.81, .48, y)*smooth(20, 85, g))[..., None] * (10, 14, 19)
    paving *= (1-.34*smooth(.62, .99, y))[..., None]
    color = mix(stone, paving, floor)
    color = mix(color, starfield(x, y, rng), sky)
    # Fine indigo ink, with progressively thinner lines through the distance haze.
    ink = np.maximum(.82*silhouette, .48*crease) * (1 - .63*mist) * (1 - .80*smooth(.49, .55, y))
    color = mix(color, (8, 10, 17), ink)
    # The key catches the inner edges of the nave, leaving the foreground in shadow.
    wings = smooth(.035, .17, abs(x-.50))
    color *= (1 - .32*smooth(.30, .49, abs(x-.5)))[..., None]
    rim = silhouette * smooth(.10, .72, nx*np.sign(.5-x)) * (1-mist) * smooth(.52, .32, y)
    color += rim[..., None] * (72, 80, 94)
    color += np.exp(-((x-.50)/.075)**2 - ((y-.30)/.113)**2)[..., None] * (25, 29, 42)
    # Keep thin compass inlays quiet at game resolution, without blurring the slab joints.
    court = smooth(.505, .536, y)*smooth(.590, .550, y)*smooth(.25, .10, abs(x-.50))
    color = mix(color, cv.GaussianBlur(color, (5, 5), 1.1), court*.58)
    shade = .14*wings*smooth(.30, .40, y)*smooth(.61, .49, y) + .10*court
    color = mix(color, (18, 22, 31), shade)
    color += rng.normal(0, .8, size=(h, w, 1)).astype('f')
    Image.fromarray(np.clip(color, 0, 255).astype('uint8')).save(stage / 'battle_plate_anime.png')


if __name__ == '__main__':
    paint(Path(sys.argv[1]))
