"""Prepare Echo card workflows offline. Only --submit contacts Comfy Cloud."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import re

from PIL import Image


HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
PLATE_SIZE = (1120, 800)
PORTRAIT = ROOT / 'asset/PlayerCharater/Echo/EchoPortrait.png'
INPUTS = ('72', '74', '75')

# The UI file is authoritative. Upload and seed controls are UI-only widgets.
WIDGETS = {
    'LoadImage': 'image _',
    'UNETLoader': 'unet_name weight_dtype',
    'CLIPLoader': 'clip_name type device',
    'VAELoader': 'vae_name',
    'LoraLoaderModelOnly': 'lora_name strength_model',
    'VAEEncode': '',
    'ImageToMask': 'channel',
    'SetLatentNoiseMask': '',
    'Krea2EditModelPatch': 'ref_boost ref_boost_a fit_mode ref_position ref_position_a',
    'Krea2EditGroundedEncode': 'prompt grounding_px system_prompt',
    'KSampler': 'seed _ steps cfg sampler_name scheduler denoise',
    'VAEDecode': '',
    'ImageCompositeMasked': 'x y resize_source',
    'ImageScale': 'upscale_method width height crop',
    'SaveImage': 'filename_prefix',
}


def api_graph(ui):
    nodes = {n['id']: n for n in ui['nodes']}
    graph = {}
    for key, node in nodes.items():
        fields = WIDGETS[node['type']].split()
        inputs = {k: v for k, v in zip(fields, node['widgets_values'], strict=True) if k != '_'}
        graph[str(key)] = {'class_type': node['type'], 'inputs': inputs, '_meta': {'title': node['title']}}
    for link, src, out_slot, dst, in_slot, kind in ui['links']:
        output = nodes[src]['outputs'][out_slot]
        port = nodes[dst]['inputs'][in_slot]
        if (link not in output['links'] or port['link'] != link or
                output['type'] != kind or port['type'] != kind):
            raise ValueError(f'Inconsistent UI link {link}: {src} -> {dst}')
        graph[str(dst)]['inputs'][port['name']] = [str(src), out_slot]
    return graph


def prepare(card, spec, folder, out):
    if not re.fullmatch(r'[a-zA-Z][a-zA-Z0-9_-]{0,79}', card):
        raise ValueError(f'Invalid skill ID: {card!r}')
    plate_file = folder / spec['plate']
    digest = hashlib.sha256(plate_file.read_bytes()).hexdigest()
    if digest != spec['plate_sha256'].lower():
        raise ValueError(f'{card}: plate changed; recheck mask before updating plate_sha256 to {digest}')
    plate = Image.open(plate_file).convert('RGB')
    mask = Image.open(folder / spec['mask']).convert('L')
    if plate.size != PLATE_SIZE or mask.size != PLATE_SIZE or mask.getextrema() != (0, 255):
        raise ValueError(f'{card}: expected matching {PLATE_SIZE} plate and black/white style mask')
    ui = json.loads((HERE / 'workflow.json').read_text(encoding='utf-8-sig'))
    widgets = {n['id']: n['widgets_values'] for n in ui['nodes']}
    widgets[72][0] = f'{card}.plate.png'
    widgets[75][0] = f'{card}.style.png'
    widgets[84][0] += '\n\n' + spec['action'].strip()
    widgets[112][0] = f'EchoV3/{card}'
    graph = api_graph(ui)
    plate.save(out / widgets[72][0])
    mask.save(out / widgets[75][0])
    overlay = Image.new('RGB', PLATE_SIZE, '#14dcc0')
    Image.composite(overlay, plate, mask.point(lambda p: p * .48)).save(out / f'{card}.check.png')
    for name, data in [('comfyui', ui), ('api', graph)]:
        (out / f'{card}.{name}.json').write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding='utf-8')
    print(f'{card}: {out / (card + ".comfyui.json")}')
    return graph


def submit(client, card, graph, out, assets):
    files = {n: out / graph[n]['inputs']['image'] for n in INPUTS}
    request = hashlib.sha256(json.dumps(graph, sort_keys=True).encode())
    request.update(os.environ['COMFY_BASE_URL'].strip().rstrip('/').encode())
    for path in files.values():
        request.update(hashlib.sha256(path.read_bytes()).digest())
    key = request.hexdigest()
    receipt = out / f'{card}.{key[:16]}.job.json'
    result = out / f'{card}.{key[:16]}.png'
    if result.exists():
        print(f'Skip existing {result}')
        return
    if receipt.exists():
        job = client.jobs.get(json.loads(receipt.read_text())['job_id'])
    else:
        workflow = client.workflows.from_json(graph)
        for node_id, path in files.items():
            if path not in assets:
                assets[path] = client.assets.from_file(path)
            workflow.set_input(node_id, 'image', assets[path])
        job = client.submit(workflow, idempotency_key=key)
        receipt.write_text(json.dumps({'job_id': job.id, 'request_id': key}))
    print(f'{card}: waiting for {job.id}', flush=True)
    job.result()
    image, = job.get_outputs('112')
    temp = result.with_suffix('.partial.png')
    image.to_file(str(temp))
    with Image.open(temp) as final:
        if final.size != (980, 700) or final.format != 'PNG':
            raise ValueError(f'Unexpected output for {card}')
        final.verify()
    temp.replace(result)
    print(f'Saved {result}')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--manifest', type=Path, default=HERE / 'cards.json')
    parser.add_argument('--output', type=Path, default=ROOT / 'asset/generated/echo_v3')
    parser.add_argument('--card', help='Only prepare/submit this skill ID')
    parser.add_argument('--submit', action='store_true', help='Upload inputs and run paid Comfy jobs')
    args = parser.parse_args()
    cards = json.loads(args.manifest.read_text(encoding='utf-8-sig'))
    if args.card:
        if args.card not in cards:
            parser.error(f'Unknown card: {args.card}')
        cards = {args.card: cards[args.card]}
    if not cards or len({card.casefold() for card in cards}) != len(cards):
        parser.error('Expected a nonempty manifest with distinct skill IDs')
    out = args.output.resolve()
    out.mkdir(parents=True, exist_ok=True)
    portrait = Image.open(PORTRAIT).convert('RGBA')
    if portrait.size != (2500, 2600):
        parser.error('EchoPortrait changed size; review the identity crop')
    crop = portrait.crop((784, 0, 1904, 1120))
    identity = Image.new('RGB', crop.size, '#d9dbe4')
    identity.paste(crop, mask=crop.getchannel('A'))
    identity.save(out / 'Echo.identity.png')
    graphs = {k: prepare(k, v, args.manifest.parent, out) for k, v in cards.items()}
    if args.submit:
        if not all(os.getenv(k, '').strip() for k in ('COMFY_API_KEY', 'COMFY_BASE_URL')):
            parser.error('Set COMFY_API_KEY and COMFY_BASE_URL for the Krea2 deployment')
        from comfy_sdk import Comfy

        client = Comfy(api_key=os.environ['COMFY_API_KEY'].strip())
        assets = {}
        for card, graph in graphs.items():
            submit(client, card, graph, out, assets)


if __name__ == '__main__':
    main()
