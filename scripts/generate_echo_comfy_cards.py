"""Batch the Echo Krea2 workflow with one first-pass prompt per card."""

import argparse
import hashlib
import json
import os
import re
from copy import deepcopy
from pathlib import Path


SCRIPT_DIR = Path(__file__).resolve().parent
PROMPT_NODE = "84"
REFERENCE_NODE = "72"
DRAFT_NODE = "29"
FINAL_NODE = "112"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("manifest", type=Path, help="JSON with character_prompt and cards")
    parser.add_argument("--workflow", type=Path, default=SCRIPT_DIR / "echo_comfy_workflow.json")
    parser.add_argument("--output", type=Path, default=SCRIPT_DIR.parent / "asset/generated/echo_comfy")
    parser.add_argument("--card", help="Process a single skill ID from the manifest")
    parser.add_argument("--reference", type=Path, help="Use a local reference image in place of the Cloud asset")
    parser.add_argument("--submit", action="store_true", help="Submit paid jobs and download final PNGs")
    args = parser.parse_args()

    workflow_source = args.workflow.read_bytes()
    graph = json.loads(workflow_source.decode("utf-8-sig"))
    expected_inputs = {
        PROMPT_NODE: ("Krea2EditGroundedEncode", "prompt"),
        REFERENCE_NODE: ("LoadImage", "image"),
        DRAFT_NODE: ("SaveImage", "filename_prefix"),
        FINAL_NODE: ("SaveImage", "filename_prefix"),
    }
    for node_id, (class_type, field) in expected_inputs.items():
        node = graph.get(node_id, {})
        if node.get("class_type") != class_type or not isinstance(node.get("inputs", {}).get(field), str):
            parser.error(f"Workflow must be an Echo API export with {class_type} {node_id}.inputs.{field}")

    manifest = json.loads(args.manifest.read_text(encoding="utf-8-sig"))
    character = manifest.get("character_prompt", "")
    cards = manifest.get("cards")
    if not isinstance(character, str) or not isinstance(cards, dict) or not cards:
        parser.error("Expected a character_prompt string and a nonempty cards object")
    seen = set()
    for card_id, scene in cards.items():
        if not re.fullmatch(r"[A-Za-z][A-Za-z0-9_-]{0,79}", card_id):
            parser.error(f"Invalid card ID for a local PNG filename: {card_id!r}")
        if re.fullmatch(r"CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9]", card_id, re.IGNORECASE):
            parser.error(f"Invalid card ID for a local PNG filename: {card_id!r}")
        if card_id.casefold() in seen or not isinstance(scene, str) or not scene.strip():
            parser.error(f"Duplicate card ID or empty prompt: {card_id}")
        seen.add(card_id.casefold())
    if args.card:
        if args.card not in cards:
            parser.error(f"Card not in manifest: {args.card}")
        cards = {args.card: cards[args.card]}

    if args.reference and not args.reference.is_file():
        parser.error(f"Reference image does not exist: {args.reference}")
    output_dir = args.output.resolve()
    base_url = os.getenv("COMFY_BASE_URL", "").strip().rstrip("/")
    if args.submit:
        api_key = os.getenv("COMFY_API_KEY", "").strip()
        if not api_key or not base_url:
            parser.error("Set COMFY_API_KEY and COMFY_BASE_URL to the workspace key and deployment URL")
        from comfy_sdk import Comfy

        client = Comfy(api_key=api_key)
        reference = client.assets.from_file(str(args.reference)) if args.reference else None
        reference_digest = hashlib.sha256(args.reference.read_bytes()).hexdigest() if args.reference else ""
        workflow_digest = hashlib.sha256(workflow_source).hexdigest()
        output_dir.mkdir(parents=True, exist_ok=True)

    for card_id, scene in cards.items():
        destination = output_dir / f"{card_id}.png"
        if destination.exists():
            print(f"Skip existing {destination}", flush=True)
            continue
        prompt = "\n\n".join(part for part in (character.strip(), scene.strip()) if part)
        if not args.submit:
            print(f"[{card_id}] {destination}\n{prompt}\n")
            continue

        request = [base_url, str(destination), workflow_digest, reference_digest, prompt]
        request_id = hashlib.sha256(json.dumps(request).encode("utf-8")).hexdigest()
        receipt = output_dir / f"{card_id}.comfy-job.json"
        if receipt.exists():
            previous = json.loads(receipt.read_text(encoding="utf-8"))
            if previous["request_id"] != request_id:
                parser.error(f"{card_id} already has a job with different inputs. Use another output folder.")
            job = client.jobs.get(previous["job_id"])
        else:
            workflow = client.workflows.from_json(deepcopy(graph))
            workflow.set_input(PROMPT_NODE, "prompt", prompt)
            workflow.set_input(DRAFT_NODE, "filename_prefix", f"Echo_{card_id}_01_Identity")
            workflow.set_input(FINAL_NODE, "filename_prefix", f"Echo_{card_id}_02_Kazutake")
            if reference is not None:
                workflow.set_input(REFERENCE_NODE, "image", reference)
            job = client.submit(workflow, idempotency_key=request_id)
            print(f"[{card_id}] Submitted {job.id}", flush=True)
            receipt_tmp = receipt.with_suffix(".tmp")
            receipt_tmp.write_text(json.dumps({"request_id": request_id, "job_id": job.id}), encoding="utf-8")
            receipt_tmp.replace(receipt)

        print(f"[{card_id}] Waiting for {job.id}", flush=True)
        job.result()
        outputs = job.get_outputs(FINAL_NODE)
        if len(outputs) != 1:
            raise RuntimeError(f"Expected one PNG from node {FINAL_NODE} for {card_id}; got {len(outputs)}")
        temporary = destination.with_suffix(".partial.png")
        outputs[0].to_file(str(temporary))
        temporary.replace(destination)
        print(f"Saved {destination}", flush=True)


if __name__ == "__main__":
    main()
