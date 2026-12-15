"""Prepare clean Echo plates and composite hand-shaped resonance effects."""

import argparse
import json
import math
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter


SCRIPT_DIR = Path(__file__).resolve().parent
DEFAULT_OUTPUT = SCRIPT_DIR.parent / "asset/generated/echo_comfy_attack_v2"
CARD_SIZE = (980, 700)
PLATE_SIZE = (1120, 800)
SCALE = 2
MASK_SIZE = tuple(dimension * SCALE for dimension in CARD_SIZE)

# Four cubic Bézier control points in 980 × 700 card coordinates, then maximum thickness.
# The first path in each entry is the primary strike. Later paths sit behind it.
STROKES = {
    "SacredOnslaught": (
        (((685, 143), (859, 146), (919, 411), (691, 562)), 21),
        (((602, 203), (754, 222), (788, 403), (614, 506)), 14),
        (((527, 255), (648, 272), (675, 382), (541, 448)), 10),
        (((382, 343), (486, 342), (549, 298), (677, 265)), 4),
        (((382, 348), (493, 369), (560, 399), (657, 410)), 3),
        (((754, 207), (816, 251), (843, 314), (827, 377)), 4),
    ),
    "ResonantSlash": (
        (((267, 546), (458, 479), (738, 258), (918, 108)), 24),
        (((415, 150), (590, 173), (699, 436), (919, 534)), 12),
        (((416, 523), (570, 460), (684, 335), (804, 239)), 4),
        (((508, 179), (657, 222), (727, 423), (865, 494)), 3),
    ),
}

# Each accent is a short glint (x, y, angle in degrees, length, width).
GLINTS = {
    "SacredOnslaught": (
        (422, 345, -7, 42, 5), (478, 328, -12, 30, 3), (470, 366, 11, 36, 3),
        (563, 397, 16, 31, 4), (594, 295, -18, 34, 4), (680, 470, 14, 26, 4),
        (719, 282, -14, 42, 4), (744, 362, -8, 40, 4), (870, 319, -15, 30, 4),
        (857, 444, 11, 28, 4), (785, 490, 20, 24, 3), (802, 169, -20, 20, 3),
    ),
    "ResonantSlash": (
        (374, 512, -27, 54, 5), (480, 414, -41, 33, 4), (538, 393, -37, 47, 4),
        (610, 340, -35, 63, 6), (645, 303, -65, 27, 4), (667, 326, -9, 40, 5),
        (719, 316, -40, 37, 4), (758, 254, -32, 51, 4), (820, 151, -29, 29, 4),
        (596, 246, 48, 26, 3), (698, 402, 43, 37, 4), (816, 480, 25, 44, 3),
    ),
}


def write_plate_workflow(output_dir):
    graph = json.loads((SCRIPT_DIR / "echo_comfy_workflow.json").read_text(encoding="utf-8-sig"))
    prompts = json.loads((SCRIPT_DIR / "echo_comfy_attack_cards.json").read_text(encoding="utf-8"))
    graph["84"]["inputs"]["prompt"] = prompts["character_prompt"] + "\n\n" + prompts["cards"]["SacredOnslaught"]
    width, height = PLATE_SIZE
    graph["82"]["inputs"].update(width=width, height=height)
    graph["82"]["_meta"]["title"] = f"Landscape card plate / {width} × {height}"
    graph["107"]["inputs"]["strength_model"] = 0.68
    graph["108"]["inputs"]["text"] = (
        "Softly repaint this anime illustration, preserving Echo’s face, hair, costume, pose, and framing. "
        "Use diffused ivory illumination, soft cool-gray shadow transitions, and thin controlled line work. "
        "Preserve the clean pale negative space and uniform brightness at the canvas edges. "
        "The final picture is a full-bleed background plate free of effects, writing, marks, or borders."
    )
    graph["110"]["inputs"]["denoise"] = 0.25
    destination = output_dir / "workflow.json"
    destination.write_text(json.dumps(graph, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"Saved {destination}")


def stroke_mask(points, thickness, offset):
    x_offset, y_offset = offset
    head, control_a, control_b, tail = points
    centers = []
    for step in range(161):
        t = step / 160
        u = 1 - t
        weights = (u**3, 3 * u**2 * t, 3 * u * t**2, t**3)
        centers.append(tuple(
            sum(point[axis] * weight for point, weight in zip((head, control_a, control_b, tail), weights))
            for axis in (0, 1)
        ))

    left_edge, right_edge = [], []
    for index, (x, y) in enumerate(centers):
        before = centers[max(0, index - 1)]
        after = centers[min(len(centers) - 1, index + 1)]
        dx, dy = after[0] - before[0], after[1] - before[1]
        radius = thickness * 0.5 * math.sin(math.pi * index / 160) ** 0.8
        length = math.hypot(dx, dy)
        nx, ny = -dy * radius / length, dx * radius / length
        x += x_offset
        y += y_offset
        left_edge.append(((x + nx) * SCALE, (y + ny) * SCALE))
        right_edge.append(((x - nx) * SCALE, (y - ny) * SCALE))

    mask = Image.new("L", MASK_SIZE)
    ImageDraw.Draw(mask).polygon(left_edge + right_edge[::-1], fill=255)
    return mask


def add_tint(layer, mask, rgb, opacity):
    tint = Image.new("RGBA", MASK_SIZE, rgb)
    tint.putalpha(mask.point([round(level * opacity) for level in range(256)]))
    layer.alpha_composite(tint)


def glint_mask(glints, offset):
    mask = Image.new("L", MASK_SIZE)
    draw = ImageDraw.Draw(mask)
    for x, y, angle, length, width in glints:
        x += offset[0]
        y += offset[1]
        angle = math.radians(angle)
        tangent_x, tangent_y = math.cos(angle), math.sin(angle)
        # Skew the highlight's widest point toward its leading edge.
        vertices = ((-0.62 * length, 0), (0.14 * length, -0.5 * width),
                    (0.38 * length, 0), (0.14 * length, 0.5 * width))
        draw.polygon([((x + along * tangent_x - across * tangent_y) * SCALE,
                       (y + along * tangent_y + across * tangent_x) * SCALE)
                      for along, across in vertices], fill=255)
    return mask


def render_effect(card, offset):
    strokes = STROKES[card]
    layer = Image.new("RGBA", MASK_SIZE)
    accents = glint_mask(GLINTS[card], offset)
    add_tint(layer, accents.filter(ImageFilter.GaussianBlur(3 * SCALE)), (143, 92, 209), 0.62)
    add_tint(layer, accents, (163, 112, 221), 0.68)
    for index, (points, width) in reversed(list(enumerate(strokes))):
        rim = stroke_mask(points, width, offset)
        glow = stroke_mask(points, width * 2.2 + 6, offset).filter(ImageFilter.GaussianBlur(7 * SCALE))
        add_tint(layer, glow, (132, 69, 228), 0.42 if index == 0 else 0.23)
        add_tint(layer, rim, (110, 48, 195), 0.9 if index == 0 else 0.69)
        if width <= 4:
            continue
        add_tint(layer, stroke_mask(points, width * 0.72, offset), (195, 147, 255), 0.92)
        add_tint(layer, stroke_mask(points, width * 0.35, offset), (255, 244, 255), 0.97)
    return layer.resize(CARD_SIZE, Image.Resampling.LANCZOS)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--prepare", action="store_true", help="Write the plate API workflow and preview effects")
    mode.add_argument("--plate-workflow", action="store_true", help="Write only the clean Krea plate API workflow")
    mode.add_argument("--plates", type=Path, help="Composite the generated <card>.png plates from this directory")
    parser.add_argument("--output", type=Path, default=DEFAULT_OUTPUT)
    parser.add_argument("--card", choices=STROKES)
    parser.add_argument("--offset", nargs=2, type=int, default=(0, 0), metavar=("X", "Y"),
                        help="Move the selected effect in card pixels to align the gesture")
    args = parser.parse_args()

    if args.plates and args.plates.resolve() == args.output.resolve():
        parser.error("Use a different directory for input plates and composited cards")
    cards = (args.card,) if args.card else STROKES
    if args.plates:
        for card in cards:
            if not (args.plates / f"{card}.png").is_file():
                parser.error(f"Missing plate {args.plates / f'{card}.png'}")

    args.output.mkdir(parents=True, exist_ok=True)
    if args.prepare or args.plate_workflow:
        write_plate_workflow(args.output)
    if args.plate_workflow:
        return

    for card in cards:
        effect = render_effect(card, args.offset)
        effect.save(args.output / f"{card}.effect.png")
        if args.prepare:
            base = Image.new("RGBA", CARD_SIZE, (244, 239, 235, 255))
            destination = args.output / f"{card}.effect-preview.png"
        else:
            with Image.open(args.plates / f"{card}.png") as plate:
                if plate.width * CARD_SIZE[1] != plate.height * CARD_SIZE[0]:
                    parser.error(f"{card} plate must be 7:5, got {plate.width} × {plate.height}")
                base = plate.convert("RGBA").resize(CARD_SIZE, Image.Resampling.LANCZOS)
            destination = args.output / f"{card}.png"
        Image.alpha_composite(base, effect).convert("RGB").save(destination)
        print(f"Saved {destination} ({CARD_SIZE[0]} × {CARD_SIZE[1]})")


if __name__ == "__main__":
    main()
